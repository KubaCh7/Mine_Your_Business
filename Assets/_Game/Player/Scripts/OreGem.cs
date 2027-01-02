using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // What the hologram shows.
    internal interface IOreInfo
    {
        bool HasInfo { get; }
        int OreTypeId { get; }
        float WeightKg { get; }
        int Value { get; }
        float Condition { get; }
        Vector3 LabelPoint { get; }
        int Cash => 0;                // dollars, for a stack of cash
    }

    // Type, weight, look, value and damage of an ore. The host decides, everybody sees the same.
    public sealed partial class OreItem : IOreInfo
    {
        [SerializeField] private MiningSettings damageSettings;
        private readonly NetworkVariable<byte> kind = new();
        private readonly NetworkVariable<float> weight = new(1f);
        private readonly NetworkVariable<float> condition = new(1f);
        private readonly NetworkVariable<int> shapeSeed = new();
        private readonly NetworkVariable<bool> broken = new();
        private static MiningSettings fallback;

        private int setupType, setupSeed;
        private float setupKg, setupCondition = 1f;
        private bool fresh;                  // still falling out of the rock, no damage yet
        private float punch, removeAt;
        private Mesh look;

        public int OreTypeId => kind.Value;
        public float WeightKg => weight.Value;
        public float Condition => condition.Value;
        public int Value => broken.Value || IsCash ? 0 : OreCatalog.Main.ValueOf(kind.Value, weight.Value, condition.Value);
        public bool Broken => broken.Value;
        internal int ShapeSeed => shapeSeed.Value;
        internal Material Template => model.sharedMaterial;
        // Chips in the colour of this ore. The heavy crystal keeps the look of its own model.
        private Material ChipLook => Heavy || kind.Value == 0 ? null :
            IsCash ? CashStack.Materials(Template)[0] : OreShapes.Materials(kind.Value, Template)[0];
        bool IOreInfo.HasInfo => IsSpawned && !broken.Value && kind.Value != 0;
        Vector3 IOreInfo.LabelPoint => shape.bounds.center + Vector3.up * shape.bounds.extents.y;

        private MiningSettings Limits
        {
            get
            {
                if (damageSettings) return damageSettings;
                if (!fallback) fallback = ScriptableObject.CreateInstance<MiningSettings>();
                return fallback;
            }
        }

        // Host only, between Instantiate and Spawn. Without it the ore rolls its own type and weight.
        public void ServerSetup(int typeId, float kg, int seed, MiningSettings settings = null)
        {
            setupType = typeId;
            setupKg = kg;
            setupSeed = seed;
            if (settings) damageSettings = settings;
        }

        // Host: what a cart keeps of this ore, and the ore made from it again (between Instantiate and Spawn).
        internal CartLoad Pack() => new()
        {
            Kind = kind.Value, Kg = weight.Value, Condition = condition.Value, Seed = shapeSeed.Value, Dollars = amount.Value
        };

        internal void ServerUnpack(CartLoad load)
        {
            setupCash = load.Dollars;
            setupCondition = load.Condition;
            ServerSetup(load.Kind, load.Kg, load.Seed);
        }

        // Host, right after Spawn: it is put where it lay before, so nothing on the way to the floor damages it.
        internal void ServerSettle() => fresh = true;

        private void SpawnGem()
        {
            if (IsServer)
            {
                var random = new System.Random(Random.Range(1, int.MaxValue));
                var catalog = OreCatalog.Main;
                if (setupType == 0)
                {
                    setupSeed = random.Next(1, int.MaxValue);
                    if (Heavy)
                    {
                        setupType = catalog.HeavyTypeId;
                        setupKg = Mathf.Max(20f, catalog.RollWeight(random, setupType, catalog.bestMultiplier));
                    }
                    else catalog.Roll(random, catalog.worstMultiplier, out setupType, out setupKg);
                }
                amount.Value = setupCash;
                kind.Value = (byte)setupType;
                weight.Value = setupKg;
                shapeSeed.Value = setupSeed;
                condition.Value = setupCondition;
                broken.Value = false;
                removeAt = 0;
            }
            kind.OnValueChanged += KindChanged;
            amount.OnValueChanged += AmountChanged;
            condition.OnValueChanged += Damaged;
            broken.OnValueChanged += Shattered;
            Dress(true);
            if (broken.Value) Hide();
            OreHologram.Ensure();
        }

        private void DespawnGem()
        {
            kind.OnValueChanged -= KindChanged;
            amount.OnValueChanged -= AmountChanged;
            condition.OnValueChanged -= Damaged;
            broken.OnValueChanged -= Shattered;
            setupType = setupCash = 0;
            setupCondition = 1f;
            fresh = false;
            punch = 0;
        }

        public override void OnDestroy()
        {
            if (look) Destroy(look);
            if (cashHull) Destroy(cashHull);
            base.OnDestroy();
        }

        private void KindChanged(byte before, byte now) => Dress(true);

        private void Dress(bool withCollider)
        {
            if (kind.Value == 0) return;
            if (Heavy)
            {
                // One of its own models, all of the size its drag code needs. Damage does not show on them.
                if (withCollider) Heavy.Dress(shapeSeed.Value, (MeshCollider)shape);
                return;
            }
            if (IsCash)
            {
                DressCash(withCollider);
                return;
            }
            var type = OreCatalog.Main.Get(kind.Value);
            var old = look;
            look = OreShapes.Build(type.shape, shapeSeed.Value, OreCatalog.RadiusOf(weight.Value), 1f - condition.Value);
            model.GetComponent<MeshFilter>().sharedMesh = look;
            model.sharedMaterials = OreShapes.Materials(kind.Value, Template);
            if (withCollider)
            {
                var hull = (MeshCollider)shape;
                hull.sharedMesh = null;
                hull.sharedMesh = OreShapes.Hull(type.shape, shapeSeed.Value, OreCatalog.RadiusOf(weight.Value));
                body.mass = Mathf.Max(1f, weight.Value);
                body.ResetInertiaTensor();
            }
            if (old) Destroy(old);
        }

        private void ServerDamage(float speed, Vector3 point)
        {
            if (fresh || broken.Value || IsCash) return;
            var limits = Limits;
            // Metals survive falls that destroy a gem.
            float hit = speed * Mathf.Lerp(.76f, 1f, OreCatalog.Main.Get(kind.Value).fragility);
            if (hit < limits.safeImpact) return;
            float force = Mathf.InverseLerp(limits.safeImpact, limits.shatterImpact, hit);
            float left = condition.Value * (1f - Mathf.Lerp(.05f, limits.maxLoss, force));
            if (force < 1f && left > .15f)
            {
                condition.Value = left;
                return;
            }
            broken.Value = true;
            body.isKinematic = true;
            removeAt = Time.time + .5f;     // clients first get the break, then the despawn
            GameEvents.RaiseNoiseMade(new NoiseInfo
            {
                Kind = NoiseKind.ItemDrop, Position = point, Radius = 18f, SourceClientId = LastCarrierId
            });
        }

        private void TickBroken()
        {
            if (!IsServer || removeAt == 0 || Time.time < removeAt) return;
            removeAt = 0;
            NetworkObject.Despawn();
        }

        private void Damaged(float before, float now)
        {
            if (now >= before) return;
            var catalog = OreCatalog.Main;
            int loss = catalog.ValueOf(kind.Value, weight.Value, before) - catalog.ValueOf(kind.Value, weight.Value, now);
            float radius = OreCatalog.RadiusOf(weight.Value);
            Dress(false);
            punch = 1f;
            var colors = Heavy ? Heavy.Materials : OreShapes.Materials(kind.Value, Template);
            OreRubble.Burst(transform.position, colors[0], radius * .28f, 4 + Mathf.RoundToInt(12 * (before - now)), 1.9f);
            OrePopup.Show(((IOreInfo)this).LabelPoint, "-$" + Mathf.Max(5, loss), new Color(1f, .36f, .26f), 1f);
        }

        private void Shattered(bool before, bool now)
        {
            if (!now) return;
            int lost = OreCatalog.Main.ValueOf(kind.Value, weight.Value, condition.Value);
            float radius = OreCatalog.RadiusOf(weight.Value);
            var colors = Heavy ? Heavy.Materials : OreShapes.Materials(kind.Value, Template);
            OreRubble.Burst(transform.position, colors[0], radius * .62f, 9, 3.4f);
            OreRubble.Burst(transform.position, colors[1], radius * .30f, 14, 4.6f);
            OrePopup.Show(((IOreInfo)this).LabelPoint, "SHATTERED  -$" + lost, new Color(1f, .20f, .16f), 1.5f);
            if (impactEffect) Instantiate(impactEffect, transform.position, Quaternion.identity).Play(1f, ChipLook);
            Hide();
        }

        private void Hide()
        {
            model.enabled = false;
            shape.enabled = false;
        }

        // A short squash after a damaging hit.
        private void Punch()
        {
            if (punch <= 0f) return;
            punch = Mathf.MoveTowards(punch, 0f, Time.deltaTime / .28f);
            float wave = Mathf.Sin(punch * Mathf.PI * 3f) * punch * .22f;
            Visual.localScale = new Vector3(1f + wave, 1f - wave, 1f + wave);
        }
    }
}

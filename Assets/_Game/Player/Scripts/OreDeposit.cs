using System.Collections.Generic;
using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // One solid rock with an ore sticking out of it. Each hit breaks a piece off where it landed. When
    // the stone around the ore is gone, the ore falls out with its own physics. The rest of the rock
    // stays and can be dug away completely.
    // Local +Y points away from the surface, so it also works on a wall. The ore is on the +Z side.
    [RequireComponent(typeof(NetworkObject))]
    public sealed class OreDeposit : NetworkBehaviour, IOreInfo, IOreDeposit
    {
        [SerializeField] private MiningSettings settings;
        [SerializeField] private OreItem orePrefab;
        [SerializeField] private GameObject[] solids;    // the old one-piece model, only its material is used
        [SerializeField] private ParticleSystem debris;
        private readonly NetworkVariable<byte> kind = new();
        private readonly NetworkVariable<float> weight = new(1f);
        private readonly NetworkVariable<int> seed = new();
        private readonly NetworkVariable<bool> released = new();
        private NetworkList<Vector4> bites;   // local position and radius of every piece broken off

        private int setupType, setupSeed;
        private float setupKg;
        private OreBoulder boulder;
        private GameObject rock, core;
        private Mesh mesh;
        private MeshCollider shell;
        private Collider coreHull;
        private Material skin, inner;
        private int applied;
        private readonly List<Vector3> loose = new();

        public int OreTypeId => kind.Value;
        public float WeightKg => weight.Value;
        public int Value => OreCatalog.Main.ValueOf(kind.Value, weight.Value);
        public float Condition => 1f;
        public bool Released => released.Value;
        // Stone left around the ore and in the whole rock, 1 to 0.
        public float Grip => boulder == null ? 0f : boulder.Grip;
        public float RockLeft => boulder == null ? 0f : boulder.Left;
        // Nothing left to hit.
        public bool Depleted => boulder == null || (released.Value && !rock.activeSelf);
        internal Vector3 GemPoint => transform.TransformPoint(boulder.Gem);
        internal Vector3 GemWay => transform.TransformDirection(boulder.GemWay);
        bool IOreInfo.HasInfo => IsSpawned && kind.Value != 0 && !released.Value;
        Vector3 IOreInfo.LabelPoint => boulder == null ? transform.position : GemPoint + GemWay * (boulder.GemRadius * .5f) + Vector3.up * (boulder.GemRadius + .05f);

        private void Awake() => bites = new NetworkList<Vector4>();

        // Host only, between Instantiate and Spawn. Without it the deposit rolls its own ore.
        public void ServerSetup(int typeId, float kg, int shapeSeed)
        {
            setupType = typeId;
            setupKg = kg;
            setupSeed = shapeSeed;
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                if (setupType == 0)
                {
                    var random = new System.Random(Random.Range(1, int.MaxValue));
                    OreCatalog.Main.Roll(random, OreCatalog.Main.worstMultiplier, out setupType, out setupKg);
                    setupSeed = random.Next(1, int.MaxValue);
                }
                weight.Value = setupKg;
                seed.Value = setupSeed;
                released.Value = false;
                bites.Clear();
                kind.Value = (byte)setupType;
            }
            Build();
            bites.OnListChanged += Bitten;
            released.OnValueChanged += Fall;
            OreHologram.Ensure();
        }

        public override void OnNetworkDespawn()
        {
            bites.OnListChanged -= Bitten;
            released.OnValueChanged -= Fall;
            setupType = 0;
            Clear();
        }

        public override void OnDestroy()
        {
            Clear();
            base.OnDestroy();
        }

        private void Clear()
        {
            if (rock) Destroy(rock);
            if (core) Destroy(core);
            if (mesh) Destroy(mesh);
            if (inner) Destroy(inner);
            boulder = null;
        }

        private void Build()
        {
            Clear();
            skin = solids[0].GetComponentInChildren<MeshRenderer>(true).sharedMaterial;
            foreach (var solid in solids) solid.SetActive(false);
            // Freshly broken stone is lighter than the skin.
            inner = new Material(skin);
            inner.SetColor("_BaseColor", Color.Lerp(skin.GetColor("_BaseColor"), Color.white, .22f));

            debris.GetComponent<ParticleSystemRenderer>().sharedMaterial = inner;

            var type = OreCatalog.Main.Get(kind.Value);
            float radius = OreCatalog.RadiusOf(weight.Value);
            boulder = new OreBoulder(seed.Value, radius);
            mesh = new Mesh { name = "Boulder" };
            mesh.MarkDynamic();
            rock = Part("Boulder", mesh);
            rock.GetComponent<MeshRenderer>().sharedMaterials = new[] { skin, inner };
            shell = rock.AddComponent<MeshCollider>();

            core = Part("Ore core", OreShapes.Build(type.shape, seed.Value, radius, 0f));
            core.GetComponent<MeshRenderer>().sharedMaterials = OreShapes.Materials(kind.Value, orePrefab.Template);
            core.transform.localPosition = boulder.Gem;
            core.transform.localRotation = Quaternion.FromToRotation(Vector3.up, boulder.GemWay);
            var hull = core.AddComponent<MeshCollider>();
            hull.convex = true;
            hull.sharedMesh = OreShapes.Hull(type.shape, seed.Value, radius);
            coreHull = hull;

            // Late joiners get the current state without replaying the hits.
            for (applied = 0; applied < bites.Count; applied++) Bite(bites[applied]);
            Refresh();
            core.SetActive(!released.Value);
        }

        private GameObject Part(string name, Mesh shape)
        {
            var part = new GameObject(name) { layer = gameObject.layer };
            part.transform.SetParent(transform, false);
            part.AddComponent<MeshFilter>().sharedMesh = shape;
            part.AddComponent<MeshRenderer>();
            return part;
        }

        private void Bite(Vector4 bite)
        {
            loose.Clear();
            boulder.Bite(bite, bite.w, loose);
            // The last crumbs give way at once, so nobody hunts for them.
            if (boulder.Left < .05f) boulder.Clear();
        }

        private void Refresh()
        {
            bool solid = boulder.Fill(mesh);
            shell.sharedMesh = null;
            if (solid) shell.sharedMesh = mesh;
            rock.SetActive(solid);
        }

        private void Bitten(NetworkListEvent<Vector4> change)
        {
            if (boulder == null || applied >= bites.Count) return;
            for (; applied < bites.Count; applied++)
            {
                var bite = bites[applied];
                Bite(bite);
                var place = transform.TransformPoint(bite);
                var away = (place - transform.TransformPoint(boulder.Center)).normalized;
                OreRubble.Burst(place + away * (bite.w * .4f), inner, bite.w * .32f, 8, 2.6f, away);
                OreRubble.Burst(place + away * (bite.w * .4f), skin, bite.w * .14f, 9, 3.3f, away);
                // Pieces that lost their support come down too.
                for (int i = 0; i < loose.Count; i += Mathf.Max(1, loose.Count / 5))
                    OreRubble.Burst(transform.TransformPoint(loose[i]), skin, .06f, 2, .9f, away);
                debris.transform.position = place;
                // The particles were made for whole rocks. These are only splinters.
                for (int i = 0; i < 16; i++)
                    debris.Emit(new ParticleSystem.EmitParams { startSize = Random.Range(.03f, .09f) }, 1);
            }
            Refresh();
        }

        private void Fall(bool before, bool now)
        {
            if (core) core.SetActive(!now);
        }

        internal bool IsCore(Collider hit) => hit == coreHull;

        // Returns true when this hit released the ore. "direction" is the way the pickaxe was going.
        public bool ServerHit(Vector3 point, Vector3 direction, bool onOre)
        {
            if (!IsServer || !IsSpawned || Depleted) return false;
            float radius = settings.biteRadius;
            Vector3 spot = transform.InverseTransformPoint(point);
            if (!onOre) spot += transform.InverseTransformDirection(direction).normalized * (radius * .25f);
            // OnListChanged runs on the host at once, so the rock is already up to date on the next line.
            bites.Add(released.Value ? new Vector4(spot.x, spot.y, spot.z, radius) : boulder.Aim(spot, onOre, radius));
            if (released.Value || boulder.Grip > settings.releaseAt) return false;

            var origin = GemPoint;
            var way = GemWay;
            var turn = core.transform.rotation;
            released.Value = true;
            // Make room, so the ore does not start inside the stone. Only the host simulates the fall.
            bites.Add(new Vector4(boulder.Gem.x, boulder.Gem.y, boulder.Gem.z, boulder.GemRadius * 1.25f + .05f));
            var item = Instantiate(orePrefab, origin + way * .05f, turn);
            item.ServerSetup(kind.Value, weight.Value, seed.Value, settings);
            item.NetworkObject.Spawn(true);
            item.Launch(Vector3.ProjectOnPlane(way, Vector3.up).normalized * 1.6f);
            return true;
        }
    }
}

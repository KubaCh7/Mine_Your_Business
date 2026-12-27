using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // An ore inside a shell of rocks. Each hit removes the rock that was hit. When about a third of
    // the shell is left, the rest crumbles and the ore falls out with its own physics.
    // Local +Y points away from the surface, so it also works on a wall.
    [RequireComponent(typeof(NetworkObject))]
    public sealed class OreDeposit : NetworkBehaviour, IOreInfo
    {
        [SerializeField] private MiningSettings settings;
        [SerializeField] private OreItem orePrefab;
        [SerializeField] private GameObject[] solids;    // the old one-piece model, only its materials are used
        [SerializeField] private ParticleSystem debris;
        private readonly NetworkVariable<byte> kind = new();
        private readonly NetworkVariable<float> weight = new(1f);
        private readonly NetworkVariable<int> seed = new();
        private readonly NetworkVariable<int> removed = new();   // one bit per rock

        private int setupType, setupSeed;
        private float setupKg;
        private GameObject[] rocks;
        private GameObject core;
        private Collider coreHull;
        private Material stone;
        private float shellRadius;

        public int OreTypeId => kind.Value;
        public float WeightKg => weight.Value;
        public int Value => OreCatalog.Main.ValueOf(kind.Value, weight.Value);
        public float Condition => 1f;
        public int RocksLeft => RockCount - Bits(removed.Value);
        public bool Depleted => kind.Value != 0 && RocksLeft <= Mathf.FloorToInt(RockCount * settings.releaseAt);
        bool IOreInfo.HasInfo => IsSpawned && kind.Value != 0 && !Depleted;
        Vector3 IOreInfo.LabelPoint => transform.TransformPoint(Center) + Vector3.up * shellRadius;

        // Bigger ores sit in bigger shells.
        private int RockCount => Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(settings.minShellRocks, settings.maxShellRocks,
            Mathf.InverseLerp(1f, 25f, weight.Value))), 4, 24);
        private float CoreRadius => OreCatalog.RadiusOf(weight.Value);
        private Vector3 Center => Vector3.up * Mathf.Max(CoreRadius + .05f, (CoreRadius + .2f) * .62f);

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
                removed.Value = 0;
                kind.Value = (byte)setupType;
            }
            removed.OnValueChanged += Crumble;
            Build();
            OreHologram.Ensure();
        }

        public override void OnNetworkDespawn()
        {
            removed.OnValueChanged -= Crumble;
            setupType = 0;
            Clear();
        }

        private void Clear()
        {
            if (rocks != null)
                foreach (var rock in rocks)
                    if (rock) Destroy(rock);
            rocks = null;
            if (core) Destroy(core);
        }

        private void Build()
        {
            Clear();
            stone = solids[0].GetComponentInChildren<MeshRenderer>(true).sharedMaterial;
            foreach (var solid in solids) solid.SetActive(false);
            var type = OreCatalog.Main.Get(kind.Value);
            var random = new System.Random(seed.Value);
            shellRadius = CoreRadius + .2f;

            core = Part("Ore core", OreShapes.Build(type.shape, seed.Value, CoreRadius, 0f),
                OreShapes.Hull(type.shape, seed.Value, CoreRadius));
            core.GetComponent<MeshRenderer>().sharedMaterials = OreShapes.Materials(kind.Value, orePrefab.Template);
            core.transform.localPosition = Center;
            coreHull = core.GetComponent<Collider>();

            // Spread the rocks evenly over everything above the surface.
            int count = RockCount;
            rocks = new GameObject[count];
            float size = shellRadius * Mathf.Sqrt(2.6f / count) * 1.12f;
            float turn = OreShapes.Range(random, 0f, 6.28f);
            for (int i = 0; i < count; i++)
            {
                float y = Mathf.Lerp(1f, -.28f, (i + .5f) / count), a = turn + i * 2.39996f, r = Mathf.Sqrt(1f - y * y);
                var way = new Vector3(r * Mathf.Cos(a), y, r * Mathf.Sin(a));
                var mesh = OreShapes.Rock(random.Next(), size * OreShapes.Range(random, .9f, 1.18f));
                rocks[i] = Part("Shell rock", mesh, mesh);
                rocks[i].GetComponent<MeshRenderer>().sharedMaterial = stone;
                rocks[i].transform.localPosition = Center + way * (shellRadius * .84f);
                rocks[i].transform.localRotation = Quaternion.Euler(0, OreShapes.Range(random, 0f, 360f), 0);
            }
            ShowState();
        }

        private GameObject Part(string name, Mesh mesh, Mesh hull)
        {
            var part = new GameObject(name) { layer = gameObject.layer };
            part.transform.SetParent(transform, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            part.AddComponent<MeshRenderer>();
            var shape = part.AddComponent<MeshCollider>();
            shape.convex = true;
            shape.sharedMesh = hull;
            return part;
        }

        // Late joiners get the current state without replaying the collapse.
        private void ShowState()
        {
            for (int i = 0; i < rocks.Length; i++) rocks[i].SetActive(!Depleted && (removed.Value & 1 << i) == 0);
            core.SetActive(!Depleted);
        }

        private void Crumble(int before, int now)
        {
            if (rocks == null) return;
            bool open = Depleted;
            for (int i = 0; i < rocks.Length; i++)
            {
                if (!rocks[i].activeSelf || (!open && (now & 1 << i) == 0)) continue;
                var place = rocks[i].transform.position;
                OreRubble.Burst(place, stone, shellRadius * .24f, open ? 4 : 6, 2.1f);
                debris.transform.position = place;
                debris.Emit(open ? 8 : 5);
            }
            ShowState();
        }

        internal bool IsCore(Collider hit) => hit == coreHull;

        private static int Bits(int mask)
        {
            int count = 0;
            for (; mask != 0; mask &= mask - 1) count++;
            return count;
        }

        // Returns true when this hit released the ore.
        public bool ServerHit(Vector3 point)
        {
            if (!IsServer || !IsSpawned || Depleted) return false;
            int nearest = -1;
            float best = float.MaxValue;
            for (int i = 0; i < rocks.Length; i++)
            {
                if ((removed.Value & 1 << i) != 0) continue;
                float distance = (rocks[i].GetComponent<Collider>().ClosestPoint(point) - point).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                nearest = i;
            }
            if (nearest < 0) return false;
            removed.Value |= 1 << nearest;
            if (!Depleted) return false;

            // The shell and the core are gone now, so the ore has room. Only the host simulates the fall.
            var origin = transform.TransformPoint(Center);
            var direction = Vector3.ProjectOnPlane(point - origin, Vector3.up).normalized;
            var item = Instantiate(orePrefab, origin, transform.rotation);
            item.ServerSetup(kind.Value, weight.Value, seed.Value, settings);
            item.NetworkObject.Spawn(true);
            item.Launch(direction);
            return true;
        }
    }
}

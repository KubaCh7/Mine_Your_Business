using System.Collections.Generic;
using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // One solid rock with an ore sticking out of it, on the floor or (in the caves) grown together with a wall. Each hit breaks a piece off where it landed. When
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
        private readonly List<GameObject> crumbs = new();   // one for each of boulder.Crumbs, null = none there
        private Mesh mesh;
        private MeshCollider shell;
        private Collider coreHull;
        private Material skin, inner;
        private Material wallRock;   // the rock of the cave, when the deposit sits in a wall
        private Color32 wallLook;
        private Material wallSkin;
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
            foreach (var crumb in crumbs)
                if (crumb) Destroy(crumb);
            crumbs.Clear();
            if (mesh) Destroy(mesh);
            if (inner) Destroy(inner);
            if (wallSkin) Destroy(wallSkin);
            boulder = null;
        }

        private void Build()
        {
            Clear();
            skin = solids[0].GetComponentInChildren<MeshRenderer>(true).sharedMaterial;
            foreach (var solid in solids) solid.SetActive(false);
            bool wall = transform.up.y < .7f;
            wallRock = null;
            if (wall && GameServices.World != null && GameServices.World.WallLook(transform.position, out wallRock, out wallLook))
            {
                // The splinters use the ordinary material in the colour of this wall.
                skin = wallSkin = new Material(skin);
                skin.SetColor("_BaseColor", (Color)new Color32(wallLook.r, wallLook.g, wallLook.b, 255));
            }
            // Freshly broken stone is lighter than the skin.
            inner = new Material(skin);
            inner.SetColor("_BaseColor", Color.Lerp(skin.GetColor("_BaseColor"), Color.white, .22f));

            debris.GetComponent<ParticleSystemRenderer>().sharedMaterial = inner;

            var type = OreCatalog.Main.Get(kind.Value);
            float radius = OreCatalog.RadiusOf(weight.Value);
            boulder = new OreBoulder(seed.Value, radius, wall);
            mesh = new Mesh { name = "Boulder" };
            mesh.MarkDynamic();
            rock = Part("Boulder", mesh);
            rock.GetComponent<MeshRenderer>().sharedMaterials = wallRock ? new[] { wallRock, wallRock } : new[] { skin, inner };
            shell = rock.AddComponent<MeshCollider>();

            core = Part("Ore core", OreShapes.Build(type.shape, seed.Value, radius, 0f));
            core.GetComponent<MeshRenderer>().sharedMaterials = OreShapes.Materials(kind.Value, orePrefab.Template);
            core.transform.localPosition = boulder.Gem;
            core.transform.localRotation = Quaternion.FromToRotation(Vector3.up, boulder.GemWay);
            var hull = core.AddComponent<MeshCollider>();
            hull.convex = true;
            hull.sharedMesh = OreShapes.Hull(type.shape, seed.Value, radius);
            coreHull = hull;

            for (int i = 0; i < boulder.Crumbs.Length; i++)
            {
                var at = boulder.Crumbs[i];
                if (at.w <= 0f)
                {
                    crumbs.Add(null);
                    continue;
                }
                var crumb = Part("Ore crumb", OreShapes.Build(type.shape, seed.Value + i + 1, at.w, 0f));
                crumb.GetComponent<MeshRenderer>().sharedMaterials = core.GetComponent<MeshRenderer>().sharedMaterials;
                crumb.transform.localPosition = at;
                crumb.transform.localRotation = Quaternion.Euler(i * 67f, i * 131f, i * 29f);
                crumbs.Add(crumb);
            }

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
            if (solid && wallRock) Paint();
            shell.sharedMesh = null;
            if (solid) shell.sharedMesh = mesh;
            rock.SetActive(solid);
            // A crumb goes with the stone it sits in.
            for (int i = 0; i < crumbs.Count; i++)
                if (crumbs[i]) crumbs[i].SetActive(solid && boulder.At((Vector3)boulder.Crumbs[i] - Vector3.up * .04f) > 0f);
        }

        // The cave's rock takes its colour from the corners of the mesh: here that of the wall around, lighter where it is freshly broken.
        private void Paint()
        {
            var looks = new Color32[mesh.vertexCount];
            var light = new List<Vector4>(looks.Length);
            for (int i = 0; i < looks.Length; i++) light.Add(new Vector4(.85f, 0f, .3f, 0f));
            for (int part = 0; part < 2; part++)
            {
                var corners = mesh.GetTriangles(part);
                for (int i = 0; i < corners.Length; i++)
                {
                    float tone = (part == 0 ? 1f : 1.3f);
                    looks[corners[i]] = new Color32(Tone(wallLook.r, tone), Tone(wallLook.g, tone), Tone(wallLook.b, tone), wallLook.a);
                }
            }
            mesh.SetColors(looks);
            mesh.SetUVs(0, light);
        }

        private static byte Tone(byte part, float tone) => (byte)Mathf.Clamp(part * tone, 0f, 255f);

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
            var item = Instantiate(orePrefab, origin + way * (transform.up.y < .7f ? .05f + boulder.GemRadius * .5f : .05f), turn);
            item.ServerSetup(kind.Value, weight.Value, seed.Value, settings);
            item.NetworkObject.Spawn(true);
            item.Launch(Vector3.ProjectOnPlane(way, Vector3.up).normalized * 1.6f);
            return true;
        }
    }
}

using System.Collections.Generic;
using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // An ore and the stone that holds it. On the floor it is one solid rock with the ore sticking out: each hit breaks a
    // piece off where it landed, and the rest of the rock can be dug away completely. In a wall there is no rock of its
    // own: the ore sits straight in the wall of the cave, and the hits dent that wall like any other (IWallDigger).
    // In both, the ore falls out with its own physics when the stone around it is gone.
    // Local +Y points away from the surface. On a floor the ore is on the +Z side.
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
        private readonly NetworkVariable<float> rise = new();   // in a wall: how far the visible rock stands out of the wall that stops a player
        private NetworkList<Vector4> bites;   // local position and radius of every piece broken off

        private int setupType, setupSeed;
        private float setupKg;
        private OreBoulder boulder;
        private GameObject rock, core;
        private GameObject crumbs;            // all the small pieces round it, null = none
        private OreShapes.Pieces pieces;
        private readonly List<Vector4> crumbSpots = new();   // of boulder.Crumbs, one for each piece
        private bool[] crumbThere;
        private Mesh mesh;
        private MeshCollider shell;
        private Collider coreHull;
        private Material skin, inner;
        private Material wallSkin;
        private bool wall;
        private static readonly List<OreDeposit> inWalls = new();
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
        public bool Depleted => boulder == null || (released.Value && (wall || !rock.activeSelf));
        internal Vector3 GemPoint => Place(boulder.Gem);
        // From the measures of the boulder to the world, and back.
        private Vector3 Lift => Vector3.up * (wall ? rise.Value : 0f);
        private Vector3 Place(Vector3 point) => transform.TransformPoint(point + Lift);
        internal Vector3 GemWay => transform.TransformDirection(boulder.GemWay);
        bool IOreInfo.HasInfo => IsSpawned && kind.Value != 0 && !released.Value;
        Vector3 IOreInfo.LabelPoint => boulder == null ? transform.position : GemPoint + GemWay * (boulder.GemRadius * .5f) + Vector3.up * (boulder.GemRadius + .05f);

        // The ore whose stone a blow at this point of a wall breaks, or null.
        internal static OreDeposit Near(Vector3 point)
        {
            OreDeposit best = null;
            float nearest = float.MaxValue;
            foreach (var deposit in inWalls)
            {
                if (deposit.Depleted) continue;
                float distance = Vector3.Distance(deposit.GemPoint, point) - deposit.boulder.GemRadius;
                if (distance > .24f || distance >= nearest) continue;
                nearest = distance;
                best = deposit;
            }
            return best;
        }

        // The nearest ore that still sits in a wall.
        internal static bool Nearest(Vector3 from, float within, out Vector3 point)
        {
            point = default;
            float nearest = within;
            foreach (var deposit in inWalls)
            {
                if (deposit.Depleted || deposit.Released) continue;
                float distance = Vector3.Distance(deposit.GemPoint, from);
                if (distance >= nearest) continue;
                nearest = distance;
                point = deposit.GemPoint;
            }
            return nearest < within;
        }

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
                var world = GameServices.World;
                rise.Value = transform.up.y < .7f && world != null && world.CaveReady
                    ? Vector3.Dot(world.WallFace(transform.position, transform.up) - transform.position, transform.up) : 0f;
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
            inWalls.Remove(this);
            if (rock) Destroy(rock);
            if (core) Destroy(core);
            if (crumbs) Destroy(crumbs);
            crumbs = null;
            if (pieces != null && pieces.Mesh) Destroy(pieces.Mesh);
            pieces = null;
            crumbSpots.Clear();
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
            OreRubble.Use(skin);
            wall = transform.up.y < .7f;
            var world = GameServices.World;
            if (wall && world != null && world.WallLook(transform.position, out _, out var look))
            {
                // The splinters use the ordinary material in the colour of this wall.
                skin = wallSkin = new Material(skin);
                skin.SetColor("_BaseColor", new Color32(look.r, look.g, look.b, 255));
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
            rock.GetComponent<MeshRenderer>().sharedMaterials = new[] { skin, inner };
            shell = rock.AddComponent<MeshCollider>();

            core = Part("Ore core", OreShapes.Build(type.shape, seed.Value, radius, 0f));
            core.GetComponent<MeshRenderer>().sharedMaterials = OreShapes.Materials(kind.Value, orePrefab.Template);
            core.transform.localPosition = boulder.Gem + Lift;
            core.transform.localRotation = Quaternion.FromToRotation(Vector3.up, boulder.GemWay);
            var hull = core.AddComponent<MeshCollider>();
            hull.convex = true;
            hull.sharedMesh = OreShapes.Hull(type.shape, seed.Value, radius);
            coreHull = hull;

            var small = new List<(int, float, Vector3, Quaternion)>();
            for (int i = 0; i < boulder.Crumbs.Length; i++)
            {
                var at = boulder.Crumbs[i];
                if (at.w <= 0f) continue;
                // On the rock as it is there, which is never quite flat.
                var foot = Place(at);
                if (world != null && world.CaveReady) foot = world.WallFace(foot, transform.up);
                small.Add((seed.Value + i + 1, at.w, transform.InverseTransformPoint(foot - transform.up * (at.w * .15f)),
                    Quaternion.Euler(i * 23f % 40f - 20f, i * 131f, i * 17f % 40f - 20f)));
                crumbSpots.Add(at);
            }
            if (small.Count > 0)
            {
                pieces = new OreShapes.Pieces(type.shape, small);
                crumbs = Part("Ore crumbs", pieces.Mesh);
                crumbs.GetComponent<MeshRenderer>().sharedMaterials = core.GetComponent<MeshRenderer>().sharedMaterials;
                crumbThere = new bool[small.Count];
                System.Array.Fill(crumbThere, true);
            }

            if (wall) HideFarAway();

            // Late joiners get the current state without replaying the hits.
            for (applied = 0; applied < bites.Count; applied++) Bite(bites[applied]);
            Refresh();
            core.SetActive(!released.Value);
            if (wall) inWalls.Add(this);
        }

        // A cave has about a hundred ores with a handful of crumbs each. From about 60 m on nobody sees them in the dark,
        // so they are not drawn there, and the crumbs throw no shadows.
        private void HideFarAway()
        {
            var seen = new List<Renderer> { core.GetComponent<MeshRenderer>() };
            if (crumbs)
            {
                var draw = crumbs.GetComponent<MeshRenderer>();
                draw.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                seen.Add(draw);
            }
            if (!TryGetComponent<LODGroup>(out var group)) group = gameObject.AddComponent<LODGroup>();
            group.SetLODs(new[] { new LOD(.03f, seen.ToArray()) });
            group.RecalculateBounds();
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
            if (!wall && boulder.Left < .05f) boulder.Clear();
        }

        private void Refresh()
        {
            // In a wall the stone is that of the cave, here it only counts what still holds the ore.
            bool solid = !wall && boulder.Fill(mesh);
            shell.sharedMesh = null;
            if (solid) shell.sharedMesh = mesh;
            rock.SetActive(solid);
            // A crumb goes with the stone it sits in.
            if (pieces == null) return;
            bool changed = false;
            for (int i = 0; i < crumbThere.Length; i++)
            {
                bool there = boulder.At((Vector3)crumbSpots[i] - Vector3.up * .04f) > 0f;
                changed |= there != crumbThere[i];
                crumbThere[i] = there;
            }
            if (changed) pieces.Show(crumbThere);
        }

        private void Bitten(NetworkListEvent<Vector4> change)
        {
            if (boulder == null || applied >= bites.Count) return;
            for (; applied < bites.Count; applied++)
            {
                var bite = bites[applied];
                Bite(bite);
                var place = Place(bite);
                var away = wall ? transform.up : (place - transform.TransformPoint(boulder.Center)).normalized;
                OreRubble.Burst(place + away * (bite.w * .4f), inner, bite.w * .32f, 8, 2.6f, away);
                OreRubble.Burst(place + away * (bite.w * .4f), skin, bite.w * .14f, 9, 3.3f, away);
                // Pieces that lost their support come down too.
                for (int i = 0; i < loose.Count; i += Mathf.Max(1, loose.Count / 5))
                    OreRubble.Burst(Place(loose[i]), skin, .06f, 2, .9f, away);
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
            float sharp = 1f + CrewUpgrades.Of(Upgrade.Digging), radius = settings.biteRadius * sharp;
            Vector3 spot = transform.InverseTransformPoint(point) - Lift;
            if (wall) spot.y = Mathf.Clamp(spot.y, -.12f, .06f);
            if (!onOre) spot += transform.InverseTransformDirection(direction).normalized * (radius * .25f);
            // OnListChanged runs on the host at once, so the rock is already up to date on the next line.
            bites.Add(released.Value ? new Vector4(spot.x, spot.y, spot.z, radius) : boulder.Aim(spot, onOre, radius, sharp));
            Dent(bites[bites.Count - 1], settings.dentRadius * .8f, settings.dentDepth * .8f);
            if (released.Value || boulder.Grip > settings.releaseAt + (wall ? .15f : 0f)) return false;

            var origin = GemPoint;
            var way = GemWay;
            var turn = core.transform.rotation;
            released.Value = true;
            // Make room, so the ore does not start inside the stone. Only the host simulates the fall.
            bites.Add(new Vector4(boulder.Gem.x, boulder.Gem.y, boulder.Gem.z, boulder.GemRadius * 1.25f + .05f));
            // The hole it leaves.
            Dent(boulder.Gem, boulder.GemRadius * 1.5f + .1f, boulder.GemRadius);
            var item = Instantiate(orePrefab, origin + way * (wall ? .05f + boulder.GemRadius * .5f : .05f), turn);
            item.ServerSetup(kind.Value, weight.Value, seed.Value, settings);
            item.NetworkObject.Spawn(true);
            item.Launch(Vector3.ProjectOnPlane(way, Vector3.up).normalized * 1.6f);
            return true;
        }

        private void Dent(Vector3 spot, float radius, float depth)
        {
            if (wall) GameServices.Digger?.ServerDig(Place(new Vector3(spot.x, 0f, spot.z)), transform.up, radius, depth, true);
        }
    }
}

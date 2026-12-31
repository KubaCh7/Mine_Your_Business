using System.Collections.Generic;
using CaveTest;
using MineYourBusiness.Core;
using MineYourBusiness.Player;
using UnityEngine;

namespace MineYourBusiness.Audio
{
    // What a floor or a thing sounds like. For the ears only: how far the monster hears a step is still decided by
    // Footing. The models carry no material, but every triangle has a colour of the shared palette, and that tells
    // planks from sheet metal, concrete and carpet.
    internal static class Ground
    {
        internal enum Kind : byte { Stone, Metal, Wood, Dirt, Carpet }
        private static readonly string[] Names = { "stone", "metal", "wood", "dirt", "carpet" };
        internal static string Name(Kind kind) => Names[(int)kind];

        private static readonly string[] Planks = { "plank1", "plank2", "plank3", "wood", "dwood", "lwood", "board", "brown", "twig", "stick" };
        private static readonly string[] Sheets = { "rust", "steel", "iron", "copper", "chrome", "yellow", "red", "blue", "teal", "dteal", "orange", "dred", "navy", "dgreen" };
        private static readonly string[] CavePlanks = { "t1", "t2", "t3", "t4", "tend", "tend2", "twet1", "twet2", "twet3", "rt1", "rt2", "rt3" };
        private static readonly string[] CaveSheets = { "brass", "brass2", "cop", "fe1", "fe2", "fe3", "rail", "ru1", "ru2", "ru3", "pb1", "pb2", "pr1", "pr2", "py1", "py2", "pg1", "pg2", "pt1", "pt2" };
        private static readonly string[] CaveSoils = { "ms1", "ms2", "ms3", "lf1", "lf2", "lf3", "ca1", "ca2", "ca3", "cb1", "cb2", "cb3", "cc1", "cc2", "cc3", "cd1", "cd2", "cd3", "kp1", "kp2", "kp3", "cloth1", "cloth2", "ro1", "ro2" };
        private static readonly string[] Soils = { "soil", "straw", "leaf1", "leaf2", "leaf3", "green", "lgreen", "dry1", "dry2", "dry3" };
        private static readonly string[] IronParts = { "WINDA", "barierka", "Balustrada", "Suwnica" };

        // The colour of every triangle of a mesh, and the colour most of its upper side has.
        private sealed class Paint { public ushort[] Triangle; public int Top; }
        private static readonly Dictionary<Mesh, Paint> paints = new Dictionary<Mesh, Paint>();
        private static Dictionary<int, Kind> named, caveNamed;
        private static Color[] colours, metals;
        private static Material read;
        private static Game game;
        private static readonly RaycastHit[] hits = new RaycastHit[8];

        // The floor under the feet, as this machine sees it.
        internal static Kind Under(Vector3 feet, Transform self)
        {
            int count = Physics.RaycastNonAlloc(feet + Vector3.up * .35f, Vector3.down, hits, .95f, MinerBody.Solid, QueryTriggerInteraction.Ignore);
            int best = -1;
            for (int i = 0; i < count; i++)
                if (!hits[i].transform.IsChildOf(self) && (best < 0 || hits[i].distance < hits[best].distance)) best = i;
            return best < 0 ? Kind.Stone : Of(hits[best]);
        }

        private static Kind Of(RaycastHit hit)
        {
            var at = hit.collider.transform;
            if (hit.collider.TryGetComponent<Footing>(out var footing))
                return footing.surface switch
                {
                    Footing.MaterialKind.Metal => Kind.Metal,
                    Footing.MaterialKind.Wood => Kind.Wood,
                    Footing.MaterialKind.Dust => Kind.Dirt,
                    _ => Kind.Stone
                };
            // The colliders of the train and of the lift are plain boxes. Both have floors of sheet metal.
            var train = Platforms.Get(Platforms.Train);
            var lift = Platforms.Get(Platforms.Lift);
            if (train && at.IsChildOf(train) || lift && at.IsChildOf(lift)) return Kind.Metal;
            var filter = at.GetComponentInParent<MeshFilter>();
            if (!filter) return Rock();
            if (hit.normal.y > .7f && Carpeted(filter.transform, hit.point)) return Kind.Carpet;
            bool exact = filter.transform == at && hit.triangleIndex >= 0 && hit.collider is MeshCollider;
            return Painted(filter, exact ? hit.triangleIndex : -1, out var kind) ? kind : Rock();
        }

        // The carpets have cream, gold and blue parts too, which the colours alone would take for stone. So a carpet is
        // told by its place: the whole hall of the casino, and the round one that every quarters model has at one spot.
        private static readonly Vector2 RoundCarpet = new Vector2(-.3f, 27.6f);
        private const float RoundCarpetRadius = 1.27f, CarpetHeight = .2f;

        private static bool Carpeted(Transform model, Vector3 point)
        {
            string name = model.name;
            bool hall = name.Contains("Sala_CASINO"), quarters = !hall && name.Contains("Kwatera_");
            if (!hall && !quarters) return name.Contains("P_rug") || name.Contains("Dywan_kasyno");
            var at = model.InverseTransformPoint(point);
            if (at.y < -.05f || at.y > CarpetHeight) return false;   // the ceiling below, or a bed on the carpet
            return hall || (new Vector2(at.x, at.z) - RoundCarpet).sqrMagnitude < RoundCarpetRadius * RoundCarpetRadius;
        }

        // What a thing is mostly made of, for the sound it makes when it falls. False when nothing is known about it.
        internal static bool Made(Component thing, out Kind kind)
        {
            kind = Kind.Stone;
            var filter = thing ? thing.GetComponentInChildren<MeshFilter>() : null;
            return filter && Painted(filter, -1, out kind);
        }

        // The rock of a cave. In Fungal Hollow it is covered with soil and moss.
        private static Kind Rock()
        {
            if (!game) game = Object.FindAnyObjectByType<Game>();
            var world = game ? game.world : null;
            return world && world.cave != null && world.cave.spec.type == CaveType.FungalHollow ? Kind.Dirt : Kind.Stone;
        }

        private static bool Painted(MeshFilter filter, int triangle, out Kind kind)
        {
            kind = Kind.Stone;
            if (!filter.TryGetComponent<MeshRenderer>(out var look) || !Props.mat || !look.sharedMaterial) return false;
            var material = look.sharedMaterial;
            bool cave = CaveModels.mat && (material == CaveModels.mat || material == CaveModels.matOff);
            if (!cave && material != Props.mat && material != Props.matOff) return false;
            var paint = Read(filter.sharedMesh, cave ? 256 : 512);
            if (paint == null) return false;
            int colour = triangle >= 0 && triangle < paint.Triangle.Length ? paint.Triangle[triangle] : paint.Top;
            if (named == null || read != Props.mat || cave && caveNamed.Count == 0) Learn();
            if (!cave) kind = Sort(colour, filter.name);
            else if (!caveNamed.TryGetValue(colour, out kind)) kind = Kind.Stone;
            return true;
        }

        private static Paint Read(Mesh mesh, int palette)
        {
            if (!mesh || !mesh.isReadable) return null;
            if (paints.TryGetValue(mesh, out var paint)) return paint;
            var uv = mesh.uv;
            if (uv.Length == 0 || uv.Length != mesh.vertexCount) return paints[mesh] = null;
            var corners = mesh.triangles;
            var points = mesh.vertices;
            paint = new Paint { Triangle = new ushort[corners.Length / 3] };
            var area = new float[palette];
            for (int i = 0; i < paint.Triangle.Length; i++)
            {
                int a = corners[i * 3], colour = Mathf.Clamp((int)(uv[a].x * palette), 0, palette - 1);
                paint.Triangle[i] = (ushort)colour;
                area[colour] += Mathf.Abs(Vector3.Cross(points[corners[i * 3 + 1]] - points[a], points[corners[i * 3 + 2]] - points[a]).y);
            }
            for (int i = 1; i < palette; i++) if (area[i] > area[paint.Top]) paint.Top = i;
            return paints[mesh] = paint;
        }

        private static Kind Sort(int colour, string model)
        {
            if (named.TryGetValue(colour, out var known)) return known;
            foreach (string part in IronParts) if (model.Contains(part)) return Kind.Metal;
            // The palette of the lobby has no names, only colours.
            if (metals[colour].r > .22f) return Kind.Metal;
            Color.RGBToHSV(colours[colour].gamma, out float hue, out float strong, out _);
            hue *= 360;
            if (strong > .2f && hue >= 15 && hue <= 42) return Kind.Wood;
            if (strong > .15f && (hue < 15 || hue > 280) && (model.Contains("Sala_") || model.Contains("Kwatera"))) return Kind.Carpet;
            return Kind.Stone;
        }

        private static void Learn()
        {
            read = Props.mat;
            named = new Dictionary<int, Kind>();
            caveNamed = new Dictionary<int, Kind>();
            Learn(Planks, Kind.Wood);
            Learn(Sheets, Kind.Metal);
            Learn(Soils, Kind.Dirt);
            if (CaveModels.mat)
            {
                LearnCave(CavePlanks, Kind.Wood);
                LearnCave(CaveSheets, Kind.Metal);
                LearnCave(CaveSoils, Kind.Dirt);
            }
            colours = ((Texture2D)read.GetTexture("_Pal")).GetPixels();
            metals = ((Texture2D)read.GetTexture("_Mg")).GetPixels();
        }

        private static void Learn(string[] names, Kind kind)
        {
            foreach (var name in names)
            {
                int colour = (int)(Props.Uv(name).x * 512);
                if (colour > 0) named[colour] = kind;   // 0 also stands for a name that is not there
            }
        }

        private static void LearnCave(string[] names, Kind kind)
        {
            foreach (var name in names)
            {
                int colour = (int)(CaveModels.Uv(name).x * 256);
                if (colour > 0) caveNamed[colour] = kind;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() { paints.Clear(); named = caveNamed = null; read = null; game = null; }
    }
}

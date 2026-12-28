using UnityEngine;

namespace MineYourBusiness.Player
{
    // One visual per rig, reused on subsequent drinks. The host supplies the animation clock.
    internal sealed class DrinkGlass
    {
        private readonly Transform root, contents;
        private readonly Material glass, liquid, accent, shine;
        // See-through walls. The material sits in Resources, so builds keep it and its shader variant.
        private static Material clear;
        private static Mesh tube;
        private readonly int layer;
        private Transform fracture, pool, orb, snapFlash;
        private Transform[] drops;
        private Material crack;
        private float spread;
        internal Vector3 Hull => IsShot ? new Vector3(.085f, .122f, .085f) :
            IsWhisky ? new Vector3(.16f, .153f, .16f) :
            Mix != 0 ? new Vector3(.135f, .188f, .135f) : new Vector3(.167f, .238f, .167f);


        public NoiseLure.Kind Kind { get; }
        private bool IsShot => Kind == NoiseLure.Kind.Vodka;
        private bool IsWhisky => Kind == NoiseLure.Kind.Whisky;
        public int Mix { get; }

        public DrinkGlass(Transform parent, Renderer sample, NoiseLure.Kind kind, int mix)
        {
            Kind = kind;
            Mix = mix;
            root = new GameObject(IsWhisky ? "Whisky" : mix != 0 ? "???" : IsShot ? "Vodka shot" : "Beer mug").transform;
            root.SetParent(parent, false);
            layer = sample.gameObject.layer;
            Material Tint(Color color) => new Material(sample.sharedMaterial) { color = color };
            glass = Tint(new Color(.65f, .82f, .88f));
            liquid = Tint(IsWhisky ? new Color(.76f, .29f, .036f) :
                mix != 0 ? MysteryMix.Bottom(mix) : IsShot ? new Color(.36f, .84f, 1f) : new Color(1f, .55f, .035f));
            accent = Tint(IsWhisky ? new Color(1f, .55f, .09f) :
                mix != 0 ? MysteryMix.Top(mix) : IsShot ? new Color(.04f, .24f, .56f) : new Color(1f, .96f, .81f));
            shine = Tint(new Color(.94f, 1f, 1f));

            if (IsWhisky)
            {
                contents = BuildRocksGlass();
                return;
            }
            if (mix != 0)
            {
                contents = BuildTumbler();
                return;
            }
            if (IsShot)
            {
                contents = BuildShot();
                return;
            }

            // Heavy glass base, fluted sides, rounded handle and a rolled lip.
            Part(root, glass, PrimitiveType.Cylinder, Vector3.down * .112f, new Vector3(.173f,.012f,.173f));
            Part(root, shine, PrimitiveType.Cylinder, Vector3.down * .103f, new Vector3(.169f,.002f,.169f));
            Vector3 last = new Vector3(.074f, .078f, 0);
            for (int i = 1; i <= 8; i++)
            {
                float a = i * Mathf.PI / 8;
                var point = new Vector3(.074f + .079f * Mathf.Sin(a), .078f * Mathf.Cos(a), 0);
                Bar(last, point, .023f, glass);
                last = point;
            }
            last = new Vector3(.082f, .113f, 0);
            for (int i = 1; i <= 20; i++)
            {
                float a = i * Mathf.PI / 10;
                var point = new Vector3(.082f * Mathf.Cos(a), .113f, .082f * Mathf.Sin(a));
                Bar(last, point, .009f, shine);
                if (i % 2 == 0) Bar(point - .012f * Vector3.up, point - .21f * Vector3.up, .005f, glass);
                last = point;
            }

            // Open at the top so the foam remains visible as the mug tilts.
            Wall(.084f, -.106f, .113f);

            contents = new GameObject("Amber and foam").transform;
            contents.SetParent(root, false);
            contents.localPosition = Vector3.down * .1f;
            Part(contents, liquid, PrimitiveType.Cylinder, Vector3.up * .092f, new Vector3(.162f,.092f,.162f));
            Part(contents, accent, PrimitiveType.Cylinder, Vector3.up * .197f, new Vector3(.163f,.015f,.163f));
            Part(contents, accent, PrimitiveType.Sphere, Vector3.up * .21f, new Vector3(.161f,.046f,.161f));
            for (int i = 0; i < 9; i++)
            {
                float a = i * Mathf.PI * 2 / 9;
                Part(contents, accent, PrimitiveType.Sphere,
                    new Vector3(.056f * Mathf.Cos(a), .209f, .056f * Mathf.Sin(a)),
                    Vector3.one * (.048f + .008f * (i % 3)));
            }
        }

        private Transform BuildRocksGlass()
        {
            // Wide, straight-sided rocks glass with a cut base and a thin rolled rim.
            Part(root, glass, PrimitiveType.Cylinder, Vector3.down * .066f, new Vector3(.16f, .014f, .16f));
            Part(root, shine, PrimitiveType.Cylinder, Vector3.down * .055f, new Vector3(.162f, .002f, .162f));
            Vector3 Rim(int i)
            {
                float a = i * Mathf.PI / 8;
                return new Vector3(.081f * Mathf.Cos(a), .073f, .081f * Mathf.Sin(a));
            }
            for (int i = 0; i < 16; i++)
            {
                Vector3 a = Rim(i), b = Rim(i + 1);
                Bar(a, b, .0045f, shine);
                if (i % 4 == 1) Bar(a, a - Vector3.up * .127f, .003f, glass);
                var edge = (a + b) * .5f - Vector3.up * .102f;
                Bar(a - Vector3.up * .129f, edge, .004f, glass);
                Bar(b - Vector3.up * .129f, edge, .004f, glass);
            }

            Wall(.081f, -.054f, .073f);
            var fill = new GameObject("Whisky on the rocks").transform;
            fill.SetParent(root, false);
            fill.localPosition = Vector3.down * .052f;
            Part(fill, liquid, PrimitiveType.Cylinder, Vector3.up * .035f, new Vector3(.154f, .035f, .154f));
            Part(fill, accent, PrimitiveType.Cylinder, Vector3.up * .071f, new Vector3(.155f, .002f, .155f));
            for (int i = -1; i <= 1; i += 2)
            {
                var ice = Part(fill, glass, PrimitiveType.Cube, new Vector3(i * .031f, .075f, i * .013f),
                    Vector3.one * .047f);
                ice.localRotation = Quaternion.Euler(i * 16, 29 * i, -11 * i);
                Part(ice, shine, PrimitiveType.Cube, new Vector3(-.25f, .505f, .29f), new Vector3(.36f, .02f, .12f));
            }
            return fill;
        }

        private Transform BuildTumbler()
        {
            Part(root, glass, PrimitiveType.Cylinder, Vector3.down * .085f, new Vector3(.134f, .01f, .134f));
            Part(root, shine, PrimitiveType.Cylinder, Vector3.down * .078f, new Vector3(.136f, .002f, .136f));
            Vector3 last = new Vector3(.068f, .092f, 0);
            for (int i = 1; i <= 16; i++)
            {
                float a = i * Mathf.PI / 8;
                var point = new Vector3(.068f * Mathf.Cos(a), .092f, .068f * Mathf.Sin(a));
                Bar(last, point, .005f, shine);
                if (i % 4 == 2) Bar(point, point - .17f * Vector3.up, .003f, glass);
                last = point;
            }
            Wall(.07f, -.077f, .092f);
            var fill = new GameObject("Swirl").transform;
            fill.SetParent(root, false);
            fill.localPosition = Vector3.down * .075f;
            Part(fill, liquid, PrimitiveType.Cylinder, Vector3.up * .047f, new Vector3(.13f, .047f, .13f));
            Part(fill, accent, PrimitiveType.Cylinder, Vector3.up * .118f, new Vector3(.13f, .031f, .13f));
            // Overlapping lobes make the boundary between the two colours curl around the glass.
            var rng = new System.Random(Mix);
            for (int i = 0; i < 10; i++)
            {
                float a = i * Mathf.PI / 5;
                float y = .088f + .017f * Mathf.Sin(2 * a);
                var edge = new Vector3(.045f * Mathf.Cos(a), y, .045f * Mathf.Sin(a));
                Part(fill, i % 2 == 0 ? liquid : accent, PrimitiveType.Sphere, edge,
                    new Vector3(.048f, .053f, .048f));
            }
            int count = rng.Next(2, 5);
            float rotation = (float)rng.NextDouble() * 6.28f;
            for (int i = 0; i < count; i++)
            {
                float a = rotation + i * 2f * Mathf.PI / count;
                var stem = new GameObject("Mushroom").transform;
                stem.SetParent(fill, false);
                stem.localPosition = new Vector3(.035f * Mathf.Cos(a), .143f, .035f * Mathf.Sin(a));
                stem.localRotation = Quaternion.Euler(rng.Next(-18, 19), rng.Next(360), rng.Next(-18, 19));
                stem.localScale = Vector3.one * (rng.Next(77, 116) / 100f);
                Part(stem, shine, PrimitiveType.Cylinder, .026f * Vector3.up, new Vector3(.013f,.027f,.013f));
                Part(stem, shine, PrimitiveType.Sphere, .045f * Vector3.up, new Vector3(.043f, .012f, .043f));
                Part(stem, i == 0 || rng.Next(2) == 0 ? liquid : accent, PrimitiveType.Sphere,
                    .054f * Vector3.up, new Vector3(.049f, .03f, .049f));
                for (int j = 0; j < 3; j++)
                {
                    float b = j * 2.0944f;
                    Part(stem, shine, PrimitiveType.Sphere,
                        new Vector3(.013f * Mathf.Cos(b), .066f, .013f * Mathf.Sin(b)), Vector3.one * .007f);
                }
            }
            return fill;
        }

        private Transform BuildShot()
        {
            Part(root, glass, PrimitiveType.Cylinder, Vector3.down * .052f, new Vector3(.082f, .01f, .082f));
            Wall(.046f, -.044f, .06f);
            var fill = new GameObject("Clear spirit").transform;
            fill.SetParent(root, false);
            fill.localPosition = Vector3.down * .042f;
            Part(fill, liquid, PrimitiveType.Cylinder, Vector3.up * .042f, new Vector3(.079f, .042f, .079f));
            Part(fill, shine, PrimitiveType.Cylinder, Vector3.up * .084f, new Vector3(.078f, .001f, .078f));
            Vector3 last = new Vector3(.044f, .06f, 0);
            for (int i = 1; i <= 12; i++)
            {
                float a = i * Mathf.PI / 6;
                var point = new Vector3(.044f * Mathf.Cos(a), .06f, .044f * Mathf.Sin(a));
                Bar(last, point, .004f, shine);
                if (i % 3 == 0)
                    Bar(point, new Vector3(.9f * point.x, -.046f, .9f * point.z), .003f, glass);
                last = point;
            }
            Part(root, accent, PrimitiveType.Cylinder, Vector3.down * .005f, new Vector3(.086f, .018f, .086f));
            var mark = new Vector3(0, -.005f, -.043f);
            Part(root, shine, PrimitiveType.Cube, mark, new Vector3(.028f, .009f, .003f));
            Part(root, shine, PrimitiveType.Cube, mark, new Vector3(.009f, .028f, .003f));
            return fill;
        }

        private Transform Part(Transform parent, Material material, PrimitiveType shape, Vector3 position, Vector3 size)
        {
            var part = GameObject.CreatePrimitive(shape);
            var collider = part.GetComponent<Collider>();
            if (collider)
            {
                collider.enabled = false;
                Object.Destroy(collider);
            }
            part.layer = layer;
            part.transform.SetParent(parent, false);
            part.transform.localScale = size;
            part.transform.localPosition = position;
            var renderer = part.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return part.transform;
        }

        // A round glass wall without a lid.
        private void Wall(float radius, float bottom, float top)
        {
            if (!clear) clear = Resources.Load<Material>("Glass");
            if (!tube) tube = Tube();
            var wall = Part(root, clear, PrimitiveType.Quad, Vector3.up * ((bottom + top) * .5f),
                new Vector3(radius, top - bottom, radius));
            wall.GetComponent<MeshFilter>().sharedMesh = tube;
        }

        // Open cylinder with radius 1 and height 1. The material draws both of its sides.
        private static Mesh Tube()
        {
            const int sides = 24;
            var points = new Vector3[(sides + 1) * 2];
            var normals = new Vector3[points.Length];
            var triangles = new int[sides * 6];
            for (int i = 0; i <= sides; i++)
            {
                float a = i * 2f * Mathf.PI / sides;
                var side = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                points[i * 2] = side + Vector3.down * .5f;
                points[i * 2 + 1] = side + Vector3.up * .5f;
                normals[i * 2] = normals[i * 2 + 1] = side;
                if (i == sides) break;
                int p = i * 2, t = i * 6;
                (triangles[t], triangles[t + 1], triangles[t + 2]) = (p, p + 1, p + 2);
                (triangles[t + 3], triangles[t + 4], triangles[t + 5]) = (p + 2, p + 1, p + 3);
            }
            return new Mesh { name = "Glass wall", hideFlags = HideFlags.HideAndDontSave,
                vertices = points, normals = normals, triangles = triangles };
        }

        private void Bar(Vector3 a, Vector3 b, float width, Material material, Transform parent = null)
        {
            var bar = Part(parent ? parent : root, material, PrimitiveType.Cube, (a + b) * .5f,
                new Vector3(width, width, (b - a).magnitude + width * .4f));
            bar.localRotation = Quaternion.LookRotation(b - a, Vector3.forward);
        }

        public void SetOnTable(bool visible)
        {
            root.localPosition = Vector3.zero;
            root.gameObject.SetActive(visible);
        }

        internal void Track(Vector3 point) => root.position = point;

        private void ShowCrack(bool visible)
        {
            if (visible && !fracture)
            {
                fracture = new GameObject("Chipped glass").transform;
                fracture.SetParent(root, false);
                crack = new Material(glass) { color = new Color(.075f, .17f, .21f) };
                float r = Hull.x * .515f, h = Hull.y;
                for (int i = 0; i < 3; i++)
                {
                    var q = Quaternion.Euler(0, i * 120, 0);
                    Vector3 OnWall(float x, float y) => q * new Vector3(x * r, y * h, -r);
                    var a = OnWall(-.16f, .48f);
                    var b = OnWall(.08f, .24f);
                    var c = OnWall(-.11f, .15f);
                    var d = OnWall(.12f, -.16f);
                    Bar(a, b, .0032f, crack, fracture);
                    Bar(b, c, .0032f, crack, fracture);
                    Bar(c, d, .0032f, crack, fracture);
                    Bar(c, OnWall(-.38f, .045f), .002f, crack, fracture);
                    Bar(b, OnWall(.29f, .31f), .002f, shine, fracture);
                }
            }
            if (fracture) fracture.gameObject.SetActive(visible);
        }

        internal void SyncWorld(NoiseLure item)
        {
            ShowCrack(item.Cracked);
            contents.gameObject.SetActive(!item.Empty && !item.Spilled);
            if (!item.Spilled)
            {
                if (pool) pool.gameObject.SetActive(false);
                spread = 0;
                return;
            }
            if (!pool)
            {
                pool = new GameObject("Spilled drink").transform;
                Part(pool, liquid, PrimitiveType.Sphere, Vector3.zero, new Vector3(.39f, .012f, .29f));
                for (int i = 0; i < 11; i++)
                {
                    float a = i * 2.4f;
                    Vector3 edge = new Vector3(Mathf.Cos(a) * .17f, .001f, Mathf.Sin(a) * .125f);
                    float size = .064f + .035f * Mathf.Cos(i * 4);
                    Part(pool, liquid, PrimitiveType.Sphere, edge, new Vector3(size, .009f, size));
                    Part(pool, i % 3 == 0 ? shine : accent, PrimitiveType.Sphere,
                        edge * .72f + Vector3.up * .004f, new Vector3(.024f, .004f, .015f));
                }
            }
            spread = Mathf.MoveTowards(spread, 1, Time.deltaTime * 4);
            float scale = spread * Mathf.SmoothStep(1, 0, item.RecallProgress / .44f);
            pool.gameObject.SetActive(scale > 0);
            pool.SetPositionAndRotation(item.SpillPoint, Quaternion.FromToRotation(Vector3.up, item.SpillNormal));
            pool.localScale = Vector3.one * (scale * Hull.x / .16f);
        }

        private void SnapFlash(NoiseLure item)
        {
            // Five short comic rays mark the instant the gloved fingers click.
            float age = item ? item.SnapAge : float.NegativeInfinity;
            if (age < 0 || age > .19f)
            {
                if (snapFlash) snapFlash.gameObject.SetActive(false);
                return;
            }
            if (!snapFlash)
            {
                snapFlash = new GameObject("Snap flash").transform;
                snapFlash.SetParent(root, false);
                for (int i = 0; i < 5; i++)
                {
                    float angle = (i - 2) * 34f;
                    var rotation = Quaternion.Euler(0, 0, angle);
                    var ray = Part(snapFlash, shine, PrimitiveType.Cube, rotation * Vector3.up * .053f,
                        new Vector3(.007f, i % 2 == 0 ? .045f : .024f, .006f));
                    ray.localRotation = rotation;
                }
            }
            snapFlash.gameObject.SetActive(true);
            float t = age / .19f;
            var point = root.lossyScale.x < .5f ? new Vector3(-.111f, .032f, .46f)
                : new Vector3(-.31f, 1.65f, .51f);
            snapFlash.SetPositionAndRotation(root.parent.TransformPoint(point), root.parent.rotation);
            snapFlash.localScale = Vector3.one * ((.53f + t) * Mathf.SmoothStep(1, 0, (t - .55f) / .45f));
        }

        internal void InHand(NoiseLure item, bool drinking)
        {
            SnapFlash(item);
            ShowCrack(item && item.Cracked);
            float t = item ? item.RecallProgress : 0f;
            float fill = drinking ? contents.localScale.y : !item || item.Empty ? 0f :
                item.Spilled ? Mathf.SmoothStep(0f, 1f, (t - .79f) / .21f) : 1f;
            contents.gameObject.SetActive(fill > .001f);
            contents.localScale = new Vector3(1, fill, 1);
            if (t <= 0 || t >= 1)
            {
                if (orb) orb.gameObject.SetActive(false);
                return;
            }
            if (!orb)
            {
                orb = new GameObject("Liquid return").transform;
                orb.SetParent(root, false);
                drops = new Transform[15];
                for (int i = 0; i < drops.Length; i++)
                    drops[i] = Part(orb, i == 0 || i % 4 != 0 ? liquid : accent,
                        PrimitiveType.Sphere, Vector3.zero, Vector3.one);
                Part(drops[0], shine, PrimitiveType.Sphere, new Vector3(-.2f, .28f, -.34f),
                    new Vector3(.21f, .105f, .14f));
            }
            orb.gameObject.SetActive(true);
            // The liquid starts at world scale and ends at the scale of the moving view model.
            float fly = Mathf.SmoothStep(0f, 1f, (t - .48f) / .48f);
            float gather = Mathf.SmoothStep(0f, 1f, t / .5f);
            float s = root.lossyScale.x;
            float size = Mathf.Lerp(1f, s, fly) / s;
            var mouth = root.TransformPoint(Vector3.up * Hull.y * .32f);
            var peak = root.parent.TransformPoint(new Vector3(-.06f, .07f, .65f));
            if (s > .5f) peak = mouth + Vector3.up * .32f - root.right * .24f;
            var center = Vector3.Lerp(peak, mouth, fly) + root.up * (.085f * s * Mathf.Sin(Mathf.PI * fly));
            var start = item.SpillPoint;
            for (int i = 0; i < drops.Length; i++)
            {
                var drop = drops[i];
                float a = i * 2.4f;
                float u = Mathf.SmoothStep(0, 1, (t - .012f * (i % 7)) / .42f);
                var offset = new Vector3(.156f * Mathf.Cos(a), 0, .13f * Mathf.Sin(a));
                var source = start + Quaternion.FromToRotation(Vector3.up, item.SpillNormal) * offset;
                var bend = (Vector3.up * (.19f + .025f * (i % 4)) + offset * .65f) * Mathf.Sin(u * Mathf.PI);
                drop.position = i == 0 ? center : Vector3.Lerp(source, peak, u) + bend;
                float diameter = i == 0 ? Hull.x * .76f * gather * Mathf.SmoothStep(1, 0, (t - .8f) / .19f)
                    * (1f + .055f * Mathf.Sin(t * 36)) : (.03f + .006f * (i % 4)) * Mathf.SmoothStep(1, 0, (u - .61f) / .39f);
                drop.localScale = Vector3.one * diameter * (i == 0 ? Mathf.Lerp(1.5f, 1f, fly) : size);
            }
        }

        public void Hide()
        {
            if (orb) orb.gameObject.SetActive(false);
            if (root.gameObject.activeSelf) root.gameObject.SetActive(false);
        }

        // Upright at one place, for the left hand. palm and stem say where a fist goes around the handle.
        internal void Stand(Vector3 place, Quaternion turn, out Vector3 palm, out Vector3 stem)
        {
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
            root.localPosition = place;
            root.localRotation = turn;
            palm = place + turn * Handle;
            stem = turn * Vector3.up;
        }

        private Vector3 Handle => IsWhisky ? new Vector3(.101f, -.031f, -.012f) :
            Mix != 0 ? new Vector3(.09f, -.038f, -.018f) : IsShot ? new Vector3(.068f, -.056f, 0) : new Vector3(.153f, 0, -.016f);

        public void Pose(float progress, Transform hand = null, Transform shoulder = null)
        {
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
            float raise = Mathf.SmoothStep(0, 1, progress / .2f);
            float sip = Mathf.SmoothStep(0, 1, (progress - .32f) / .29f)
                * Mathf.SmoothStep(1, 0, (progress - .78f) / .22f);
            float drain = Mathf.SmoothStep(0, 1, (progress - .53f) / .28f);
            contents.localScale = new Vector3(1, 1 - drain, 1);
            root.localPosition = hand
                ? Vector3.Lerp(new Vector3(.155f, -.115f - .4f * (1 - raise), .49f),
                    new Vector3(.018f, -.142f, .335f), sip)
                : Vector3.Lerp(new Vector3(.21f, .83f + .36f * raise, .48f),
                    new Vector3(.025f, 1.53f, .31f), sip);
            if ((IsWhisky || Mix != 0) && hand) root.localPosition += new Vector3(.035f, .015f, -.035f);
            if (IsShot && hand) root.localPosition += new Vector3(.045f, .035f, -.072f);
            root.localRotation = Quaternion.Euler(-7 - (IsShot ? 77 : 58) * sip, 8, -5 * sip);
            Vector3 handle = root.localRotation * Handle;
            if (shoulder)
            {
                Vector3 reach = (root.localPosition + handle - shoulder.localPosition).normalized;
                shoulder.localRotation = Quaternion.FromToRotation(Vector3.down, reach);
                root.localPosition = shoulder.localPosition + reach * .6f - handle;
                return;
            }
            hand.localPosition = root.localPosition + handle;
            hand.localRotation = root.localRotation * Quaternion.Euler(-12, -24, -98);
        }

        public void Dispose()
        {
            if (pool) Object.Destroy(pool.gameObject);
            if (crack) Object.Destroy(crack);
            Object.Destroy(glass);
            Object.Destroy(shine);
            Object.Destroy(liquid);
            Object.Destroy(accent);
            if (root) Object.Destroy(root.gameObject);
        }
    }
}

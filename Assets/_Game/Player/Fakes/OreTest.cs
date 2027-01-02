#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player.Fakes
{
    // Scripted check of ores, started by OreTools.RunOreTest. A failed check is logged as an error,
    // so the smoke test counts it. Editor only.
    public sealed class OreTest : MonoBehaviour
    {
        private static string Folder => Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs/SmokeTest");
        private static readonly Vector3 Place = new(300, 0, 300);
        private static string parts;
        private OreItem orePrefab;
        private OreDeposit depositPrefab;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Begin()
        {
            string flag = Path.Combine(Folder, "ores.flag");
            if (!File.Exists(flag)) return;
            parts = File.ReadAllText(flag).Trim();
            File.Delete(flag);
            File.WriteAllText(Path.Combine(Folder, "ores.txt"), "");
            new GameObject("Ore test").AddComponent<OreTest>();
        }

        private static void Write(string line) => File.AppendAllText(Path.Combine(Folder, "ores.txt"), line + "\n");

        private static void Check(bool good, string what)
        {
            Write((good ? "OK   " : "FAIL ") + what);
            if (!good) Debug.LogError("ORE TEST failed: " + what);
        }

        private IEnumerator Start()
        {
            while (!NetworkManager.Singleton || !NetworkManager.Singleton.IsServer || !NetworkManager.Singleton.LocalClient.PlayerObject)
                yield return null;
            yield return new WaitForSeconds(.5f);
            foreach (var entry in NetworkManager.Singleton.NetworkConfig.Prefabs.Prefabs)
            {
                if (!entry.Prefab) continue;
                if (entry.Prefab.TryGetComponent<OreDeposit>(out var deposit)) depositPrefab = deposit;
                if (entry.Prefab.TryGetComponent<OreItem>(out var ore) && !entry.Prefab.GetComponent<HeavyCrystal>()) orePrefab = ore;
            }
            Check(depositPrefab && orePrefab, "prefabs found");

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = Place + Vector3.down * .5f;
            floor.transform.localScale = new Vector3(60, 1, 60);
            Physics.SyncTransforms();

            CheckCatalog();
            foreach (var (name, part) in new (string, System.Func<IEnumerator>)[]
                     {
                         ("Pictures", Pictures), ("Steps", Steps), ("Holograms", Holograms), ("Mine", Mine), ("Rocks", Rocks),
                         ("Labels", Labels), ("Screens", Screens), ("Carry", Carry), ("Falls", Falls)
                     })
                if (parts == "all" || parts.Split(',').Contains(name)) yield return part();
            Write("scenario finished");
            UnityEditor.SessionState.SetBool("MineYourBusiness.SmokeTest.done", true);
        }

        private static int Id(string name) =>
            System.Array.FindIndex(OreCatalog.Main.types, type => type.name == name) + 1;

        private static void CheckCatalog()
        {
            var catalog = OreCatalog.Main;
            Check(Resources.Load<OreCatalog>("OreCatalog"), "catalog asset exists");
            Check(catalog.types.Length == 100, "100 ores, got " + catalog.types.Length);
            Check(catalog.types.Select(type => type.name).Distinct().Count() == catalog.types.Length, "every ore has its own name");
            for (int i = 1; i <= OreShapes.GreatModels; i++)
            {
                var (look, hull) = OreShapes.BuildGreat(i, 1f);
                Check(look.bounds.min.y > -.52f && look.bounds.max.y < .6f && look.bounds.extents.x < .67f && look.bounds.extents.z < .51f && hull.vertexCount > 100,
                    "big crystal " + i + " has the size the hands need, " + look.triangles.Length / 3 + " triangles");
            }
            bool pairs = OreShapes.GreatColours == 8;
            for (int model = 0; model < OreShapes.GreatModels; model++)
                for (int colour = 0; colour < OreShapes.GreatColours; colour++)
                    pairs &= OreShapes.GreatModel(OreShapes.GreatSeed(model, colour)) == model && OreShapes.GreatColour(OreShapes.GreatSeed(model, colour)) == colour;
            Check(pairs, "every big crystal comes in 8 colours");
            Check(catalog.Get(catalog.HeavyTypeId).name == "Heart of the Mountain", "the big crystal is the Heart of the Mountain");
            var random = new System.Random(7);
            foreach (float multiplier in new[] { 1f, 1.8f, 2.2f })
            {
                var seen = new int[5];
                double sum = 0;
                for (int i = 0; i < 20000; i++)
                {
                    catalog.Roll(random, multiplier, out int id, out float kg);
                    var type = catalog.Get(id);
                    seen[(int)type.rarity]++;
                    sum += catalog.ValueOf(id, kg);
                    if (kg < type.minKg - .06f || kg > type.maxKg + .06f || id == catalog.HeavyTypeId)
                    {
                        Check(false, "roll out of range: " + type.name + " " + kg);
                        return;
                    }
                }
                double average = sum / 20000;
                Write("     x" + multiplier + ": average " + average.ToString("0") + " $, about " +
                    (catalog.PoolFor(multiplier) / average).ToString("0") + " ores, rarities " + string.Join("/", seen));
                Check(seen[0] > seen[1] && seen[1] > seen[2] - 400 && seen[3] > seen[4], "rarities in order for x" + multiplier);
            }
        }

        private OreItem Drop(string name, float kg, Vector3 position)
        {
            var item = Instantiate(orePrefab, position, Quaternion.identity);
            item.ServerSetup(Id(name), kg, 11);
            item.NetworkObject.Spawn(true);
            return item;
        }

        private IEnumerator Mine()
        {
            foreach (float kg in new[] { 2f, 7f })
            {
                var deposit = Instantiate(depositPrefab, Place, Quaternion.identity);
                deposit.ServerSetup(Id("Ruby"), kg, 5);
                deposit.NetworkObject.Spawn(true);
                yield return null;
                int hits = 0;
                bool freed = false;
                Check(deposit.RockLeft == 1f && deposit.Grip == 1f, "the rock starts whole");
                while (!freed && hits < 30)
                {
                    float left = deposit.RockLeft;
                    freed = Strike(deposit, hits * 2.1f, .10f);
                    hits++;
                    if (deposit.RockLeft >= left) Check(false, "a hit must take some stone away");
                }
                var item = FindObjectsByType<OreItem>(FindObjectsSortMode.None)
                    .FirstOrDefault(ore => Vector3.Distance(ore.transform.position, Place) < 2f);
                Check(freed && hits >= 3 && hits <= 14, "ruby " + kg + " kg: " + hits + " hits");
                Check(deposit.RockLeft > .3f && !deposit.Depleted, "the rock stays, left " + deposit.RockLeft.ToString("0.00"));
                CheckLateJoin(deposit, 5, kg);
                Check(item && Mathf.Approximately(item.WeightKg, kg), "the ore keeps its weight");
                if (!item) yield break;
                yield return new WaitForSeconds(1.6f);
                Check(item.Condition == 1f && item.CanPickUp, "the first fall is free, the ore can be picked up");
                Check(item.Value == OreCatalog.Main.ValueOf(item.OreTypeId, kg), "value " + item.Value + " $");
                item.NetworkObject.Despawn();
                int rest = 0;
                for (; !deposit.Depleted && rest < 300; rest++) Strike(deposit, rest * 2.4f, .25f, true);
                Check(deposit.Depleted, "the whole rock can be dug away, " + rest + " more hits");
                deposit.NetworkObject.Despawn();
                yield return null;
            }
        }

        // Somebody who joins later gets only the seed and the list of bites.
        private static void CheckLateJoin(OreDeposit deposit, int seed, float kg)
        {
            var bites = (NetworkList<Vector4>)typeof(OreDeposit).GetField("bites", Private).GetValue(deposit);
            var mine = (Mesh)typeof(OreDeposit).GetField("mesh", Private).GetValue(deposit);
            var copy = new OreBoulder(seed, OreCatalog.RadiusOf(kg));
            foreach (var bite in bites)
            {
                copy.Bite(bite, bite.w, null);
                if (copy.Left < .05f) copy.Clear();
            }
            var mesh = new Mesh();
            copy.Fill(mesh);
            Check(bites.Count > 0 && mesh.vertexCount > 0 && mesh.vertices.SequenceEqual(mine.vertices)
                && mesh.triangles.SequenceEqual(mine.triangles),
                "late join: same rock from " + bites.Count + " bites, " + mesh.vertexCount + " corners");
            Destroy(mesh);
        }

        // Many ores, sizes and directions at once, one of them on a wall. None may stay stuck in its rock.
        private IEnumerator Rocks()
        {
            var plan = new[]
            {
                ("Coal", 20f), ("Meteorite", 30f), ("Diamond", 1f), ("Ruby", 7f), ("Emerald", 8f), ("Quartz", 14f), ("Gold", 14f),
                ("Topaz", 1.5f), ("Tin", 15f), ("Amethyst", 10f), ("Silver", 2f), ("Garnet", 4f), ("Iron", 25f), ("Opal", 3f), ("Sapphire", 5f),
                // One of every new shape.
                ("Galena", 24f), ("Rutile", 6f), ("Desert Rose", 9f), ("Hematite", 18f), ("Agate", 8f), ("Star Sapphire", 5f)
            };
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var deposits = new OreDeposit[plan.Length];
            var items = new OreItem[plan.Length];
            for (int i = 0; i < plan.Length; i++)
            {
                var place = Place + new Vector3((i % 5 - 2) * 5f, 0, -8f - i / 5 * 5f);
                var turn = Quaternion.Euler(0, i * 53f, 0);
                if (i == plan.Length - 1)
                {
                    place.y = 1.3f;
                    wall.transform.position = place + Vector3.forward * .5f;
                    wall.transform.localScale = new Vector3(3, 4, 1);
                    turn = Quaternion.LookRotation(Vector3.up, Vector3.back);
                }
                deposits[i] = Instantiate(depositPrefab, place, turn);
                deposits[i].ServerSetup(Id(plan[i].Item1), plan[i].Item2, 40 + i * 7);
                deposits[i].NetworkObject.Spawn(true);
            }
            yield return null;
            string counts = "";
            for (int i = 0; i < plan.Length; i++)
            {
                int hits = 0;
                while (!Strike(deposits[i], hits * 2.1f, .1f) && ++hits < 30) { }
                counts += plan[i].Item1 + " " + (hits + 1) + ", ";
                items[i] = FindObjectsByType<OreItem>(FindObjectsSortMode.None).Where(ore => ore.OreTypeId == Id(plan[i].Item1))
                    .OrderBy(ore => Vector3.Distance(ore.transform.position, deposits[i].transform.position)).FirstOrDefault();
                Check(deposits[i].Released && items[i], plan[i].Item1 + " " + plan[i].Item2 + " kg came out");
            }
            Write("     hits: " + counts);
            yield return new WaitForSeconds(3f);
            for (int i = 0; i < plan.Length; i++)
            {
                if (!items[i]) continue;
                var boulder = (OreBoulder)typeof(OreDeposit).GetField("boulder", Private).GetValue(deposits[i]);
                float inside = boulder.At(deposits[i].transform.InverseTransformPoint(items[i].transform.position));
                Check(items[i].CanPickUp && inside <= 0f && items[i].Condition == 1f, plan[i].Item1 + ": free to pick up, " +
                    items[i].transform.position.y.ToString("0.00") + " m high, " +
                    Vector3.Distance(items[i].transform.position, deposits[i].transform.position).ToString("0.0") + " m from the rock");
                items[i].NetworkObject.Despawn();
                deposits[i].NetworkObject.Despawn();
            }
            Destroy(wall);
        }

        // A rock with the ore in the middle of its front, good for pictures.
        internal static int FrontSeed(float kg)
        {
            int seed = 1;
            while (Mathf.Abs(new OreBoulder(seed, OreCatalog.RadiusOf(kg)).GemWay.x) > .12f) seed++;
            return seed;
        }

        // One rock from whole to hollow, always from the same place.
        private IEnumerator Steps()
        {
            var spot = Sun();
            var place = Place + new Vector3(0, 0, 24);
            var deposit = Instantiate(depositPrefab, place, Quaternion.Euler(0, 180, 0));
            deposit.ServerSetup(Id("Ruby"), 7, FrontSeed(7));
            deposit.NetworkObject.Spawn(true);
            yield return null;
            var from = place + new Vector3(.45f, 1.75f, -2.6f);
            var at = place + new Vector3(0, .25f, -.35f);
            Shoot(from, at, "step_1");
            int hits = 0;
            while (deposit.Grip > .62f && hits < 20) Strike(deposit, hits++ * 2.1f, .1f);
            yield return new WaitForSeconds(3f);
            Shoot(from, at, "step_2");
            while (!Strike(deposit, hits * 2.1f, .1f) && ++hits < 40) { }
            yield return new WaitForSeconds(3f);
            Shoot(from, at, "step_3");
            foreach (var ore in FindObjectsByType<OreItem>(FindObjectsSortMode.None))
                if (Vector3.Distance(ore.transform.position, place) < 3f) ore.NetworkObject.Despawn();
            yield return null;
            Shoot(from, at, "step_4");
            deposit.NetworkObject.Despawn();
            Destroy(spot.gameObject);
        }

        // Nothing of the rock may cover the letters, and they must read on white and on black.
        private IEnumerator Holograms()
        {
            var spot = Sun();
            var screen = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(screen.GetComponent<Collider>());
            var paint = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            screen.GetComponent<MeshRenderer>().sharedMaterial = paint;
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.position = Place + new Vector3(0, -.25f, 32);
            ground.transform.localScale = new Vector3(8, .5f, 5);
            ground.GetComponent<MeshRenderer>().sharedMaterial = depositPrefab.GetComponentInChildren<MeshRenderer>(true).sharedMaterial;
            var plan = new[] { ("Amethyst", 7f), ("Diamond", 1f), ("Meteorite", 30f), ("Heart of the Mountain", 20f), ("Gold", 9f), ("Emerald", 3f) };
            for (int i = 0; i < plan.Length; i++)
            {
                var place = Place + new Vector3(0, 0, 32);
                var deposit = Instantiate(depositPrefab, place, Quaternion.Euler(0, 180, 0));
                deposit.ServerSetup(Id(plan[i].Item1), plan[i].Item2, 60 + i * 11);
                deposit.NetworkObject.Spawn(true);
                screen.transform.position = place + new Vector3(0, 1.5f, 2.5f);
                screen.transform.localScale = new Vector3(12, 8, .1f);
                paint.SetColor("_BaseColor", i % 2 == 0 ? new Color(.92f, .92f, .88f) : new Color(.02f, .02f, .025f));
                yield return null;
                var eye = place + new Vector3((i - 2.5f) * .3f, 1.6f, i % 2 == 0 ? -2.1f : -3f);
                Look(eye, deposit.GemPoint);
                yield return new WaitForSeconds(.8f);
                yield return new WaitForEndOfFrame();
                CheckHologram(plan[i].Item1);
                var text = FindFirstObjectByType<OreHologram>().GetComponentInChildren<TMPro.TextMeshPro>();
                var box = text.textBounds;
                int hidden = 0, outside = 0;
                for (int k = 0; k < 15; k++)
                {
                    var point = text.transform.TransformPoint(box.center + Vector3.Scale(box.extents, new Vector3(k % 5 / 2f - 1f, k / 5 - 1f, 0)));
                    if (Physics.Linecast(eye, point)) hidden++;
                    var seen = Camera.main.WorldToViewportPoint(point);
                    if (seen.x < 0 || seen.x > 1 || seen.y < 0 || seen.y > 1) outside++;
                }
                Check(hidden == 0 && outside == 0, "hologram of " + plan[i].Item1 + ": " + hidden + " of 15 points covered, " + outside + " off the screen");
                Check(!text.text.Contains("$") && !text.text.Contains("KG"), "buried " + plan[i].Item1 + " hides weight and value");
                yield return Snap("holo_" + i);
                deposit.NetworkObject.Despawn();
                var ore = Drop(plan[i].Item1, plan[i].Item2, place + Vector3.up * .5f);
                yield return new WaitForSeconds(.7f);
                // A small one rolls on for a moment, and then the camera would look beside it.
                var fallen = ore.GetComponent<Rigidbody>();
                for (float wait = 0f; wait < 4f && fallen.linearVelocity.magnitude + fallen.angularVelocity.magnitude > .02f; wait += Time.deltaTime) yield return null;
                Look(eye, ore.transform.position);
                yield return new WaitForSeconds(.8f);
                yield return new WaitForEndOfFrame();
                CheckHologram(plan[i].Item1);
                Check(text.text.Contains("$" + ore.Value) && text.text.Contains("KG") && text.maxVisibleCharacters >= text.textInfo.characterCount,
                    "freed " + plan[i].Item1 + " shows weight and value");
                yield return Snap("free_" + i);
                ore.NetworkObject.Despawn();
                yield return null;
            }
            Destroy(screen);
            Destroy(ground);
            Destroy(paint);
            Destroy(spot.gameObject);
        }

        private static Light Sun()
        {
            var spot = new GameObject("Ore test light").AddComponent<Light>();
            spot.type = LightType.Directional;
            spot.transform.rotation = Quaternion.Euler(48, -28, 0);
            spot.intensity = .4f;    // the scene has its own sun, more light washes the colours out
            return spot;
        }

        // One blow the way a player does it: a ray from eye height.
        private static bool Strike(OreDeposit deposit, float turn, float spread, bool around = false)
        {
            var middle = around ? deposit.transform.position + Vector3.up * Random.Range(.05f, .6f) : deposit.GemPoint;
            var way = around ? new Vector3(Mathf.Sin(turn), 0, Mathf.Cos(turn))
                : Vector3.ProjectOnPlane(deposit.GemWay, Vector3.up).normalized;
            var eye = deposit.transform.position + way * 2f + Vector3.up * 1.6f;
            var side = Vector3.Cross(Vector3.up, way);
            var aim = middle + (side * Mathf.Cos(turn) + Vector3.up * Mathf.Sin(turn)) * spread;
            Physics.SyncTransforms();
            var ray = (aim - eye).normalized;
            if (!Physics.Raycast(eye, ray, out var hit, 4f) || hit.collider.GetComponentInParent<OreDeposit>() != deposit) return false;
            return deposit.ServerHit(hit.point, ray, deposit.IsCore(hit.collider));
        }

        private IEnumerator Falls()
        {
            // Opal is the most fragile, platinum one of the toughest.
            var low = Drop("Opal", 4, Place + new Vector3(-6, 1.2f, 0));
            var middle = Drop("Opal", 4, Place + new Vector3(-3, 4.2f, 0));
            var high = Drop("Opal", 4, Place + new Vector3(0, 12.2f, 0));
            var metal = Drop("Platinum", 4, Place + new Vector3(3, 12.2f, 0));
            int full = low.Value;
            Look(Place + new Vector3(-1.5f, 1.5f, -3.4f), Place + new Vector3(-1.5f, .5f, 0));
            yield return new WaitForSeconds(1.05f);
            yield return Snap("ores_damage");
            yield return new WaitForSeconds(.6f);
            yield return Snap("ores_shatter");
            yield return new WaitForSeconds(.9f);
            Check(low && low.Condition == 1f, "1 m: no loss");
            Check(middle && middle.Condition < 1f && middle.Value < full, "4 m: " + full + " $ to " + (middle ? middle.Value : 0) + " $");
            Check(!high, "12 m: opal shattered and removed");
            Check(metal && metal.Condition < 1f, "12 m: platinum survives, condition " + (metal ? metal.Condition : 0));
        }

        // Look at Logs/SmokeTest/ores_all.png and ores_mining.png after the test.
        private IEnumerator Pictures()
        {
            var spot = Sun();
            var shown = new System.Collections.Generic.List<NetworkObject>();
            for (int i = 0; i < 25; i++)
            {
                var type = OreCatalog.Main.types[i];
                var place = Place + new Vector3((i % 5 - 2) * .95f, .45f, (2 - i / 5) * .95f + 12f);
                shown.Add(Drop(type.name, Mathf.Lerp(type.minKg, type.maxKg, .45f), place).NetworkObject);
            }
            yield return new WaitForSeconds(1.2f);
            Shoot(Place + new Vector3(0, 4.6f, 7.6f), Place + new Vector3(0, 0, 11.9f), "ores_all");
            foreach (var item in shown) if (item && item.IsSpawned) item.Despawn();

            var deposits = new OreDeposit[3];
            for (int i = 0; i < 3; i++)
            {
                deposits[i] = Instantiate(depositPrefab, Place + new Vector3((i - 1) * 2.1f, 0, 12), Quaternion.Euler(0, 180, 0));
                deposits[i].ServerSetup(Id(i == 0 ? "Gold" : i == 1 ? "Emerald" : "Amethyst"), 7, 20 + i);
                deposits[i].NetworkObject.Spawn(true);
            }
            yield return null;
            for (int i = 1; i < 3; i++)
                for (int hit = 0; hit < i * 2; hit++) Strike(deposits[i], hit * 2.1f, .12f);
            // The ore sticks out from the start, so both show their name.
            for (int i = 0; i < 3; i += 2)
            {
                Look(deposits[i].transform.position + new Vector3(0, 1.15f, -2.2f),
                    deposits[i].GemPoint);
                yield return new WaitForSeconds(.5f);
                CheckHologram(i == 2 ? "Amethyst" : "Gold");
            }
            yield return Snap("ores_hologram");
            CheckTitles();
            Shoot(Place + new Vector3(0, 1.7f, 8.4f), Place + new Vector3(0, .6f, 12), "ores_mining");
            foreach (var deposit in deposits) deposit.NetworkObject.Despawn();
            Destroy(spot.gameObject);
        }

        // The real way to get an ore into the hands: it lies on the floor and the host picks it up.
        private IEnumerator Carry()
        {
            var player = NetworkManager.Singleton.LocalClient.PlayerObject.GetComponent<PlayerCarry>();
            player.GetComponent<PlayerInteractor>().GripLocked = true;   // no mouse button is held in this test
            foreach (var (name, kg) in new[] { ("Meteorite", 30f), ("Diamond", 1f) })
            {
                var item = Drop(name, kg, Place + new Vector3(0, .4f, 0));
                Look(Place + new Vector3(0, 1.6f, -4), Place + new Vector3(0, .6f, 4));
                yield return new WaitForSeconds(.8f);
                item.ServerInteract(NetworkManager.Singleton.LocalClientId);
                Check(player.Held == item, name + " " + kg + " kg can be picked up");
                yield return new WaitForSeconds(.5f);
                yield return Snap("ores_carry_" + kg + "kg");
                item.ServerConsume();
                yield return null;
                Check(!player.Holding, "the hands are free again");
            }
        }

        // The longest names and a damaged ore, on the real panel.
        private IEnumerator Labels()
        {
            foreach (string name in new[] { "Black Diamond", "Heart of the Mountain", "Ruby" })
            {
                var item = Drop(name, 5, Place + new Vector3(0, .4f, 0));
                yield return new WaitForSeconds(.4f);
                if (name == "Ruby") Set(item, "condition", .85f);
                Look(Place + new Vector3(0, 1.3f, -2), item.transform.position);
                yield return new WaitForSeconds(.4f);
                CheckHologram(name);
                yield return Snap("ores_label_" + item.OreTypeId);
                item.ServerConsume();
                yield return null;
            }
        }

        // The injury sheet and the spectator captions, to look at whether the words fit.
        private IEnumerator Screens()
        {
            var health = NetworkManager.Singleton.LocalClient.PlayerObject.GetComponent<PlayerHealth>();
            var examining = typeof(PlayerHealth).GetProperty("Examining", Private);
            Set(health, "wounds", (byte)0b0101010);
            Set(health, "rolls", (byte)2);
            yield return Screen("screen_bandages");
            examining.SetValue(health, true);
            yield return Screen("screen_injuries");
            Set(health, "rolls", (byte)0);
            yield return Screen("screen_injuries_empty");
            examining.SetValue(health, false);
            Set(health, "wounds", (byte)0);

            var show = gameObject.AddComponent<Captions>();
            yield return Screen("screen_spectator");
            Destroy(show);
        }

        private const System.Reflection.BindingFlags Private = System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;

        private static void Set<T>(object target, string field, T value)
        {
            System.Reflection.FieldInfo found = null;
            for (var type = target.GetType(); found == null && type != null; type = type.BaseType) found = type.GetField(field, Private);
            ((NetworkVariable<T>)found.GetValue(target)).Value = value;
        }

        // With the parts drawn by OnGUI, which Snap leaves out.
        private static IEnumerator Screen(string name)
        {
            yield return null;
            yield return new WaitForEndOfFrame();
            var picture = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(Folder, name + ".png"), picture.EncodeToPNG());
            Destroy(picture);
        }

        // All three states of the spectator box, one above another.
        private sealed class Captions : MonoBehaviour
        {
            private readonly SpectatorCamera[] views = new SpectatorCamera[3];

            private void Awake()
            {
                for (int i = 0; i < 3; i++)
                {
                    var eyes = new GameObject("Spectator test").transform;
                    eyes.SetParent(transform);
                    views[i] = new SpectatorCamera(eyes);
                    if (i > 0) views[i].Follow();
                }
                typeof(SpectatorCamera).GetField("survivors", Private).SetValue(views[2], 2);
            }

            private void OnGUI()
            {
                for (int i = 0; i < 3; i++)
                {
                    GUI.matrix = Matrix4x4.Translate(new Vector3(0, -70 * (i + 1), 0));
                    views[i].Draw();
                }
                GUI.matrix = Matrix4x4.identity;
            }
        }

        private static void CheckTitles()
        {
            var title = FindFirstObjectByType<OreHologram>().GetComponentInChildren<TMPro.TextMeshPro>();
            float width = title.rectTransform.rect.width;
            string before = title.text;
            foreach (var type in OreCatalog.Main.types)
            {
                title.text = OreHologram.TitleOf(type);
                title.ForceMeshUpdate(true);
                float needed = title.textBounds.size.x;
                bool letters = title.font.HasCharacters(type.name.ToUpperInvariant() + "0123456789.$% KG", out uint[] missing, true, true);
                if (needed > width + .001f || needed < .3f || !letters)
                    Check(false, "title " + type.name + ": width " + needed + " of " + width + ", letters " + letters);
            }
            title.text = before;
            Check(true, "all 25 titles measured");
        }

        private static void CheckHologram(string name)
        {
            var hologram = FindFirstObjectByType<OreHologram>();
            bool visible = hologram && hologram.transform.localScale.x > .1f;
            if (name == null) Check(!visible, "no hologram");
            else Check(visible && hologram.GetComponentsInChildren<TMPro.TMP_Text>().Any(text => text.text.Contains(">" + name.ToUpperInvariant() + "\n")),
                "hologram shows " + name);
        }

        // PlayerLook puts the camera back in every Update. This runs before all other LateUpdates,
        // so the hologram and the hands follow the borrowed camera.
        [DefaultExecutionOrder(-1000)]
        private sealed class Eye : MonoBehaviour
        {
            public Vector3 from, at;

            private void LateUpdate() => transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
        }

        private static void Look(Vector3 from, Vector3 at)
        {
            var main = Camera.main;
            if (!main.TryGetComponent<Eye>(out var eye)) eye = main.gameObject.AddComponent<Eye>();
            eye.from = from;
            eye.at = at;
        }

        // What the player sees.
        private static IEnumerator Snap(string name)
        {
            yield return new WaitForEndOfFrame();
            Save(Camera.main, name);
        }

        private static void Shoot(Vector3 from, Vector3 at, string name)
        {
            var camera = new GameObject("Ore test camera").AddComponent<Camera>();
            camera.enabled = false;
            camera.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
            camera.fieldOfView = 50;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.10f, .11f, .13f);
            Save(camera, name);
            Destroy(camera.gameObject);
        }

        private static void Save(Camera camera, string name)
        {
            var target = new RenderTexture(1280, 800, 24);
            camera.targetTexture = target;
            camera.Render();
            camera.targetTexture = null;
            RenderTexture.active = target;
            var picture = new Texture2D(1280, 800, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0);
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(Folder, name + ".png"), picture.EncodeToPNG());
            Destroy(picture);
            target.Release();
        }
    }
}
#endif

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
        private OreItem orePrefab;
        private OreDeposit depositPrefab;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Begin()
        {
            string flag = Path.Combine(Folder, "ores.flag");
            if (!File.Exists(flag)) return;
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
            yield return Pictures();
            yield return Mine();
            yield return Labels();
            yield return Screens();
            yield return Carry();
            yield return Falls();
            Write("scenario finished");
        }

        private static int Id(string name) =>
            System.Array.FindIndex(OreCatalog.Main.types, type => type.name == name) + 1;

        private static void CheckCatalog()
        {
            var catalog = OreCatalog.Main;
            Check(Resources.Load<OreCatalog>("OreCatalog"), "catalog asset exists");
            Check(catalog.types.Length == 25, "25 ores, got " + catalog.types.Length);
            var random = new System.Random(7);
            foreach (float multiplier in new[] { 1.5f, 1.8f, 2.2f })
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
                int rocks = deposit.RocksLeft, hits = 0;
                bool released = false;
                while (!released && hits < 40)
                {
                    int left = deposit.RocksLeft;
                    released = deposit.ServerHit(Place + new Vector3(Mathf.Cos(hits), .4f, Mathf.Sin(hits)));
                    hits++;
                    if (deposit.RocksLeft != left - 1) Check(false, "a hit must remove exactly one rock");
                }
                var item = FindObjectsByType<OreItem>(FindObjectsSortMode.None)
                    .FirstOrDefault(ore => Vector3.Distance(ore.transform.position, Place) < 2f);
                Check(released && hits < rocks, "ruby " + kg + " kg: " + hits + " hits, " + rocks + " rocks");
                Check(item && Mathf.Approximately(item.WeightKg, kg), "the ore keeps its weight");
                if (!item) yield break;
                yield return new WaitForSeconds(1.6f);
                Check(item.Condition == 1f && item.CanPickUp, "the first fall is free, the ore can be picked up");
                Check(item.Value == Mathf.RoundToInt(kg * 240 / 5) * 5, "value " + item.Value + " $");
                item.NetworkObject.Despawn();
                deposit.NetworkObject.Despawn();
                yield return null;
            }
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
            var spot = new GameObject("Ore test light").AddComponent<Light>();
            spot.type = LightType.Directional;
            spot.transform.rotation = Quaternion.Euler(48, -28, 0);
            spot.intensity = .4f;    // the scene has its own sun, more light washes the colours out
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
                deposits[i] = Instantiate(depositPrefab, Place + new Vector3((i - 1) * 2.1f, 0, 12), Quaternion.identity);
                deposits[i].ServerSetup(Id(i == 0 ? "Gold" : i == 1 ? "Emerald" : "Amethyst"), 7, 20 + i);
                deposits[i].NetworkObject.Spawn(true);
            }
            yield return null;
            for (int i = 1; i < 3; i++)
                for (int hit = 0; hit < i * 3; hit++) deposits[i].ServerHit(deposits[i].transform.position + new Vector3(0, .5f, -1));
            // First a whole shell, where the ore must stay unknown, then one with a gap.
            for (int i = 0; i < 3; i += 2)
            {
                Look(deposits[i].transform.position + new Vector3(0, 1.15f, -2.2f),
                    ((IOreInfo)deposits[i]).LabelPoint + Vector3.down * .35f);
                yield return new WaitForSeconds(.5f);
                CheckHologram(i == 2 ? "Amethyst" : null);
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
                bool letters = title.font.HasCharacters(type.name, out uint[] missing, true, true);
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
            if (name == null) Check(!visible, "no hologram through a whole shell");
            else Check(visible && hologram.GetComponentsInChildren<TMPro.TMP_Text>().Any(text => text.text.StartsWith(name)),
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

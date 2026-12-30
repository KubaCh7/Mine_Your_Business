#if UNITY_EDITOR
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace MineYourBusiness.Player.Fakes
{
    // Scripted check of the pickaxe swing, started by OreTools.RunSwingTest. It stands in for
    // PlayerMovement and calls Pickaxe.TickOwner like a real click, then films the owner's view.
    // Editor only.
    public sealed class SwingTest : MonoBehaviour
    {
        private static int Width = 1280, Height = 720;
        private static readonly Vector3 Place = new(300, 0, 300);
        private static readonly Vector3 Tip = new(0, .265f, .315f);   // of the pickaxe head, in the tool
        private static string Logs => Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs");
        private static string runName;

        private Pickaxe pickaxe;
        private PlayerLook look;
        private PlayerSettings settings;
        private CharacterController motor;
        private Transform eyes, tool, leftSleeve, rightSleeve;
        private RenderTexture target;
        private Texture2D picture;
        private readonly StringBuilder table = new("case,frame,phase,x,y,z,pitch,yaw,roll,left,right,near,camPitch\n");
        private bool driving, press, down;
        private Vector3 walk;
        private Vector3? aimAt;
        private int hits, blocked;
        private string folder;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Begin()
        {
            string flag = Path.Combine(Logs, "SmokeTest/swing.flag");
            if (!File.Exists(flag)) return;
            runName = File.ReadAllText(flag).Trim();
            File.Delete(flag);
            File.WriteAllText(Path.Combine(Logs, "SmokeTest/swing.txt"), "");
            new GameObject("Swing test").AddComponent<SwingTest>();
        }

        private static void Write(string line) => File.AppendAllText(Path.Combine(Logs, "SmokeTest/swing.txt"), line + "\n");

        private static void Check(bool good, string what)
        {
            Write((good ? "OK   " : "FAIL ") + what);
            if (!good) Debug.LogError("SWING TEST failed: " + what);
        }

        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static object Read(object from, string field) => from.GetType().GetField(field, Any).GetValue(from);
        private float Phase => (float)Read(pickaxe, "phase");

        private void OnEnable() => Pickaxe.SurfaceHit += Count;

        private void OnDisable()
        {
            Pickaxe.SurfaceHit -= Count;
            Time.captureFramerate = 0;
        }

        private void Count(Pickaxe.ContactKind kind, Vector3 point)
        {
            if (kind == Pickaxe.ContactKind.Blocked) blocked++;
            else hits++;
        }

        // Same order as in PlayerMovement: camera first, then the tool.
        private void Update()
        {
            if (!driving) return;
            motor.Move(walk * Time.deltaTime + Vector3.down * .02f);
            if (aimAt.HasValue)
            {
                // Turns the head like a mouse would.
                var way = aimAt.Value - eyes.position;
                float follow = 1f - Mathf.Exp(-7f * Time.deltaTime);
                var body = pickaxe.transform;
                body.Rotate(0, Mathf.DeltaAngle(body.eulerAngles.y, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg) * follow, 0);
                var pitch = typeof(PlayerLook).GetField("pitch", Any);
                float now = (float)pitch.GetValue(look), goal = -Mathf.Atan2(way.y, new Vector2(way.x, way.z).magnitude) * Mathf.Rad2Deg;
                pitch.SetValue(look, Mathf.Lerp(now, goal, follow));
            }
            look.UpdateCamera(settings, walk, true, 0, 0, 0, false, 0);
            pickaxe.TickOwner(true, press, down);
            press = false;
        }

        private IEnumerator Start()
        {
            while (!NetworkManager.Singleton || !NetworkManager.Singleton.IsServer || !NetworkManager.Singleton.LocalClient.PlayerObject)
                yield return null;
            yield return null;
            var player = NetworkManager.Singleton.LocalClient.PlayerObject;
            pickaxe = player.GetComponent<Pickaxe>();
            look = player.GetComponent<PlayerLook>();
            motor = player.GetComponent<CharacterController>();
            var movement = player.GetComponent<PlayerMovement>();
            settings = (PlayerSettings)Read(movement, "settings");
            eyes = (Transform)Read(pickaxe, "eyes");
            var rig = (FirstPersonRig)Read(look, "firstPerson");
            tool = (Transform)Read(rig, "tool");
            leftSleeve = (Transform)Read(Read(rig, "left"), "sleeve");
            rightSleeve = (Transform)Read(Read(rig, "right"), "sleeve");

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = Place + Vector3.down * .5f;
            floor.transform.localScale = new Vector3(60, 1, 60);
            movement.enabled = false;
            motor.enabled = false;
            player.transform.SetPositionAndRotation(Place + Vector3.up * .05f, Quaternion.identity);
            motor.enabled = true;
            typeof(PlayerLook).GetField("pitch", Any).SetValue(look, 22f);
            Physics.SyncTransforms();

            folder = Path.Combine(Logs, "SwingTest/" + runName);
            if (Directory.Exists(folder)) foreach (string old in Directory.GetFiles(folder, "*.jpg")) File.Delete(old);
            Directory.CreateDirectory(folder);
            if (runName == "film") (Width, Height) = (1920, 1080);
            target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            picture = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            Time.captureFramerate = 60;
            driving = true;
            for (int i = 0; i < 30; i++) yield return null;

            var prefab = NetworkManager.Singleton.NetworkConfig.Prefabs.Prefabs
                .Select(entry => entry.Prefab ? entry.Prefab.GetComponent<OreDeposit>() : null).First(found => found);
            if (runName is "film" or "remote")
            {
                yield return runName == "film" ? Movie(prefab, floor) : Remote(prefab);
                driving = false;
                Write("scenario finished");
                UnityEditor.SessionState.SetBool("MineYourBusiness.SmokeTest.done", true);
                yield break;
            }
            var rock = eyes.position + eyes.forward * 1.4f;
            var stand = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var deposit = Instantiate(prefab, rock + Vector3.down * .37f, Quaternion.Euler(0, 180, 0));
            deposit.ServerSetup(18, 7f, 5);
            deposit.NetworkObject.Spawn(true);
            float top = deposit.transform.position.y;
            stand.transform.position = new Vector3(rock.x, top * .5f, rock.z);
            stand.transform.localScale = new Vector3(1.6f, top, 1.5f);
            Physics.SyncTransforms();

            float before = deposit.RockLeft;
            yield return Case("hit", 1);
            Check(hits == 1 && deposit.RockLeft < before, "one swing: host accepted " + hits + ", rock " + before.ToString("0.00") + " to " + deposit.RockLeft.ToString("0.00"));
            hits = 0;
            before = deposit.RockLeft;
            yield return Case("chain", 4);
            Check(hits == 4 && deposit.RockLeft < before, "held for 4 swings: host accepted " + hits + ", rock " + before.ToString("0.00") + " to " + deposit.RockLeft.ToString("0.00"));
            hits = 0;
            deposit.NetworkObject.Despawn();
            Destroy(stand);
            yield return null;
            Check(!Physics.Raycast(eyes.position, eyes.forward, 2.25f), "nothing in reach for the miss");
            yield return Case("miss", 1);
            Check(hits == 0 && blocked == 0, "a miss hits nothing");

            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = new Vector3(rock.x, 1.2f, eyes.position.z + 1.35f);
            wall.transform.localScale = new Vector3(2.4f, 2.4f, .7f);
            Physics.SyncTransforms();
            yield return Case("blocked", 1);
            Check(blocked == 1 && hits == 0, "plain rock: blocked " + blocked);

            driving = false;
            File.WriteAllText(Path.Combine(folder, "motion.csv"), table.ToString());
            Write("scenario finished");
            UnityEditor.SessionState.SetBool("MineYourBusiness.SmokeTest.done", true);
        }

        private IEnumerator Case(string name, int swings)
        {
            yield return new WaitForEndOfFrame();
            var rest = eyes.InverseTransformPoint(tool.TransformPoint(Tip));
            var last = rest;
            float lastPhase = Phase, step = 0, change = 0, stretch = 0, near = 9f, scale = tool.lossyScale.x;
            int hidden = 0, still = 0, pause = 0, started = 0, after = 0, frame = 0;
            bool valid = true;
            float miss = 9f;
            press = down = true;
            while (after < 42 && frame < 600)
            {
                yield return new WaitForEndOfFrame();
                float phase = Phase;
                if (phase < lastPhase) started++;
                lastPhase = phase;
                if (started >= swings && phase > .1f) down = false;
                if (started >= swings && phase >= 1f) after++;

                var tip = eyes.InverseTransformPoint(tool.TransformPoint(Tip));
                // The head has to stop where the crosshair points.
                if (phase >= .385f && phase < .60f)
                {
                    var seen = eyes.GetComponent<Camera>().WorldToViewportPoint(tool.TransformPoint(Tip)) - new Vector3(.5f, .5f, 0);
                    miss = Mathf.Min(miss, new Vector2(seen.x * Width / Height, seen.y).magnitude);
                }
                var turn = (Quaternion.Inverse(eyes.rotation) * tool.rotation).eulerAngles;
                float distance = Vector3.Distance(tip, last);
                if (!Shows(Vector3.up * .27f) && !Shows(Tip)) hidden++;
                // Standing still between two swings of a chain.
                still = started > 0 && phase < 1f && distance < .002f * scale ? still + 1 : 0;
                if (phase < .1f || phase > .7f) pause = Mathf.Max(pause, still);
                valid &= !float.IsNaN(tip.sqrMagnitude) && !float.IsInfinity(tip.sqrMagnitude);
                float close = Nearest();
                near = Mathf.Min(near, close);
                stretch = Mathf.Max(stretch, Mathf.Max(leftSleeve.localScale.z, rightSleeve.localScale.z));
                // The stab and the jerk that tears the stone out are meant to be abrupt.
                if (phase < .27f || phase > .84f)
                {
                    change = Mathf.Max(change, Mathf.Abs(distance - step));
                }
                step = distance;
                last = tip;
                table.AppendLine(string.Join(",", new[] { phase, tip.x, tip.y, tip.z, Signed(turn.x), Signed(turn.y), Signed(turn.z),
                    leftSleeve.localScale.z, rightSleeve.localScale.z, close, Signed(eyes.localEulerAngles.x) }
                    .Select(value => value.ToString("0.0000", CultureInfo.InvariantCulture)).Prepend(frame.ToString()).Prepend(name)));
                Film(name, frame++);
            }
            Check(started == swings, name + ": " + started + " swings, " + frame + " frames");
            Check(valid, name + ": no NaN");
            // The hands are a small model close to the camera, so measure in its own scale.
            change /= scale;
            Check(Vector3.Distance(last, rest) / scale < .015f, name + ": back at rest, " + (Vector3.Distance(last, rest) / scale * 100).ToString("0.0") + " cm away");
            // 3 cm was the limit of a swing of 1.04 s. This one is faster and may change its speed quicker.
            Check(change < .06f, name + ": largest change of speed outside the blow " + (change * 100).ToString("0.0") + " cm per frame");
            float clip = eyes.GetComponent<Camera>().nearClipPlane;
            Check(near > clip, name + ": closest part of the tool " + near.ToString("0.000") + " m, near plane " + clip.ToString("0.000") + " m");
            Check(name == "miss" || miss < (name == "blocked" ? .09f : .03f), name + ": head stops " + (miss * 100).ToString("0.0") + "% of the screen height from the crosshair");
            Check(hidden <= 6, name + ": head out of view for " + hidden + " frames");
            Write("     " + name + ": longest sleeve x" + stretch.ToString("0.00") + ", longest pause " + pause + " frames");
        }

        // Walk up, mine the ore out, dig on, then one blow in slow motion.
        private IEnumerator Movie(OreDeposit prefab, GameObject floor)
        {
            var slate = prefab.GetComponentInChildren<MeshRenderer>(true).sharedMaterial;
            var dark = new Material(slate);
            dark.SetColor("_BaseColor", new Color(.24f, .22f, .22f));
            floor.GetComponent<MeshRenderer>().sharedMaterial = dark;
            var random = new System.Random(3);
            for (int i = 0; i < 46; i++)
            {
                float turn = i * 2.39996f;
                var piece = new GameObject("Cave").AddComponent<MeshFilter>();
                piece.sharedMesh = OreShapes.Rock(300 + i, 1f);
                piece.gameObject.AddComponent<MeshRenderer>().sharedMaterial = dark;
                piece.transform.position = Place + new Vector3(Mathf.Sin(turn) * 5.6f, i % 4 * 1.15f, 3f + Mathf.Cos(turn) * 7.6f);
                piece.transform.rotation = Random.rotation;
                piece.transform.localScale = Vector3.one * Mathf.Lerp(1.3f, 1.9f, (float)random.NextDouble());
            }
            var roof = GameObject.CreatePrimitive(PrimitiveType.Cube);
            roof.transform.position = Place + new Vector3(0, 5.4f, 3);
            roof.transform.localScale = new Vector3(24, 1, 28);
            roof.GetComponent<MeshRenderer>().sharedMaterial = dark;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.44f, .45f, .50f);
            Lamp(new Vector3(-2.2f, 3f, 3.2f), new Color(1f, .82f, .6f), 34f);
            Lamp(new Vector3(2.6f, 2.8f, 6.8f), new Color(.6f, .75f, 1f), 18f);
            Lamp(new Vector3(.6f, 3f, .2f), new Color(1f, .9f, .78f), 20f);

            var deposit = Instantiate(prefab, Place + new Vector3(0, 0, 5f), Quaternion.Euler(0, 180, 0));
            deposit.ServerSetup(18, 6f, OreTest.FrontSeed(6f));
            deposit.NetworkObject.Spawn(true);
            Physics.SyncTransforms();
            yield return null;
            int frame = 0;
            aimAt = deposit.GemPoint + Vector3.up * .7f;
            for (int i = 0; i < 30; i++) yield return null;

            while (deposit.transform.position.z - pickaxe.transform.position.z > 1.32f && frame < 300)
            {
                float left = deposit.transform.position.z - 1.32f - pickaxe.transform.position.z;
                walk = Vector3.forward * Mathf.Min(2.6f, .35f + left * 3f);
                if (left < 2f) aimAt = deposit.GemPoint;
                yield return Shot(frame++);
            }
            walk = Vector3.zero;
            for (int i = 0; i < 40; i++) yield return Shot(frame++);

            press = down = true;
            for (int i = 0; i < 400 && !deposit.Released; i++)
            {
                aimAt = deposit.GemPoint + new Vector3(Mathf.Sin(i * .045f) * .07f, Mathf.Cos(i * .06f) * .05f, 0);
                yield return Shot(frame++);
            }
            down = false;
            Check(deposit.Released, "film: the ore came out");
            Write("     film: forward " + (eyes.forward.sqrMagnitude - 1f).ToString("0.0000000") + ", pitch " + Signed(eyes.eulerAngles.x) + ", ray " +
                (Physics.Raycast(eyes.position, eyes.forward, out var seen, 2.25f) ? seen.collider.name + " " + seen.distance : "nothing") + ", blocked " + blocked);
            Write("     film: ore out after " + hits + " hits, frame " + frame);
            var ore = FindObjectsByType<OreItem>(FindObjectsSortMode.None)
                .OrderBy(item => Vector3.Distance(item.transform.position, deposit.transform.position)).First();
            for (int i = 0; i < 135; i++)
            {
                // A step back for a look at the ore, then up to the rock again.
                walk = i < 32 ? Vector3.back * 2.2f : i > 104 && deposit.transform.position.z - pickaxe.transform.position.z > 1.32f ? Vector3.forward * 2.4f : Vector3.zero;
                aimAt = i > 104 ? deposit.transform.position + Vector3.up * .45f : ore.transform.position;
                yield return Shot(frame++);
            }
            walk = Vector3.zero;
            var middle = deposit.transform.position + new Vector3(.05f, .45f, -.2f);
            aimAt = middle;
            for (int i = 0; i < 25; i++) yield return Shot(frame++);
            press = down = true;
            for (int i = 0; i < 145; i++)
            {
                aimAt = middle + new Vector3(Mathf.Sin(i * .04f) * .2f, Mathf.Cos(i * .05f) * .08f, 0);
                yield return Shot(frame++);
            }
            down = false;
            aimAt = middle + new Vector3(.16f, .08f, 0);
            for (int i = 0; i < 50; i++) yield return Shot(frame++);
            Write("     film: slow motion from frame " + frame);
            Time.captureFramerate = 240;
            press = true;
            for (int i = 0; i < 190; i++) yield return Shot(frame++);
            Write("     film: " + frame + " frames");
        }

        private static void Lamp(Vector3 place, Color color, float power)
        {
            var lamp = new GameObject("Lamp").AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.transform.position = Place + place;
            lamp.color = color;
            lamp.intensity = power;
            lamp.range = 14f;
            lamp.shadows = LightShadows.Soft;
        }

        private IEnumerator Shot(int frame)
        {
            yield return new WaitForEndOfFrame();
            Film("film", frame);
        }

        // Another player's miner, seen from the side. Owned by a client id that does not exist here.
        private IEnumerator Remote(OreDeposit prefab)
        {
            var miner = Instantiate(NetworkManager.Singleton.NetworkConfig.PlayerPrefab, Place + new Vector3(0, .05f, 6), Quaternion.Euler(0, 90, 0));
            miner.GetComponent<NetworkObject>().SpawnWithOwnership(77);
            var deposit = Instantiate(prefab, miner.transform.position + new Vector3(1.25f, -.05f, 0), Quaternion.Euler(0, -90, 0));
            deposit.ServerSetup(18, 6f, OreTest.FrontSeed(6f));
            deposit.NetworkObject.Spawn(true);
            for (int i = 0; i < 20; i++) yield return null;
            var other = miner.GetComponent<Pickaxe>();
            Check(!other.IsOwner, "the second miner is a remote player");
            var view = new GameObject("Side view").AddComponent<Camera>();
            view.enabled = false;
            view.fieldOfView = 42;
            view.transform.position = miner.transform.position + new Vector3(1.1f, 1.7f, -3.4f);
            view.transform.LookAt(miner.transform.position + new Vector3(.35f, .95f, 0));
            typeof(Pickaxe).GetField("swingDuration", Any).SetValue(other, .66f);
            // The others see the old swing. It starts later, so its blow falls on the moment the stone gives way.
            typeof(Pickaxe).GetField("figureStart", Any).SetValue(other, Time.time + .66f * .20f);
            float asked = Time.time, limit = asked + 2f;
            while (((float)Read(other, "phase") >= 1f || (float)Read(other, "phase") < .40f) && Time.time < limit) yield return null;
            Check(Mathf.Abs(Time.time - asked - .66f * .60f) < .04f, "remote: the blow of the figure falls " +
                (Time.time - asked).ToString("0.000") + " s after the click, the stone gives way after 0.396 s");
            for (int i = 0; i < 40; i++) yield return null;
            for (int swing = 0, frame = 0; swing < 2; swing++)
            {
                typeof(Pickaxe).GetField("phase", Any).SetValue(other, 0f);
                for (int i = 0; i < 40; i++)
                {
                    yield return new WaitForEndOfFrame();
                    Film("remote", frame++, view);
                }
            }
        }

        private static float Signed(float angle) => Mathf.DeltaAngle(0, angle);

        private bool Shows(Vector3 part)
        {
            var point = eyes.GetComponent<Camera>().WorldToViewportPoint(tool.TransformPoint(part));
            return point.z > 0 && point.x is > 0 and < 1 && point.y is > 0 and < 1;
        }

        // Distance in front of the camera of the closest part of the tool that is inside the view.
        private float Nearest()
        {
            float near = 9f;
            var camera = eyes.GetComponent<Camera>();
            foreach (var part in tool.GetComponentsInChildren<MeshFilter>())
            {
                if (!part.sharedMesh) continue;
                var toEyes = eyes.worldToLocalMatrix * part.transform.localToWorldMatrix;
                foreach (var corner in Corners(part.sharedMesh))
                {
                    var point = toEyes.MultiplyPoint3x4(corner);
                    float high = Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad) * Mathf.Max(point.z, camera.nearClipPlane);
                    if (Mathf.Abs(point.y) < high && Mathf.Abs(point.x) < high * Width / Height) near = Mathf.Min(near, point.z);
                }
            }
            return near;
        }

        // A model imported without Read/Write hides its vertices. Its box, sampled, is a little bigger than the model.
        private static Vector3[] Corners(Mesh mesh)
        {
            if (mesh.isReadable) return mesh.vertices;
            var box = mesh.bounds;
            return Enumerable.Range(0, 125).Select(i => box.center + Vector3.Scale(box.extents,
                new Vector3(i % 5, i / 5 % 5, i / 25) * .5f - Vector3.one)).ToArray();
        }

        private void Film(string name, int frame, Camera from = null)
        {
            var camera = from ? from : eyes.GetComponent<Camera>();
            camera.targetTexture = target;
            camera.Render();
            camera.targetTexture = null;
            RenderTexture.active = target;
            picture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
            RenderTexture.active = null;
            byte[] raw = picture.GetRawTextureData();
            string path = Path.Combine(folder, name + "_" + frame.ToString("0000") + ".jpg");
            // Encoding on a worker thread keeps the test inside the time of the smoke test.
            Task.Run(() => File.WriteAllBytes(path,
                ImageConversion.EncodeArrayToJPG(raw, GraphicsFormat.R8G8B8_SRGB, (uint)Width, (uint)Height, 0, 92)));
        }
    }
}
#endif

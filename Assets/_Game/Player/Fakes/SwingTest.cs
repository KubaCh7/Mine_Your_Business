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
        private const int Width = 1280, Height = 720;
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
            motor.Move(Vector3.down * .02f);
            look.UpdateCamera(settings, Vector3.zero, true, 0, 0, 0, false, 0);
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
            target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            picture = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            Time.captureFramerate = 60;
            driving = true;
            for (int i = 0; i < 30; i++) yield return null;

            var prefab = NetworkManager.Singleton.NetworkConfig.Prefabs.Prefabs
                .Select(entry => entry.Prefab ? entry.Prefab.GetComponent<OreDeposit>() : null).First(found => found);
            var rock = eyes.position + eyes.forward * 1.4f;
            var stand = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var deposit = Instantiate(prefab, rock + Vector3.down * .37f, Quaternion.identity);
            deposit.ServerSetup(18, 7f, 5);
            deposit.NetworkObject.Spawn(true);
            float top = deposit.transform.position.y;
            stand.transform.position = new Vector3(rock.x, top * .5f, rock.z);
            stand.transform.localScale = new Vector3(1.1f, top, .9f);
            Physics.SyncTransforms();

            int before = deposit.RocksLeft;
            yield return Case("hit", 1);
            Check(hits == 1 && deposit.RocksLeft == before - 1, "one swing: host accepted " + hits + ", rocks " + before + " to " + deposit.RocksLeft);
            hits = 0;
            before = deposit.RocksLeft;
            yield return Case("chain", 4);
            Check(hits == 4 && deposit.RocksLeft == before - 4, "held for 4 swings: host accepted " + hits + ", rocks " + before + " to " + deposit.RocksLeft);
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
        }

        private IEnumerator Case(string name, int swings)
        {
            yield return new WaitForEndOfFrame();
            var rest = eyes.InverseTransformPoint(tool.TransformPoint(Tip));
            var last = rest;
            float lastPhase = Phase, step = 0, change = 0, stretch = 0, near = 9f, scale = tool.lossyScale.x;
            int hidden = 0, still = 0, pause = 0, started = 0, after = 0, frame = 0;
            bool valid = true;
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
                // The blow and the stop in the rock are meant to be abrupt.
                if (phase < .40f || phase > .64f)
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
            Check(change < .03f, name + ": largest change of speed outside the blow " + (change * 100).ToString("0.0") + " cm per frame");
            float clip = eyes.GetComponent<Camera>().nearClipPlane;
            Check(near > clip, name + ": closest part of the tool " + near.ToString("0.000") + " m, near plane " + clip.ToString("0.000") + " m");
            Check(hidden <= 6, name + ": head out of view for " + hidden + " frames");
            Write("     " + name + ": longest sleeve x" + stretch.ToString("0.00") + ", longest pause " + pause + " frames");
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
                if (!part.sharedMesh || !part.sharedMesh.isReadable) continue;
                var toEyes = eyes.worldToLocalMatrix * part.transform.localToWorldMatrix;
                foreach (var corner in part.sharedMesh.vertices)
                {
                    var point = toEyes.MultiplyPoint3x4(corner);
                    float high = Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad) * Mathf.Max(point.z, camera.nearClipPlane);
                    if (Mathf.Abs(point.y) < high && Mathf.Abs(point.x) < high * Width / Height) near = Mathf.Min(near, point.z);
                }
            }
            return near;
        }

        private void Film(string name, int frame)
        {
            var camera = eyes.GetComponent<Camera>();
            camera.targetTexture = target;
            camera.Render();
            camera.targetTexture = null;
            RenderTexture.active = target;
            picture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
            RenderTexture.active = null;
            byte[] raw = picture.GetRawTextureData();
            string path = Path.Combine(folder, name + "_" + frame.ToString("000") + ".jpg");
            // Encoding on a worker thread keeps the test inside the time of the smoke test.
            Task.Run(() => File.WriteAllBytes(path,
                ImageConversion.EncodeArrayToJPG(raw, GraphicsFormat.R8G8B8_SRGB, Width, Height, 0, 92)));
        }
    }
}
#endif

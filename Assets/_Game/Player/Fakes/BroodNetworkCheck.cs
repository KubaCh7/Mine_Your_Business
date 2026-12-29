#if MYB_BROOD_TEST
using System.Collections;
using MineYourBusiness.Core;
using MineYourBusiness.Monsters;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace MineYourBusiness.Player.Fakes
{
    // Included only in the two-process localhost test build.
    [DefaultExecutionOrder(350)]
    internal sealed class BroodPreview : MonoBehaviour
    {
        internal BroodNetworkCheck check;
        private void LateUpdate() => check.Inspect();
    }

    [DefaultExecutionOrder(100)]
    public sealed class BroodNetworkCheck : MonoBehaviour
    {
        private bool host;
        private SpiderColony colony;
        private float deadline;
        private Keyboard keyboard;
        private int initial;
        private bool aiming;
        private int slot;
        private bool preview, sawFall, sawDrag;
        private int frame;
        private float before;
        private RenderTexture target;
        private Texture2D pixels;
        private string folder;

        [RuntimeInitializeOnLoadMethod]
        private static void Attach()
        {
            var fake = FindAnyObjectByType<FakeNetworkManager>();
            if (fake) fake.gameObject.AddComponent<BroodNetworkCheck>();
            else { Debug.LogError("BROOD arena missing"); Application.Quit(1); }
        }

        private IEnumerator Start()
        {
            gameObject.AddComponent<BroodPreview>().check = this;
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            Application.targetFrameRate = 50;
            deadline = Time.realtimeSinceStartup + 75;
            host = System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-broodHost");
            preview = System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-broodPreview");
            Debug.Log($"BROOD start host={host}");
            yield return null;
            var fake = GetComponent<FakeNetworkManager>();
            if (host) fake.BeginSpiders();
            else fake.Begin(false);
            while (PlayerRegistry.All.Count < 2) yield return null;
            colony = FindAnyObjectByType<SpiderColony>();
            while (!colony || colony.Count < 3) { yield return null; colony = FindAnyObjectByType<SpiderColony>(); }
            var p = colony.At(0).Point;
            Debug.Log($"BROOD sites={colony.Count} first={p} deposits={FindObjectsByType<OreDeposit>(FindObjectsSortMode.None).Length}");
            if (host)
            {
                yield return new WaitForSeconds(.8f);
                if (!PlacePair(p))
                {
                    Debug.LogError("BROOD no clear run and observation point");
                    Application.Quit(1);
                    yield break;
                }
            }
            while (colony.Wounds(0).Count == 0) yield return null;
            if (!sawFall || !sawDrag)
            {
                Debug.LogError($"BROOD missing fall={sawFall} drag={sawDrag}");
                Application.Quit(1);
                yield break;
            }
            initial = colony.Wounds(0).Count;
            Debug.Log($"BROOD initial={initial}");
            if (host)
            {
                yield return new WaitForSeconds(3);
                foreach (var miner in PlayerRegistry.All)
                    miner.ServerTeleport(new Vector3(-6,.04f,miner.ClientId == 0 ? -10.5f : -9),
                        Quaternion.Euler(0,miner.ClientId == 0 ? 0 : 180,0));
            }
            else
            {
                keyboard = InputSystem.AddDevice<Keyboard>();
                InputSystem.EnableDevice(keyboard);
                while (Vector3.Distance(NetworkManager.Singleton.LocalClient.PlayerObject.transform.position,new Vector3(-6,0,-9)) > .3f) yield return null;
                yield return new WaitForSeconds(.45f);
                for (slot = 0; slot < 5; slot++)
                {
                    if (colony.Wounds(0).At(slot) == 0) continue;
                    aiming = true;
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.T));
                    float started = Time.time;
                    while (colony.Wounds(0).At(slot) != 0 && Time.time-started < 2) yield return null;
                    Debug.Log($"BROOD helper slot={slot} seconds={Time.time-started:F2} remaining={colony.Wounds(0).Count}");
                    aiming = false;
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                    yield return new WaitForSeconds(.18f);
                }
            }
            while (colony.Wounds(0).Count > 0) yield return null;
            Debug.Log("BROOD COOP PASS");
            yield return new WaitForSeconds(host ? 2 : .5f);
            Application.Quit(0);
        }

        // A random deposit can sit between the two cameras or block the run.
        private bool PlacePair(Vector3 pit)
        {
            bool Open(Vector3 pos)
            {
                if (Physics.CheckCapsule(pos+Vector3.up*.39f,pos+Vector3.up*1.52f,.34f) ||
                    !Physics.Raycast(pos+Vector3.up*.22f,Vector3.down,.38f)) return false;
                for (int j = 1; j < colony.Count; j++)
                    if (Vector3.Distance(colony.At(j).Point,pos) < 3.1f) return false;
                return true;
            }

            for (int i = 0; i < 32; i++)
            {
                var turn = Quaternion.Euler(0,(i/2)*22.5f,0);
                var outwards = turn * Vector3.back;
                var start = pit + outwards*2.56f;
                var watcher = pit + turn * new Vector3(i%2==0 ? 3.7f : -3.7f,0,-1.45f);
                var eye = watcher + Vector3.up*1.6f;
                if (!Open(start) || !Open(watcher) ||
                    Physics.CheckCapsule(pit+Vector3.up*.38f,pit+outwards*3.5f+Vector3.up*.38f,.31f) ||
                    Physics.Linecast(eye,pit+Vector3.up*.28f) ||
                    Physics.Linecast(eye,start+Vector3.up*.32f) ||
                    Physics.Linecast(eye,pit+outwards*1.4f+Vector3.up*.3f)) continue;
                foreach (var miner in PlayerRegistry.All)
                {
                    if (miner.ClientId == 0) miner.ServerTeleport(start+Vector3.up*.08f,turn);
                    else miner.ServerTeleport(watcher+Vector3.up*.08f, Quaternion.LookRotation(pit+outwards*1.5f-watcher));
                }
                return true;
            }
            return false;
        }

        internal void Inspect()
        {
            if (!colony || !colony.IsSpawned || colony.Count == 0 || !colony.At(0).Active || colony.At(0).Done) return;
            foreach (var player in PlayerRegistry.All)
            {
                if (player.ClientId != 0 || player is not PlayerHealth hp || !hp.Grabbed) continue;
                var motion = hp.SwarmMotion;
                var pit = colony.At(0);
                var camera = Camera.main;
                var body = player.Body.Find("Miner");
                if (!host) camera.transform.LookAt(Vector3.Lerp(pit.Point,pit.From,.56f)+Vector3.up*.19f);
                if (motion.Beat < .2f) before = Vector3.Distance(pit.Point,player.Body.position);
                if (motion.Beat > .43f && motion.Beat < .57f)
                {
                    bool tipped = host ? camera.transform.position.y < pit.Point.y+.83f :
                        body.gameObject.activeInHierarchy && Mathf.Abs(body.up.y)<.22f &&
                        Vector3.Distance(body.position,motion.At(0,0,0)) < .1f;
                    sawFall |= tipped;
                }
                if (motion.Beat > .66f && motion.Beat < .78f)
                    sawDrag |= before > 2 && Vector3.Distance(pit.Point,host ? player.Body.position : body.position) < 1;
                if (preview && motion.Beat < .93f && hp.GripAge*30 >= frame)
                {
                    frame = Mathf.FloorToInt(hp.GripAge*30);
                    Capture(camera,frame++);
                }
            }
        }

        private void Capture(Camera camera, int number)
        {
            if (!target)
            {
                target = new RenderTexture(960,600,24);
                pixels = new Texture2D(960,600,TextureFormat.RGB24,false);
            }
            var old = RenderTexture.active;
            var prior = camera.targetTexture;
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0,0,960,600),0,0);
            camera.targetTexture = prior;
            RenderTexture.active = old;
            string name = host ? "victim" : "witness";
            if (folder == null)
            {
                folder = "Logs/Swarm-" + System.DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + name;
                System.IO.Directory.CreateDirectory(folder);
            }
            System.IO.File.WriteAllBytes($"{folder}/rush-{name}-{number:D3}.jpg",pixels.EncodeToJPG(94));
        }

        private void OnDestroy()
        {
            if (target) Destroy(target);
            if (pixels) Destroy(pixels);
        }

        private void LateUpdate()
        {
            if (deadline > 0 && Time.realtimeSinceStartup > deadline)
            {
                Debug.LogError("BROOD COOP timed out");
                Application.Quit(1);
            }
            if (!aiming) return;
            foreach (var miner in PlayerRegistry.All)
                if (miner.ClientId == 0)
                    Camera.main.transform.LookAt(miner.Body.TransformPoint(slot % 2 == 0 ? -.14f : .14f,
                        (.36f + slot * .205f) * 1.04f, .17f));
        }
    }
}
#endif

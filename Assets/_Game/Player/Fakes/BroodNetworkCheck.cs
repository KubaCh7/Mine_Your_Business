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
    public sealed class BroodNetworkCheck : MonoBehaviour
    {
        private bool host;
        private SpiderColony colony;
        private float deadline;
        private Keyboard keyboard;
        private int initial;
        private bool aiming;
        private int slot;

        [RuntimeInitializeOnLoadMethod]
        private static void Attach()
        {
            var fake = FindAnyObjectByType<FakeNetworkManager>();
            if (fake) fake.gameObject.AddComponent<BroodNetworkCheck>();
            else { Debug.LogError("BROOD arena missing"); Application.Quit(1); }
        }

        private IEnumerator Start()
        {
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            Application.targetFrameRate = 50;
            deadline = Time.realtimeSinceStartup + 75;
            host = System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-broodHost");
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
                foreach (var miner in PlayerRegistry.All)
                    if (miner.ClientId == 0) miner.ServerTeleport(p + Vector3.up*.08f + Vector3.back*.72f,Quaternion.identity);
            }
            while (colony.Wounds(0).Count == 0) yield return null;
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

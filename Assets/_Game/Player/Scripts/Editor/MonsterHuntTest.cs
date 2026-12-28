using System.Collections;
using MineYourBusiness.Core;
using MineYourBusiness.Monsters;
using Unity.Netcode;
using Unity.Netcode.Transports.SinglePlayer;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MineYourBusiness.Player.EditorTools
{
    // Batch-only, disposable arena. The prefab, server, hearing, physics and animation are real.
    [InitializeOnLoad]
    public static class MonsterHuntTest
    {
        const string Key = "MYB.MonsterHuntTest";
        static double deadline;
        static int errors;
        static GameObject prefab, minerPrefab;
        static MonsterAI monster;
        static MonsterSettings settings;

        sealed class Target : IPlayer
        {
            public ulong ClientId => 1;
            public Transform Body { get; } = new GameObject("Test miner").transform;
            public bool IsAlive => true;
            public int hits;
            public void ServerTakeDamage(int amount, DeathCause cause) => hits++;
            public void ServerKill(DeathCause cause) => hits++;
            public void ServerTeleport(Vector3 p, Quaternion q) => Body.SetPositionAndRotation(p, q);
            public void ServerRevive(Vector3 p) => Body.position = p;
        }

        static MonsterHuntTest()
        {
            if (!SessionState.GetBool(Key, false)) return;
            SessionState.EraseBool(Key);
            deadline = EditorApplication.timeSinceStartup + 100;
            EditorApplication.update += Tick;
            Application.logMessageReceived += Count;
        }

        public static void Run()
        {
            if (!Application.isBatchMode) throw new System.InvalidOperationException("Batch mode only.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }

        static void Count(string message, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) errors++;
        }

        static void Tick()
        {
            if (EditorApplication.timeSinceStartup > deadline) { EditorApplication.Exit(2); return; }
            if (!EditorApplication.isPlaying || prefab) return;
            minerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Player/Prefabs/Player.prefab");
            prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Monsters/Prefabs/Monster.prefab");
            var session = new GameObject("Test host");
            session.SetActive(false);
            var host = session.AddComponent<NetworkManager>();
            host.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = session.AddComponent<SinglePlayerTransport>(),
                EnableSceneManagement = false
            };
            session.SetActive(true);
            host.AddNetworkPrefab(prefab);
            host.AddNetworkPrefab(minerPrefab);
            if (!host.StartHost()) { EditorApplication.Exit(3); return; }
            host.StartCoroutine(Check());
        }

        static void Expect(bool ok, string detail)
        {
            if (ok) Debug.Log("HUNT PASS " + detail);
            else Debug.LogError("HUNT FAIL " + detail);
        }

        static void Spawn()
        {
            if (monster) monster.GetComponent<NetworkObject>().Despawn();
            Random.InitState(147);
            monster = Object.Instantiate(prefab, Vector3.up * .46f, Quaternion.identity).GetComponent<MonsterAI>();
            var serialized = new SerializedObject(monster);
            serialized.FindProperty("settings").objectReferenceValue = settings;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            monster.GetComponent<NetworkObject>().Spawn();
        }

        static void Step(float x, float z, float radius = 12, ulong source = 1) =>
            GameEvents.RaiseNoiseMade(new NoiseInfo { Kind = NoiseKind.Footstep,
                Position = new Vector3(x, .15f, z), Radius = radius, SourceClientId = source });

        static float ContactDistance(Transform claw, Vector3 contact)
        {
            // In the articulated rig the pivot is the wrist. Measure the animated
            // hand surface; the original claw rig has its pivot at the tip.
            if (!claw.TryGetComponent<SkinnedMeshRenderer>(out var skin))
                return Vector3.Distance(claw.position, contact);
            var mesh = new Mesh();
            skin.BakeMesh(mesh);
            float best = float.PositiveInfinity;
            foreach (var vertex in mesh.vertices)
                best = Mathf.Min(best, (claw.TransformPoint(vertex) - contact).sqrMagnitude);
            Object.Destroy(mesh);
            return Mathf.Sqrt(best);
        }

        static IEnumerator CheckVault(PlayerHealth miner)
        {
            var cfg = settings.jump;
            cfg.vaultChance = 1;
            var camera = miner.GetComponentInChildren<Camera>().transform;
            var start = Vector3.forward * 4;
            int full = miner.Health;
            foreach (string scenario in new[] { "hit", "dodge", "push wall", "blocked landing", "low roof" })
            {
                Spawn();
                miner.ServerRevive(start);
                BoxCollider block = null;
                if (scenario == "push wall" || scenario == "blocked landing" || scenario == "low roof")
                {
                    block = new GameObject(scenario).AddComponent<BoxCollider>();
                    block.size = new Vector3(3, 1, .4f);
                    block.transform.position = scenario == "push wall" ? new Vector3(0, .5f, 5.2f) :
                        scenario == "low roof" ? new Vector3(0, 2.7f, 3.4f) : new Vector3(0, .5f, 6.75f);
                }
                Physics.SyncTransforms();
                Step(0, 4);
                float end = Time.time + 1.15f;
                while (Time.time < end && monster.State != MonsterAI.Activity.VaultWindup &&
                    monster.State != MonsterAI.Activity.Vault) yield return null;
                bool jumped = monster.State == MonsterAI.Activity.VaultWindup || monster.State == MonsterAI.Activity.Vault;
                if (scenario == "blocked landing" || scenario == "low roof")
                    Expect(!jumped, $"vault cancelled by {scenario}");
                else
                {
                    Expect(jumped && miner.Health == full, $"vault starts without damage ({scenario})");
                    if (scenario == "dodge") miner.ServerTeleport(start + Vector3.right * 2, Quaternion.identity);
                    float peak = 0, landingZ = 0;
                    bool midairHit = false;
                    end = Time.time + cfg.vaultWindup + cfg.vaultFlight + cfg.vaultRecoil + .06f;
                    while (Time.time < end)
                    {
                        if (monster.State == MonsterAI.Activity.Vault && miner.Health < full) midairHit = true;
                        if (monster.State == MonsterAI.Activity.Land) landingZ = monster.transform.position.z;
                        peak = Mathf.Max(peak, camera.forward.y);
                        yield return null;
                    }
                    var delta = miner.transform.position - start;
                    Expect(landingZ > start.z + cfg.vaultPush, $"vault lands beyond target z={landingZ:F2}");
                    if (scenario == "dodge")
                        Expect(miner.Health == full && Mathf.Abs(delta.z) < .05f && peak < .02f, "vault miss has no impulse");
                    else
                    {
                        Expect(midairHit && miner.Health == full - settings.strikeDamage, $"vault hits once hp={miner.Health}");
                        Expect(Mathf.Abs(delta.x) < .05f && (scenario == "hit" ?
                            Mathf.Abs(delta.z - cfg.vaultPush) < .08f : delta.z > .1f && delta.z < 1f),
                            $"vault push {scenario} {delta}");
                        Expect(peak > .06f && Mathf.Abs(camera.forward.y) < .02f,
                            $"vault camera rises and settles peak={peak:F3} final={camera.forward.y:F3}");
                    }
                }
                if (block) Object.Destroy(block.gameObject);
                miner.ServerRevive(Vector3.forward * 10);
                yield return null;
            }
        }

        static IEnumerator Check()
        {
            Application.targetFrameRate = 60;
            settings = Object.Instantiate(AssetDatabase.LoadAssetAtPath<MonsterSettings>(
                "Assets/_Game/Monsters/Data/MonsterSettings.asset"));
            settings.bearingError = 0;
            settings.jump.vaultChance = 0; // Isolate the ordinary chase and melee cases.
            var floor = new GameObject("Floor").AddComponent<BoxCollider>();
            floor.size = new Vector3(40, 1, 40);
            floor.transform.position = Vector3.down * .5f;
            Physics.SyncTransforms();
            yield return null;

            Spawn();
            Step(0, 11, 6);
            yield return new WaitForSeconds(2.04f);
            var pause = monster.transform.position;
            yield return new WaitForSeconds(.23f);
            Expect(Vector3.Distance(pause, monster.transform.position) < .02f, "pause to listen");
            yield return new WaitForSeconds(.43f);
            var p = monster.transform.position;
            Expect(monster.State == MonsterAI.Activity.Stalk && Mathf.Abs(p.x) > .3f &&
                p.z > .35f && monster.Anger == 0, $"quiet flank {p} {monster.State}");
            Step(0, 5);
            yield return new WaitForSeconds(.4f);
            Expect(monster.State == MonsterAI.Activity.Crawl, "sprint interrupts stalk");

            Spawn();
            var cover = new GameObject("Cover").AddComponent<BoxCollider>();
            cover.size = new Vector3(.35f, 2, .35f);
            cover.transform.position = new Vector3(-.84f, .5f, 3.46f);
            Physics.SyncTransforms();
            Step(0, 11, 6);
            yield return new WaitForSeconds(1.86f);
            Expect(monster.transform.position.x < -.22f, $"prefer cover {monster.transform.position}");
            Object.Destroy(cover.gameObject);
            yield return null;

            string[] cases = { "crossing", "source change", "reversal", "blocked prediction" };
            for (int i = 0; i < cases.Length; i++)
            {
                Spawn();
                BoxCollider blocker = null;
                if (i == 3)
                {
                    blocker = new GameObject("Corner").AddComponent<BoxCollider>();
                    blocker.size = new Vector3(.2f, 2, 2);
                    blocker.transform.position = new Vector3(1, .5f, 7);
                    Physics.SyncTransforms();
                }
                Step(-2.4f, 7);
                yield return new WaitForSeconds(.25f);
                Step(-1.2f, 7);
                yield return new WaitForSeconds(.25f);
                Step(0, 7, 12, i == 1 ? 2UL : 1UL);
                if (i == 2)
                {
                    yield return new WaitForSeconds(.24f);
                    Step(-1.2f, 7);
                }
                yield return new WaitForSeconds(.44f);
                p = monster.transform.position;
                Expect(i == 0 ? p.x > .15f : i == 2 ? p.x < -.22f : Mathf.Abs(p.x) < .24f, $"{cases[i]} {p}");
                if (blocker) Object.Destroy(blocker.gameObject);
            }

            Spawn();
            Step(0, 6);
            yield return new WaitForSeconds(2.4f);
            Expect(monster.State == MonsterAI.Activity.Probe, "search at lost sound");
            yield return new WaitForSeconds(settings.probeSeconds);
            Expect(monster.State == MonsterAI.Activity.Idle || monster.State == MonsterAI.Activity.Roam,
                "silence ends search");

            var player = new Target();
            PlayerRegistry.Register(player);
            for (int i = 0; i < 3; i++)
            {
                Spawn();
                player.hits = 0;
                player.Body.position = Vector3.forward * .9f;
                var motion = new SerializedObject(monster.GetComponent<MonsterMotion>());
                var claw = (Transform)motion.FindProperty("limbs").GetArrayElementAtIndex(0)
                    .FindPropertyRelative("claw").objectReferenceValue;
                yield return new WaitForSeconds(settings.strikeWindup * .6f);
                Expect(monster.State == MonsterAI.Activity.Strike && player.hits == 0, "windup before hit");
                if (i == 1) player.Body.position += Vector3.right * 2;
                BoxCollider wall = null;
                if (i == 2)
                {
                    wall = new GameObject("Barrier").AddComponent<BoxCollider>();
                    wall.size = new Vector3(3, 3, .1f);
                    wall.transform.position = Vector3.forward * .45f;
                    Physics.SyncTransforms();
                }
                float end = Time.time + settings.strikeWindup;
                while (Time.time < end && monster.State == MonsterAI.Activity.Strike) yield return null;
                yield return null;
                var contact = player.Body.position + Vector3.up * .75f;
                if (i == 0)
                {
                    float miss = ContactDistance(claw, contact);
                    Expect(miss < .2f, $"claw at impact error={miss:F3}");
                }
                yield return new WaitForSeconds(settings.recovery * .55f);
                Expect(monster.State == MonsterAI.Activity.Recover && player.hits == (i == 0 ? 1 : 0),
                    $"hit / dodge / barrier case {i} hits={player.hits}");
                if (i == 0) Expect(ContactDistance(claw, contact) > .55f, "claw withdrawn");
                if (wall) Object.Destroy(wall.gameObject);
            }
            PlayerRegistry.Unregister(player);
            // Exercise the real networked miner as well as the cave-style IPlayer.
            var miner = Object.Instantiate(minerPrefab, Vector3.forward * 10, Quaternion.identity)
                .GetComponent<PlayerHealth>();
            miner.GetComponent<NetworkObject>().SpawnAsPlayerObject(NetworkManager.ServerClientId);
            yield return null;
            int health = miner.Health;
            yield return CheckVault(miner);
            settings.jump.vaultChance = 0;
            for (int i = 0; i < 3; i++)
            {
                Spawn();
                miner.ServerTeleport(Vector3.forward * .9f, Quaternion.identity);
                // Select an existing cooldown or guaranteed third strike. Other components
                // also consume Unity's random stream before the next server frame.
                const System.Reflection.BindingFlags flags =
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                if (i == 2) typeof(MonsterAI).GetField("sweeps", flags).SetValue(monster, 2);
                else typeof(MonsterAI).GetField("nextPierce", flags).SetValue(monster, Time.time + 1);
                yield return new WaitForSeconds(settings.strikeWindup * .72f);
                Expect(monster.State == MonsterAI.Activity.Strike, "miner targeted");
                if (i == 0) miner.ServerTeleport(new Vector3(1.6f, 0, .9f), Quaternion.identity);
                yield return new WaitForSeconds(settings.strikeWindup * .55f);
                var state = monster.State;
                if (i == 0) Expect(state == MonsterAI.Activity.Recover && miner.Health == health, "miner sidestep");
                if (i == 1) Expect(state == MonsterAI.Activity.ListenDown && miner.Health == health, "miner swept");
                if (i == 2) Expect(state == MonsterAI.Activity.Recover && miner.Health < health,
                    $"miner pierced state={state} hp={miner.Health}/{health}");
                miner.ServerRevive(Vector3.forward * 10);
                yield return null;
            }
            Debug.Log($"HUNT END errors={errors}");
            EditorApplication.Exit(errors == 0 ? 0 : 1);
        }
    }
}

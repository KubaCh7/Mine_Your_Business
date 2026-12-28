using System.Collections;
using CaveTest;
using MineYourBusiness.Core;
using MineYourBusiness.Monsters;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MineYourBusiness.Player.EditorTools
{
    [InitializeOnLoad]
    public static class CaveEncounterTest
    {
        const string Key = "MYB.CaveEncounterTest";
        static double deadline;
        static bool started;
        static int errors;

        static CaveEncounterTest()
        {
            if (SessionState.GetBool(Key, false)) Hook();
        }

        public static void Run()
        {
            if (!Application.isBatchMode) throw new System.InvalidOperationException("Run in batch mode only.");
            EditorSceneManager.OpenScene("Assets/_Game/World/CaveTest/CaveTest.unity");
            SessionState.SetBool(Key, true);
            Hook();
            EditorApplication.EnterPlaymode();
        }

        static void Hook()
        {
            deadline = EditorApplication.timeSinceStartup + 240;
            EditorApplication.update += Tick;
            Application.logMessageReceived += OnLog;
        }

        static void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) errors++;
        }

        static void Tick()
        {
            if (EditorApplication.timeSinceStartup > deadline)
            {
                Debug.LogError("CAVE CHECK timed out");
                Finish();
                return;
            }
            if (!EditorApplication.isPlaying || started) return;
            var game = Object.FindAnyObjectByType<Game>();
            if (!game || !game.player) return;
            started = true;
            game.player.StartCoroutine(Check(game));
        }

        static void Finish()
        {
            SessionState.EraseBool(Key);
            EditorApplication.update -= Tick;
            Debug.Log($"CAVE CHECK END errors={errors}");
            EditorApplication.Exit(errors == 0 ? 0 : 1);
        }

        static void Require(bool ok, string detail)
        {
            if (!ok) Debug.LogError("CAVE CHECK failed: " + detail);
        }

        static void CheckPools()
        {
            var settings = ScriptableObject.CreateInstance<CaveEncounterSettings>();
            var first = new GameObject("Pool test A");
            var second = new GameObject("Pool test B");
            first.SetActive(false);
            second.SetActive(false);
            first.AddComponent<Unity.Netcode.NetworkObject>();
            second.AddComponent<Unity.Netcode.NetworkObject>();
            settings.monsterPrefab = first;
            settings.rustyVeinMonsters = new[] { first, second, first, null };
            settings.fungalHollowMonsters = new[] { second };
            var members = new System.Collections.Generic.HashSet<GameObject>(settings.MonstersFor(CaveType.RustyVein));
            Require(members.Count == 2, "duplicate or missing pool entries");
            var draws = new System.Collections.Generic.HashSet<GameObject>();
            for (int i = 0; i < 128; i++) draws.Add(settings.RollMonster(CaveType.RustyVein));
            Require(draws.SetEquals(members), "random draw did not cover pool");
            Require(settings.RollMonster(CaveType.FungalHollow) == second, "wrong map pool");
            Require(settings.RollMonster(CaveType.FloodedShaft) == first, "legacy fallback");
            Object.Destroy(first);
            Object.Destroy(second);
            Object.Destroy(settings);
        }

        static IEnumerator Check(Game game)
        {
            yield return null;
            CheckPools();
            var pools = Resources.Load<CaveEncounterSettings>("CaveEncounterSettings");
            Require(pools, "missing encounter settings");
            if (pools)
            {
                foreach (CaveType type in System.Enum.GetValues(typeof(CaveType)))
                {
                    var members = new System.Collections.Generic.HashSet<GameObject>(pools.MonstersFor(type));
                    Require(members.Count > 0 && members.Contains(pools.RollMonster(type)), $"invalid pool {type}");
                }
            }
            Require(!Object.FindAnyObjectByType<MonsterAI>(), "monster in lobby");
            var player = game.player;
            foreach (CaveType type in System.Enum.GetValues(typeof(CaveType)))
            {
                int last = -1;
                foreach (int seed in new[] { 137, 137, 291 })
                {
                    Debug.Log($"CAVE CHECK loading {type} seed={seed}");
                    Random.InitState(seed + last);
                    game.Go(type, seed);
                    while (game.busy) yield return null;
                    yield return null;
                    var all = Object.FindObjectsByType<MonsterAI>(FindObjectsSortMode.None);
                    Require(all.Length == 1 && all[0].IsSpawned && all[0].IsServer, $"spawn {type} {seed} count={all.Length}");
                    if (all.Length != 1) { game.Hub(); yield return null; continue; }

                    var monster = all[0];
                    var start = monster.transform.position;
                    Random.InitState(310 + (int)type + seed);
                    var world = game.world;
                    var room = world.cave.RoomAt(start);
                    if (room == null)
                    {
                        Require(false, "monster outside a room");
                        game.Hub();
                        yield return null;
                        continue;
                    }
                    float distance = Vector3.Distance(start, player.transform.position);
                    int depth = world.cave.Route(world.cave.station, room).Count;
                    Debug.Log($"CAVE CHECK {type} seed={seed} room={room.id} distance={distance:F1} depth={depth} aboveWater={start.y-world.water:F1} lair={world.cave.lairs.Contains(room)}");
                    Require(depth >= 2 && distance >= 30 && start.y > world.water &&
                        !Physics.CheckSphere(start, .29f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), "unsafe spawn");
                    if (last >= 0 && seed == 137) Require(room.id != last, "repeated chamber");
                    if (last < 0)
                    {
                        player.auto = Vector2.up;
                        yield return new WaitForSeconds(.65f);
                        player.auto = Vector2.zero;
                        Require(monster.Anger == 0 && monster.State == MonsterAI.Activity.Idle, "heard steps at station");
                        float end = Time.time + 8;
                        while (Time.time < end && Vector3.Distance(start, monster.transform.position) < .55f) yield return null;
                        float patrol = Vector3.Distance(start, monster.transform.position);
                        Require(patrol >= .55f, "patrol");
                        var breath = GameObject.Find("Monster sounds/Creature breath")?.GetComponent<AudioSource>();
                        Require(breath && breath.volume <= .077f &&
                            breath.GetCustomCurve(AudioSourceCurveType.CustomRolloff).Evaluate(1) < .001f,
                            "breathing gain or distance attenuation");
                        // Approach using the real cave controller's movement input.
                        var direction = (room.pos - start).normalized;
                        direction.y = 0;
                        var point = start + direction.normalized * 3.5f;
                        if (Physics.Raycast(point + Vector3.up * 1.4f, Vector3.down, out var floor, 4)) point = floor.point;
                        player.Teleport(point + Vector3.up * .05f, 0);
                        player.Face(monster.transform.position - point);
                        player.auto = Vector2.up;
                        end = Time.time + 1.4f;
                        while (Time.time < end && monster.Anger == 0) yield return null;
                        player.auto = Vector2.zero;
                        Require(monster.Anger > 0, "reaction to steps");
                        Debug.Log($"CAVE CHECK {type} patrol={patrol:F2} anger={monster.Anger:F2} state={monster.State}");
                        end = Time.time + 9;
                        while (Time.time < end && player.health > 84) yield return null;
                        Require(player.health <= 84, "damage");
                        Debug.Log($"CAVE CHECK {type} hp={player.health:F1} state={monster.State}");
                    }
                    last = room.id;
                    game.Hub();
                    yield return null;
                    yield return null;
                    Require(!Object.FindAnyObjectByType<MonsterAI>() && PlayerRegistry.All.Count == 0, "lobby cleanup");
                }
            }
            Finish();
        }
    }
}

using System.Collections;
using CaveTest;
using MineYourBusiness.Core;
using MineYourBusiness.Monsters;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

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
            deadline = EditorApplication.timeSinceStartup + 360;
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
            CaveEncounter.TestOverride = null;
            SessionState.EraseBool(Key);
            EditorApplication.update -= Tick;
            Debug.Log($"CAVE CHECK END errors={errors}");
            EditorApplication.Exit(errors == 0 ? 0 : 1);
        }

        static void Require(bool ok, string detail)
        {
            if (!ok) Debug.LogError("CAVE CHECK failed: " + detail);
        }

        // Keep the real cave controller and networked monster. Move both onto
        // a temporary clear ledge so generated rocks cannot bias this measurement.
        static IEnumerator CheckVault(CaveTest.Player player, MonsterAI monster)
        {
            var platform = new GameObject("Vault test ledge").AddComponent<BoxCollider>();
            var origin = player.transform.position + Vector3.up * 70;
            platform.transform.position = origin + Vector3.forward * 3 - Vector3.up * .5f;
            platform.size = new Vector3(12, 1, 16);
            var serialized = new SerializedObject(monster);
            var field = serialized.FindProperty("settings");
            var cfg = Object.Instantiate((MonsterSettings)field.objectReferenceValue);
            cfg.jump.vaultChance = 1;
            cfg.bearingError = 0;
            field.objectReferenceValue = cfg;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            monster.GetComponent<Unity.Netcode.Components.NetworkTransform>().Teleport(
                origin + Vector3.up * .46f, Quaternion.identity, monster.transform.localScale);
            var start = origin + Vector3.forward * 4;
            player.Teleport(start, 180);
            Physics.SyncTransforms();
            GameEvents.RaiseNoiseMade(new NoiseInfo { Position = start + Vector3.up * .15f,
                Kind = NoiseKind.Footstep, Radius = 12 });
            float end = Time.time + 1.28f;
            float peak = 0;
            bool hit = false;
            while (Time.time < end)
            {
                yield return new WaitForFixedUpdate();
                if (monster.State == MonsterAI.Activity.Vault && player.health < 90) hit = true;
                peak = Mathf.Max(peak, player.cam.transform.forward.y);
            }
            float push = player.transform.position.z - start.z;
            Debug.Log($"CAVE CHECK vault hp={player.health:F1} push={push:F2} camera={peak:F3}");
            Require(hit && Mathf.Abs(player.health - (100 - cfg.strikeDamage)) < 2, "vault damage");
            Require(Mathf.Abs(push - cfg.jump.vaultPush) < .1f, "vault push");
            Require(peak > .045f && Mathf.Abs(player.cam.transform.forward.y) < .025f, "vault camera");
            // Return to the regular Update phase before the caller leaves the cave.
            // FixedUpdate can run multiple times in one frame, before LateUpdate cleanup.
            yield return null;
            Object.Destroy(platform.gameObject);
            Object.Destroy(cfg);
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

        static void Capture(Camera camera, string name)
        {
            if (!System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-broodPreview" || a == "-briarPreview")) return;
            var old = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(960, 600, 24);
            camera.targetTexture = rt;
            camera.Render();
            RenderTexture.active = rt;
            var pixels = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            pixels.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
            System.IO.File.WriteAllBytes("Logs/" + name + ".jpg", pixels.EncodeToJPG(94));
            Object.Destroy(pixels);
            camera.targetTexture = null;
            RenderTexture.active = old;
            RenderTexture.ReleaseTemporary(rt);
        }

        static IEnumerator CheckSpiders(Game game, CaveEncounterSettings pools)
        {
            var colony = Object.FindAnyObjectByType<SpiderColony>();
            Require(colony && colony.IsServer && colony.Count >= 3 && colony.Count <= 4, "pit count");
            if (!colony || colony.Count == 0) yield break;
            var p = game.player;
            var site = colony.At(0).Point;
            Require(colony.hollow && colony.distant && colony.stride.Length == 6 &&
                System.Array.TrueForAll(colony.stride, mesh => mesh && mesh.vertexCount > colony.distant.vertexCount),
                "missing spider mesh or stride");
            Debug.Log($"BROOD {game.world.cave.spec.type} count={colony.Count} site={site}");
            float distance = game.world.cave.spec.type == CaveType.FloodedShaft ? 1.43f : 2.61f;
            // Find actual footing on the generated tunnel instead of assuming north is open.
            Vector3 stand = site + Vector3.back*.8f;
            float yaw = 0;
            for (int j = 0; j < 16; j++)
            {
                var point = site + Quaternion.Euler(0,22.5f*j,0)*Vector3.back*distance;
                if (!Physics.Raycast(point+Vector3.up*.45f,Vector3.down,out var hit,.8f) ||
                    Mathf.Abs(hit.point.y-site.y) > .25f || hit.normal.y < .9f ||
                    Physics.CheckCapsule(hit.point+Vector3.up*.42f,hit.point+Vector3.up*1.52f,.34f) ||
                    Physics.Linecast(site+Vector3.up*.32f,hit.point+Vector3.up*.6f)) continue;
                stand = hit.point;
                yaw = j*22.5f;
                break;
            }
            p.Teleport(stand + Vector3.up*.08f,yaw);
            p.Tilt(55);
            bool preview = System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-broodPreview");
            float start = Time.time;
            while (!colony.At(0).Chasing && Time.time-start < 1) yield return null;
            Require(colony.At(0).Chasing && !p.locked && p.cc.enabled, "controls lost before contact");
            while (!colony.At(0).Active && Time.time-start < pools.chaseSeconds+1) yield return null;
            Require(Vector3.Distance(colony.At(0).Front,colony.At(0).From) <= pools.contactRadius,
                "caught outside contact radius");
            Require(p.locked && colony.At(0).Active, $"no grab at {p.transform.position} grounded={p.Grounded} radius={pools.grabRadius}");
            if (!colony.At(0).Active) yield break;
            int frame = 0;
            double elapsed = 0;
            string prefix = "rush-" + game.world.cave.spec.type;
            while (elapsed < pools.pullSeconds + .35f)
            {
                elapsed = colony.NetworkManager.ServerTime.Time - colony.At(0).Began;
                if (preview && elapsed < pools.pullSeconds*.88f && elapsed >= frame/30.0)
                {
                    int number = Mathf.FloorToInt((float)elapsed*30);
                    Capture(p.cam, $"{prefix}-{number:D3}");
                    frame = number + 1;
                }
                yield return null;
            }
            Require(p.transform.position.y < site.y-1.6f, "not submerged");
            yield return new WaitForSeconds(pools.darknessSeconds+pools.ejectSeconds);
            int count = colony.Wounds(0).Count;
            Require(count >= 2 && count <= 5, "bite count");
            Require(p.body.Down, "not thrown out as a ragdoll");
            for (float end = Time.time + 12f; p.body.Down && Time.time < end;) yield return null;
            Require(!p.locked && p.cc.enabled, "does not stand again");
            yield return new WaitForSeconds(pools.venomInterval);
            Require(Vector3.Distance(site,colony.At(0).Point)>3, "pit did not move");
            Require(p.health <= 100-count+.1f, "venom cancelled by regen");
            Debug.Log($"BROOD relocated={colony.At(0).Point} bites={count} hp={p.health}");
            var keyboard = InputSystem.AddDevice<Keyboard>();
            InputSystem.EnableDevice(keyboard);
            for (int i = 0; i < 5; i++)
            {
                if (colony.Wounds(0).At(i) == 0) continue;
                p.Tilt(43+i*9);
                yield return null;
                Capture(p.cam,"brood-care");
                float stop = Time.time + pools.selfSeconds + .55f;
                bool sawHold = false;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(UnityEngine.InputSystem.Key.X));
                while (Time.time < stop)
                {
                    keyboard.MakeCurrent();
                    sawHold |= colony.Pulling;
                    yield return null;
                }
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                Require(colony.Wounds(0).At(i) == 0, $"fang extraction {i} angle={p.cam.transform.eulerAngles} focus={colony.Focused} held={sawHold}");
                if (errors > 0) break;
            }
            InputSystem.RemoveDevice(keyboard);
            Require(colony.Wounds(0).Count == 0, "venom remains");
            float hp = p.health;
            yield return new WaitForSeconds(pools.venomInterval+.2f);
            Require(p.health >= hp, "damage after treatment");
        }

        static IEnumerator CheckBriars(Game game,CaveEncounterSettings pools)
        {
            foreach (CaveType type in System.Enum.GetValues(typeof(CaveType)))
            {
                var match = System.Linq.Enumerable.FirstOrDefault(pools.MonstersFor(type),x=>x.GetComponent<BriarRing>());
                Require((match != null) == (type == CaveType.FungalHollow),"Briar pool "+type);
                if (match) CaveEncounter.TestOverride = match;
            }
            Random.InitState(291);
            game.Go(CaveType.FungalHollow,291);
            while (game.busy) yield return null;
            yield return new WaitForSeconds(.7f);
            var ring = Object.FindAnyObjectByType<BriarRing>();
            Require(ring && ring.IsServer && ring.Count==0,"Briar station safety");
            var p = game.player;
            if (!ring || !CaveEncounter.TestLair(game,pools,out var site))
            {
                Require(false,"Briar test room");
                yield break;
            }
            p.Teleport(site.position+Vector3.up*.08f,0);
            yield return new WaitForSeconds(1.6f);
            Debug.Log($"BRIAR count={ring.Count} player={p.transform.position}");
            Require(ring.Count>=4 && ring.Count<=7,"Briar count");
            if (ring.Count==0) yield break;
            var seeds = new System.Collections.Generic.HashSet<int>();
            for (int i=0;i<ring.Count;i++) Require(seeds.Add(ring.At(i).seed),"duplicate Briar");
            var feet = ring.At(0).feet;
            p.Face(feet-p.transform.position);
            p.Tilt(22);
            yield return null;
            Capture(p.cam,"briar-small");
            p.Teleport(ring.At(0).feet+Vector3.up*.04f,0);
            float stompDeadline = Time.time+1.5f;
            while (ring.At(0).phase==BriarRing.Phase.Tease && Time.time<stompDeadline) yield return null;
            Require(ring.At(0).phase==BriarRing.Phase.Grudge,"Briar stomp");
            float until = Time.time+35;
            bool risen=false, attacking=false;
            var phase = BriarRing.Phase.Tease;
            while (Time.time<until && p.health>90)
            {
                var g = ring.At(0);
                var dir = g.feet-p.transform.position;
                if (phase!=g.phase)
                {
                    phase=g.phase;
                    Debug.Log($"BRIAR {phase} position={g.feet} distance={dir.magnitude}");
                    if (phase==BriarRing.Phase.Rise)
                    {
                        risen=true;
                        int wolves=0;
                        for (int j=0;j<ring.Count;j++)
                            if (ring.At(j).phase==BriarRing.Phase.Rise && ring.At(j).start==g.start) wolves++;
                        Require(wolves>=ring.Count-1,"unsynchronized pack");
                        Require(Vector3.Dot(dir.normalized,p.transform.forward)<-.65f,"visible transformation");
                        p.Face(dir);
                        p.Tilt(-8);
                    }
                }
                for (int j=0;j<ring.Count;j++)
                    if (ring.At(j).phase==BriarRing.Phase.Slash) attacking=true;
                if (phase==BriarRing.Phase.Rise && ring.NetworkManager.ServerTime.Time-g.start>1.82 && risen)
                {
                    Capture(p.cam,"briar-grown");
                    risen=false;
                }
                yield return null;
            }
            Debug.Log($"BRIAR hp={p.health}");
            Require(attacking && p.health<=100-ring.rules.damage+1,"Briar attack");
            game.Hub();
            yield return null;
            yield return null;
            Require(!Object.FindAnyObjectByType<BriarRing>() && PlayerRegistry.All.Count==0,"Briar cleanup");
        }

        static IEnumerator Check(Game game)
        {
            Application.targetFrameRate = 60;
            // Dedicated batch process exits at Finish. Keep the project's input asset untouched.
            var input = Object.Instantiate(InputSystem.settings);
            input.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            input.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings = input;
            yield return null;
            // The game opens on the main menu, which holds the player and the camera: press PLAY, without the film.
            if (game.front && game.front.On)
            {
                var film = Game.Intro;
                Game.Intro = null;
                Require(game.front.Find("PLAY"), "no PLAY in the menu");
                game.front.Do(MainMenu.Cmd.Enter);
                float wait = Time.realtimeSinceStartup + 10;
                while ((game.front.On || game.cut || game.player.locked) && Time.realtimeSinceStartup < wait) yield return null;
                Game.Intro = film;
                Require(!game.front.On && !game.cut && !game.player.locked, "the menu did not let the player go");
            }
            CheckPools();
            var pools = Resources.Load<CaveEncounterSettings>("CaveEncounterSettings");
            Require(pools, "missing encounter settings");
            if (System.Array.Exists(System.Environment.GetCommandLineArgs(),a=>a=="-briarQuick"))
            {
                yield return CheckBriars(game,pools);
                Finish();
                yield break;
            }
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
            bool quick = System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-broodQuick");
            foreach (CaveType type in System.Enum.GetValues(typeof(CaveType)))
            {
                int last = -1;
                foreach (int seed in quick ? new[] { 291 } : new[] { 137, 137, 291 })
                {
                    Debug.Log($"CAVE CHECK loading {type} seed={seed}");
                    Random.InitState(seed + last);
                    CaveEncounter.TestOverride = seed == 291 ?
                        System.Linq.Enumerable.First(pools.MonstersFor(type), x => x.GetComponent<SpiderColony>()) :
                        pools.monsterPrefab;
                    game.Go(type, seed);
                    while (game.busy) yield return null;
                    yield return null;
                    if (seed == 291)
                    {
                        yield return CheckSpiders(game,pools);
                        game.Hub();
                        yield return null;
                        yield return null;
                        Require(!Object.FindAnyObjectByType<SpiderColony>() && PlayerRegistry.All.Count == 0, "colony cleanup");
                        if (quick || errors > 0) { Finish(); yield break; }
                        continue;
                    }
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
                    if (type == CaveType.RustyVein && seed == 291) yield return CheckVault(player, monster);
                    last = room.id;
                    game.Hub();
                    yield return null;
                    yield return null;
                    var remaining = Object.FindObjectsByType<MonsterAI>(FindObjectsSortMode.None).Length;
                    Require(remaining == 0 && PlayerRegistry.All.Count == 0,
                        $"lobby cleanup monsters={remaining} players={PlayerRegistry.All.Count}");
                }
            }
            Finish();
        }
    }
}

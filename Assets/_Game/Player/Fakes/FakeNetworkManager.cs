using MineYourBusiness.Core;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Player.Fakes
{
    // Localhost only. This prefab is used exclusively by Test_Antek.
    [RequireComponent(typeof(NetworkManager), typeof(UnityTransport))]
    public sealed class FakeNetworkManager : MonoBehaviour
    {
        [SerializeField] private Camera previewCamera;
        [SerializeField] private AudioClip pickaxeHit, blockedHit, rockfall;
        [SerializeField] private GameObject depositPrefab, orePrefab;
        [SerializeField] private GameObject heavyPrefab;
        [SerializeField] private GameObject monsterPrefab;
        [SerializeField] private GameObject lurePrefab;
        private readonly AudioSource[] voices = new AudioSource[8];
        private SoundVariation strikes, blocks, breaks;
        private NetworkManager manager;
        private GameObject skinwalker;
        private bool hunt, previousBackground;
        private float separateAt;
        private bool stagedPair;
        private SoundVariation roar;
        private readonly FakeMiningTimer miningTimer = new();

        // Test_Antek only. The shared game's audio system listens to the same event.
        private void OnEnable()
        {
            if (!voices[0]) voices[0] = CreateVoice();
            LocalSounds.Requested += PlayImpact;
            Pickaxe.SurfaceHit += PlaySurface;
        }

        private void OnDisable()
        {
            LocalSounds.Requested -= PlayImpact;
            Pickaxe.SurfaceHit -= PlaySurface;
        }

        private AudioSource CreateVoice()
        {
            var source = new GameObject("Test mining audio").AddComponent<AudioSource>();
            source.transform.SetParent(transform, false);
            source.spatialBlend = .68f;
            source.dopplerLevel = 0;
            source.minDistance = 2f;
            source.maxDistance = 16f;
            source.rolloffMode = AudioRolloffMode.Linear;
            return source;
        }

        private void PlayAt(Vector3 point, AudioClip clip, float gain, ref SoundVariation variation)
        {
            for (int i = 0; i < voices.Length; i++)
            {
                if (!voices[i]) voices[i] = CreateVoice();
                if (voices[i].isPlaying) continue;
                voices[i].transform.position = point;
                variation.Play(voices[i], clip, .99f, gain);
                return;
            }
        }

        // These two test cues have no IDs in the shared sound contract yet.
        private void PlaySurface(Pickaxe.ContactKind kind, Vector3 point)
        {
            if (kind == Pickaxe.ContactKind.Blocked && blockedHit)
                PlayAt(point, blockedHit, .85f, ref blocks);
            if (kind == Pickaxe.ContactKind.Break && rockfall)
                PlayAt(point, rockfall, .85f, ref breaks);
        }

        private void PlayImpact(SoundId id, Vector3 point)
        {
            if (id == SoundId.MonsterRoar && Monsters.Skinwalker.Active && monsterPrefab &&
                monsterPrefab.TryGetComponent<Monsters.MonsterAI>(out var monster) && monster.Settings && monster.Settings.chargeRoar)
                PlayAt(point, monster.Settings.chargeRoar, .74f, ref roar);
            if (id != SoundId.PickaxeHit || !pickaxeHit) return;
            PlayAt(point, pickaxeHit, .9f, ref strikes);
        }
        private string error;
        private bool waiting;
        private readonly bool[] slots = new bool[4];
        private readonly System.Collections.Generic.Dictionary<ulong, int> assigned = new();

        private void Start()
        {
            previousBackground = Application.runInBackground;
            Application.runInBackground = true;
            manager = GetComponent<NetworkManager>();
            gameObject.AddComponent<FakeMicrophone>();
            BuildMugTable();
            BuildAidCase();
            BuildJumpPlatforms();
            skinwalker = Resources.Load<GameObject>("Skinwalker");
            if (skinwalker && !manager.NetworkConfig.Prefabs.Contains(skinwalker)) manager.AddNetworkPrefab(skinwalker);
            foreach (var prefab in new[] { depositPrefab, orePrefab, heavyPrefab, monsterPrefab, lurePrefab })
                if (!manager.NetworkConfig.Prefabs.Contains(prefab)) manager.AddNetworkPrefab(prefab);
            manager.OnServerStarted += SpawnTestObjects;
            var args = System.Environment.GetCommandLineArgs();
            bool trial = System.Array.IndexOf(args, "-skinHost") >= 0 || System.Array.IndexOf(args, "-skinClient") >= 0;
            GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", (ushort)(trial ? 17846 : 7777), "127.0.0.1");
            manager.ConnectionApprovalCallback = Approve;
            manager.OnClientDisconnectCallback += Disconnected;
            FakeSkinwalkerTrial.Attach(this);
        }

        private static readonly Vector3 TableTop = new(-1.4f, .9f, -5.72f);
        private Material wood, steel;

        private void BuildMugTable()
        {
            var sample = lurePrefab.GetComponentInChildren<Renderer>(true).sharedMaterial;
            wood = new Material(sample) { color = new Color(.56f, .31f, .14f) };
            steel = new Material(sample) { color = new Color(.18f, .22f, .26f) };
            void Beam(Vector3 offset, Vector3 size, Material material)
            {
                var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
                part.name = "Mug table";
                part.transform.SetParent(transform, false);
                part.transform.position = TableTop + offset;
                part.transform.localScale = size;
                part.GetComponent<Renderer>().sharedMaterial = material;
            }
            for (int i = -3; i <= 1; i++)
                Beam(new Vector3(0, -.045f, .18f * i), new Vector3(2.36f, .09f, .175f), wood);
            foreach (float x in new[] { -.98f, .98f })
            {
                Beam(new Vector3(x, -.13f, -.18f), new Vector3(.105f, .08f, .91f), steel);
                foreach (float z in new[] { -.54f, .18f })
                    Beam(new Vector3(x, -.53f, z), new Vector3(.095f, .74f, .09f), steel);
            }
            Beam(new Vector3(0, -.66f, .18f), new Vector3(2f, .095f, .085f), wood);
        }

        private static readonly Vector3[] Platforms = { new(4.2f, 1.65f, 1.8f), new(4.2f, 1.28f, -3.2f) };
        private int nextPlatform;

        private void BuildJumpPlatforms()
        {
            foreach (var top in Platforms)
            {
                var deck = GameObject.CreatePrimitive(PrimitiveType.Cube);
                deck.name = "Pomost";
                deck.transform.SetParent(transform, false);
                deck.transform.position = top - Vector3.up * (top.y / 2);
                deck.transform.localScale = new Vector3(2.65f, top.y, 2.45f);
                deck.AddComponent<Footing>().surface = Footing.MaterialKind.Wood;
                // Keep one continuous collider under the planks and steel bracing.
                void Trim(Vector3 position, Vector3 size, Material material, float angle = 0)
                {
                    var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    part.name = "Pomost - okucie";
                    part.transform.SetPositionAndRotation(deck.transform.position + position,
                        Quaternion.Euler(0, 0, angle));
                    part.transform.localScale = size;
                    part.transform.SetParent(transform, true);
                    part.GetComponent<Collider>().enabled = false;
                    part.GetComponent<Renderer>().sharedMaterial = material;
                }
                deck.GetComponent<Renderer>().sharedMaterial = steel;
                for (int i = -3; i <= 3; i++)
                    Trim(new Vector3(0, top.y * .5f, .35f * i), new Vector3(2.67f, .032f, .338f), wood);
                for (int i = 0; i < 5; i++)
                    Trim(Vector3.up * ((i - 2) * (top.y - .28f) / 5),
                        new Vector3(2.67f, (top.y - .28f) / 5 - .018f, 2.47f), wood);
                foreach (float x in new[] { -1.23f, 1.23f })
                    Trim(Vector3.right * x, new Vector3(.14f, top.y, 2.51f), steel);
                foreach (float z in new[] { -1.25f, 1.25f })
                {
                    float slope = Mathf.Atan2(top.y - .28f, 2.32f);
                    Trim(Vector3.forward * z, new Vector3(2.32f / Mathf.Cos(slope), .13f, .042f),
                        steel, slope * Mathf.Rad2Deg);
                }
            }
        }

        private void PingPlatform()
        {
            var point = Platforms[nextPlatform] + Vector3.up * .15f;
            nextPlatform = 1 - nextPlatform;
            PlayAt(point, rockfall, .85f, ref breaks);
            GameEvents.RaiseNoiseMade(new NoiseInfo { Position = point, Kind = NoiseKind.ItemDrop, Radius = 24 });
        }

        private static readonly Vector3 AidTop = new(3.14f, .74f, -5.77f);
        private readonly NoiseLure[] supplies = new NoiseLure[4];
        private Material enamel, marking;

        private void BuildAidCase()
        {
            enamel = new Material(steel) { color = new Color(.08f, .39f, .31f) };
            marking = new Material(steel) { color = new Color(.97f,.92f,.77f) };
            void Panel(Vector3 offset, Vector3 size, Material paint, bool solid = false)
            {
                var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
                part.name = "Apteczka";
                part.transform.SetParent(transform, false);
                part.transform.position = AidTop + offset;
                part.transform.localScale = size;
                part.GetComponent<Collider>().enabled = solid;
                part.GetComponent<Renderer>().sharedMaterial = paint;
            }
            Panel(new Vector3(0,-.37f,0), new Vector3(1.43f,.74f,.65f), enamel, true);
            Panel(new Vector3(0,-.05f,0), new Vector3(1.45f,.095f,.67f), steel);
            foreach (int side in new[] {-1,1})
            {
                Panel(new Vector3(side*.57f,-.37f,0), new Vector3(.078f,.73f,.675f), steel);
                Panel(new Vector3(side*.57f,-.105f,-.35f), new Vector3(.116f,.165f,.04f), marking);
                Panel(new Vector3(0,-.39f,side*.33f), new Vector3(.34f,.11f,.014f), marking);
                Panel(new Vector3(0,-.39f,side*.33f), new Vector3(.11f,.34f,.014f), marking);
            }
        }

        private void Restock()
        {
            for (int i = 0; i < supplies.Length; i++)
            {
                if (supplies[i] && supplies[i].IsSpawned) continue;
                var pos = AidTop + new Vector3(.34f * (i - 1.5f), .09f, -.06f);
                var roll = Instantiate(lurePrefab, pos, Quaternion.identity);
                supplies[i] = roll.GetComponent<NoiseLure>();
                supplies[i].Configure(NoiseLure.Kind.Bandage);
                roll.GetComponent<NetworkObject>().Spawn(true);
            }
        }

        private void SpawnTestObjects()
        {
            Restock();
            for (int i = 0; i < 6; i++)
            {
                var pos = TableTop + new Vector3(.38f * (i - 2.5f), .125f, .125f);
                var mug = Instantiate(lurePrefab, pos, Quaternion.Euler(0, i % 2 == 0 ? 14 : -18, 0));
                mug.GetComponent<NoiseLure>().Configure(NoiseLure.Kind.Beer);
                mug.GetComponent<NetworkObject>().Spawn(true);
            }
            for (int i = 0; i < 4; i++)
            {
                var pos = TableTop + new Vector3(.38f * (i - 1.5f), .063f, -.155f);
                var shot = Instantiate(lurePrefab, pos, Quaternion.identity);
                shot.GetComponent<NoiseLure>().Configure(NoiseLure.Kind.Vodka);
                shot.GetComponent<NetworkObject>().Spawn(true);
            }
            foreach (float x in new[] { -.38f, .38f })
            {
                var pos = TableTop + new Vector3(x, .081f, -.46f);
                var rocks = Instantiate(lurePrefab, pos, Quaternion.identity);
                rocks.GetComponent<NoiseLure>().Configure(NoiseLure.Kind.Whisky);
                rocks.GetComponent<NetworkObject>().Spawn(true);
            }
            int usedColors = 0;
            for (int i = -1; i <= 1; i++)
            {
                int recipe = MysteryMix.Roll(ref usedColors);
                var pos = TableTop + new Vector3(.76f * i, .096f, -.46f);
                var glass = Instantiate(lurePrefab, pos, Quaternion.identity);
                glass.GetComponent<NoiseLure>().Configure(NoiseLure.Kind.Mystery, recipe);
                glass.GetComponent<NetworkObject>().Spawn(true);
            }
            var crystal = Instantiate(heavyPrefab, new Vector3(-3.55f, .57f, -5.05f), Quaternion.identity);
            // Start the test boulder on the floor, otherwise its initial drop lures the monster.
            var bottom = crystal.GetComponent<Collider>().bounds.min.y;
            crystal.transform.position += Vector3.up * (.003f - bottom);
            Physics.SyncTransforms();
            crystal.GetComponent<NetworkObject>().Spawn(true);
            var monster = hunt && skinwalker ? Instantiate(skinwalker, new Vector3(5, .15f, 4), Quaternion.identity) :
                Instantiate(monsterPrefab, new Vector3(.65f, 4.74f, -1.45f),
                Quaternion.LookRotation(Vector3.back, Vector3.down));
            monster.GetComponent<NetworkObject>().Spawn(true);
            for (int i = 0; i < 3; i++)
            {
                var p = new Vector3(.65f + .62f * i, .138f, -5.86f + .07f * (i % 2));
                Instantiate(lurePrefab, p, Quaternion.Euler(0, 27 * i, 0)).GetComponent<NetworkObject>().Spawn(true);
            }
        }

        private float respawnAt;

        // The test arena has no DayManager. Restart only after the last survivor is gone.
        private void UpdateTestRespawn()
        {
            var players = PlayerRegistry.All;
            if (!manager.IsServer || manager.ShutdownInProgress || players.Count == 0)
            {
                respawnAt = 0;
                return;
            }
            for (int i = 0; i < players.Count; i++)
                if (players[i].IsAlive)
                {
                    respawnAt = 0;
                    return;
                }

            if (respawnAt == 0 && players[0] is PlayerHealth player)
                respawnAt = Time.time + player.TestRespawnSeconds;
            if (respawnAt == 0 || Time.time < respawnAt) return;
            respawnAt = 0;
            Restock();
            for (int i = 0; i < players.Count; i++)
                if (assigned.TryGetValue(players[i].ClientId, out int slot))
                    players[i].ServerRevive(SpawnPoint(slot));
        }

        private static Vector3 SpawnPoint(int slot) =>
            new Vector3(slot == 0 ? 0 : slot == 1 ? 2 : slot == 2 ? -2 : 4, .05f, -7);

        private void Approve(NetworkManager.ConnectionApprovalRequest request,
            NetworkManager.ConnectionApprovalResponse response)
        {
            int index = System.Array.IndexOf(slots, false);
            response.Approved = index >= 0;
            if (index < 0) return;
            slots[index] = true;
            assigned[request.ClientNetworkId] = index;
            response.CreatePlayerObject = true;
            response.Position = SpawnPoint(index);
            response.Rotation = Quaternion.identity;
        }

        private void Disconnected(ulong id)
        {
            if (assigned.Remove(id, out int index)) slots[index] = false;
            if (!manager.IsServer) error = "Rozłączono. Uruchom hosta i spróbuj ponownie.";
        }

        // The training miners share one prefab. Give each a visible helmet and chest band
        // so observers can check whose likeness was stolen, even on the owner's client.
        private readonly System.Collections.Generic.HashSet<Transform> painted = new();
        private static readonly Color[] colours = { new(1,.55f,.08f), new(.08f,.63f,.83f),
            new(.71f,.27f,.36f), new(.26f,.75f,.35f) };
        private void IdentifyCrew()
        {
            if (!Monsters.Skinwalker.Active) return;
            foreach (var player in PlayerRegistry.All)
            {
                if (!player.Body || !painted.Add(player.Body)) continue;
                var miner=player.Body.Find("Miner");
                if (!miner) continue;
                var block=new MaterialPropertyBlock();
                var tint=colours[(int)(player.ClientId%4)];
                foreach (var r in miner.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (r.name is not ("Helmet" or "Brim" or "Stripe")) continue;
                    r.GetPropertyBlock(block);
                    block.SetColor("_BaseColor",tint);
                    r.SetPropertyBlock(block);
                }
            }
        }

        // Opt-in two-window setup. Only positions the party and respawns the test hunter.
        // No forced identity, voice, target, attack or change to the isolation rules.
        internal void StagePair()
        {
            var walker = Monsters.Skinwalker.Active;
            if (!manager.IsServer || !walker || !walker.IsSpawned || PlayerRegistry.All.Count != 2) return;
            walker.NetworkObject.Despawn();
            foreach (var p in PlayerRegistry.All)
            {
                var point = new Vector3(p.ClientId == manager.LocalClientId ? 3 : 4, .05f, -3);
                if (!p.IsAlive) p.ServerRevive(point);
                p.ServerTeleport(point, Quaternion.Euler(0,180,0));
            }
            Instantiate(skinwalker, new Vector3(5,.15f,4), Quaternion.identity).GetComponent<NetworkObject>().Spawn(true);
            stagedPair = true;
            separateAt = Time.time + 9;
        }

        private void Update()
        {
            IdentifyCrew();
            UpdateTestRespawn();
            bool playing = manager.IsListening && manager.LocalClient?.PlayerObject != null;
            if (previewCamera && previewCamera.enabled == playing) previewCamera.enabled = !playing;
            if (playing)
            {
                waiting = false;
                if (manager.IsServer && Keyboard.current != null && Keyboard.current.f7Key.wasPressedThisFrame)
                    StagePair();
                if (separateAt > 0 && Time.time >= separateAt)
                {
                    separateAt = 0;
                    if (manager.IsServer && Monsters.Skinwalker.Active && PlayerRegistry.All.Count == 2)
                        foreach (var p in PlayerRegistry.All)
                            if (p.ClientId != manager.LocalClientId && p.IsAlive)
                                p.ServerTeleport(new Vector3(-13,.05f,-12), Quaternion.Euler(0,225,0));
                }
                if (manager.IsServer && Keyboard.current != null && Keyboard.current.jKey.wasPressedThisFrame)
                    PingPlatform();
                if (manager.IsServer && Keyboard.current != null && Keyboard.current.kKey.wasPressedThisFrame &&
                    manager.LocalClient.PlayerObject.TryGetComponent<PlayerHealth>(out var caller) &&
                    caller.IsAlive && !caller.Grabbed)
                    GameEvents.RaiseNoiseMade(new NoiseInfo { Kind = NoiseKind.Voice, Radius = 36,
                        Position = caller.Body.position + Vector3.up * 1.45f, SourceClientId = caller.ClientId });
                if (manager.LocalClient.PlayerObject.TryGetComponent<PlayerHealth>(out var player))
                    miningTimer.Tick(manager.ServerTime.Time, player.TestMiningSeconds);
            }
            if (manager.IsListening || manager.ShutdownInProgress) return;
            waiting = false;
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.f6Key.wasPressedThisFrame) BeginHunt();
            else if (keyboard.hKey.wasPressedThisFrame) Begin(true);
            else if (keyboard.cKey.wasPressedThisFrame) Begin(false);
        }

        public void BeginHunt()
        {
            if (!skinwalker || manager.IsListening) return;
            hunt = true;
            Begin(true);
            hunt = false;
        }

        public void Begin(bool host)
        {
            if (manager.IsListening || manager.ShutdownInProgress) return;
            error = null;
            separateAt = 0;
            stagedPair = false;
            waiting = host ? manager.StartHost() : manager.StartClient();
            if (!waiting) error = "Nie udało się uruchomić połączenia.";
        }

        private void OnGUI()
        {
            if (!manager) return;
            if (manager.IsListening && manager.LocalClient?.PlayerObject != null)
            {
                miningTimer.Draw();
                if (manager.IsServer && Monsters.Skinwalker.Active && PlayerRegistry.All.Count == 2)
                {
                    var phase = Monsters.Skinwalker.Active.CurrentPhase;
                    if (stagedPair && phase == Monsters.SkinwalkerMind.Phase.Beckon)
                        GUI.Box(new Rect(8, Screen.height-44, 335, 30), "Próba F7  •  Teraz obejrzyj się za siebie");
                    else if (phase == Monsters.SkinwalkerMind.Phase.Watch || phase == Monsters.SkinwalkerMind.Phase.Retreat)
                        GUI.Box(new Rect(8, Screen.height-44, 335, 30), separateAt > 0 ?
                            "Próba trwa. Za chwilę kolega się oddali." : "F7  •  Rozstaw obu graczy do próby od nowa");
                }
                return;
            }
            float w = Mathf.Min(460, Screen.width - 20);
            GUILayout.BeginArea(new Rect((Screen.width-w)/2, Screen.height*.5f-165, w, 330), GUI.skin.window);
            GUILayout.Label("POLIGON  /  AKUSTYKA", new GUIStyle(GUI.skin.label)
                { fontSize = 17, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter });
            if (waiting || manager.IsListening)
            {
                GUILayout.Label("Łączenie z hostem lokalnym...");
                if (GUILayout.Button("Anuluj")) manager.Shutdown();
            }
            else
            {
                GUILayout.Space(6);
                if (skinwalker && GUILayout.Button("Skinwalker   [F6]     •     Host testowy", GUILayout.Height(34))) BeginHunt();
                if (GUILayout.Button("Host   [H]     •     Graj sam lub załóż sesję", GUILayout.Height(34))) Begin(true);
                if (GUILayout.Button("Klient   [C]     •     Dołącz w drugim oknie", GUILayout.Height(32))) Begin(false);
                GUILayout.Label(error ?? "WASD   •   Shift  bieg   •   Ctrl  kucanie   •   Spacja  skok");
                GUILayout.Label("LPM  •  kop lub przytrzymaj     E  •  podnieś / upuść rudę");
                GUILayout.Label("M  •  mikrofon dla potwora    N  •  zmień mikrofon");
                GUILayout.Label("J  •  hałas na zmianę na obu pomostach (host)");
                GUILayout.Label("K  •  zasymuluj głos w miejscu gracza (host)");
            }
            GUILayout.EndArea();
        }

        private void OnDestroy()
        {
            Application.runInBackground = previousBackground;
            Destroy(wood);
            Destroy(steel);
            Destroy(enamel);
            Destroy(marking);
            miningTimer.Dispose();
            if (!manager) return;
            manager.OnClientDisconnectCallback -= Disconnected;
            manager.OnServerStarted -= SpawnTestObjects;
        }
    }
}

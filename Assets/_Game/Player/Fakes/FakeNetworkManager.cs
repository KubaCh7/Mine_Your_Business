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
            if (id != SoundId.PickaxeHit || !pickaxeHit) return;
            PlayAt(point, pickaxeHit, .9f, ref strikes);
        }
        private string error;
        private bool waiting;
        private readonly bool[] slots = new bool[4];
        private readonly System.Collections.Generic.Dictionary<ulong, int> assigned = new();

        private void Start()
        {
            manager = GetComponent<NetworkManager>();
            gameObject.AddComponent<FakeMicrophone>();
            foreach (var prefab in new[] { depositPrefab, orePrefab, heavyPrefab, monsterPrefab, lurePrefab })
                if (!manager.NetworkConfig.Prefabs.Contains(prefab)) manager.AddNetworkPrefab(prefab);
            manager.OnServerStarted += SpawnTestObjects;
            GameEvents.PlayerDied += TestDeath;
            GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", 7777, "127.0.0.1");
            manager.ConnectionApprovalCallback = Approve;
            manager.OnClientDisconnectCallback += Disconnected;
        }

        private void SpawnTestObjects()
        {
            var crystal = Instantiate(heavyPrefab, new Vector3(-3.55f, .57f, -5.05f), Quaternion.identity);
            // Start the test boulder on the floor, otherwise its initial drop lures the monster.
            var bottom = crystal.GetComponent<Collider>().bounds.min.y;
            crystal.transform.position += Vector3.up * (.003f - bottom);
            Physics.SyncTransforms();
            crystal.GetComponent<NetworkObject>().Spawn(true);
            var monster = Instantiate(monsterPrefab, new Vector3(.65f, .46f, .35f), Quaternion.Euler(0, 180, 0));
            monster.GetComponent<NetworkObject>().Spawn(true);
            for (int i = 0; i < 3; i++)
            {
                var p = new Vector3(.65f + .62f * i, .138f, -5.86f + .07f * (i % 2));
                Instantiate(lurePrefab, p, Quaternion.Euler(0, 27 * i, 0)).GetComponent<NetworkObject>().Spawn(true);
            }
        }

        private void TestDeath(PlayerDiedInfo info)
        {
            if (!manager.IsServer || !manager.ConnectedClients.TryGetValue(info.ClientId, out var client) ||
                !client.PlayerObject || !assigned.TryGetValue(info.ClientId, out int slot)) return;
            StartCoroutine(Respawn(client.PlayerObject.GetComponent<PlayerHealth>(), slot));
        }

        private System.Collections.IEnumerator Respawn(PlayerHealth player, int slot)
        {
            yield return new WaitForSeconds(player.TestRespawnSeconds);
            if (player && player.IsSpawned && player.IsServer && !player.IsAlive)
                player.ServerRevive(new Vector3(slot == 0 ? 0 : slot == 1 ? 2 : slot == 2 ? -2 : 4, .05f, -7));
        }

        private void Approve(NetworkManager.ConnectionApprovalRequest request,
            NetworkManager.ConnectionApprovalResponse response)
        {
            int index = System.Array.IndexOf(slots, false);
            response.Approved = index >= 0;
            if (index < 0) return;
            slots[index] = true;
            assigned[request.ClientNetworkId] = index;
            response.CreatePlayerObject = true;
            response.Position = new Vector3(index == 0 ? 0f : index == 1 ? 2f : index == 2 ? -2f : 4f, .05f, -7f);
            response.Rotation = Quaternion.identity;
        }

        private void Disconnected(ulong id)
        {
            if (assigned.Remove(id, out int index)) slots[index] = false;
            if (!manager.IsServer) error = "Rozłączono. Uruchom hosta i spróbuj ponownie.";
        }

        private void Update()
        {
            bool playing = manager.IsListening && manager.LocalClient?.PlayerObject != null;
            if (previewCamera && previewCamera.enabled == playing) previewCamera.enabled = !playing;
            if (playing) waiting = false;
            if (manager.IsListening || manager.ShutdownInProgress) return;
            waiting = false;
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.hKey.wasPressedThisFrame) Begin(true);
            else if (keyboard.cKey.wasPressedThisFrame) Begin(false);
        }

        public void Begin(bool host)
        {
            if (manager.IsListening || manager.ShutdownInProgress) return;
            error = null;
            waiting = host ? manager.StartHost() : manager.StartClient();
            if (!waiting) error = "Nie udało się uruchomić połączenia.";
        }

        private void OnGUI()
        {
            if (!manager || (manager.IsListening && manager.LocalClient?.PlayerObject != null)) return;
            float w = Mathf.Min(460, Screen.width - 20);
            GUILayout.BeginArea(new Rect((Screen.width-w)/2, Screen.height*.5f-112, w, 230), GUI.skin.window);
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
                if (GUILayout.Button("Host   [H]     •     Graj sam lub załóż sesję", GUILayout.Height(34))) Begin(true);
                if (GUILayout.Button("Klient   [C]     •     Dołącz w drugim oknie", GUILayout.Height(32))) Begin(false);
                GUILayout.Label(error ?? "WASD   •   Shift  bieg   •   Ctrl  kucanie   •   Spacja  skok");
                GUILayout.Label("LPM  •  kop lub przytrzymaj     E  •  podnieś / upuść rudę");
                GUILayout.Label("M  •  mikrofon dla potwora    N  •  zmień mikrofon");
            }
            GUILayout.EndArea();
        }

        private void OnDestroy()
        {
            GameEvents.PlayerDied -= TestDeath;
            if (!manager) return;
            manager.OnClientDisconnectCallback -= Disconnected;
            manager.OnServerStarted -= SpawnTestObjects;
        }
    }
}

using System.Collections.Generic;
using CaveTest;
using MineYourBusiness.Core;
using Unity.Netcode;
using Unity.Netcode.Transports.SinglePlayer;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MineYourBusiness.Player
{
    // Bridge for the standalone CaveTest scene. It has its own controller, HP and travel cycle.
    public sealed class CaveEncounter : MonoBehaviour, IPlayer, IVaultReceiver
    {
        private Game game;
        private CaveEncounterSettings settings;
        private NetworkManager host;
        private NetworkObject monster;
        private CaveTest.World current;
        private readonly Dictionary<CaveType, int> lastRooms = new();
        private float walked;
        private VaultImpact vaultImpact;

        void IVaultReceiver.ServerPush(Vector3 push, float seconds, float pitch)
        {
            if (host && host.IsServer && IsAlive) vaultImpact = new VaultImpact(push, seconds, pitch);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            SceneManager.sceneLoaded -= Attach;
            SceneManager.sceneLoaded += Attach;
        }

        private static void Attach(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != "CaveTest") return;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!root.TryGetComponent<Game>(out var game) || game.GetComponent<CaveEncounter>()) continue;
                game.gameObject.AddComponent<CaveEncounter>().game = game;
                break;
            }
        }

        private bool StartLocalHost()
        {
            if (NetworkManager.Singleton) return false;
            settings = Resources.Load<CaveEncounterSettings>("CaveEncounterSettings");
            if (!settings) return false;
            var prefabs = new HashSet<GameObject>();
            foreach (CaveType type in System.Enum.GetValues(typeof(CaveType)))
                foreach (var prefab in settings.MonstersFor(type)) prefabs.Add(prefab);
            if (prefabs.Count == 0) return false;

            var session = new GameObject("CaveTest local host");
            session.SetActive(false);
            host = session.AddComponent<NetworkManager>();
            host.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = session.AddComponent<SinglePlayerTransport>(),
                EnableSceneManagement = false
            };
            session.SetActive(true);
            foreach (var prefab in prefabs) host.AddNetworkPrefab(prefab);
            return host.StartHost();
        }

        private void LateUpdate()
        {
            // A world destroyed in a physics tick already compares equal to Unity null.
            if (!ReferenceEquals(current, null) && (!ReferenceEquals(current, game.world) || game.busy)) EndEncounter();
            if (!game.busy && game.world && current != game.world)
            {
                Physics.SyncTransforms();
                current = game.world;
                if (!host && !StartLocalHost())
                {
                    Debug.LogError("CaveTest: local monster host unavailable.");
                    enabled = false;
                    return;
                }
                Spawn();
            }
            if (!monster || !IsAlive) { vaultImpact = default; return; }
            if (vaultImpact.Active)
            {
                var player = game.player;
                var push = vaultImpact.Advance(Time.deltaTime);
                if (player.Free_ && player.cc.enabled) player.cc.Move(push);
                // CaveTest rebuilds the camera rotation from mouse input in Update.
                player.cam.transform.localRotation *= Quaternion.Euler(-vaultImpact.Pitch, 0, 0);
            }
            if (!game.player.Grounded) return;
            var velocity = game.player.cc.velocity;
            velocity.y = 0;
            float speed = velocity.magnitude;
            walked += speed * Mathf.Min(Time.deltaTime, .05f);
            if (walked < settings.stepDistance) return;
            walked %= settings.stepDistance;
            GameEvents.RaiseNoiseMade(new NoiseInfo
            {
                Kind = NoiseKind.Footstep, SourceClientId = ClientId,
                Position = Body.position + Vector3.up * .15f,
                Radius = speed > 5.5f ? settings.runRadius : settings.walkRadius
            });
        }

#if UNITY_EDITOR
        public static GameObject TestOverride { get; set; }
        public static bool TestLair(Game game,CaveEncounterSettings pools,out Pose site) =>
            CaveLair.Choose(game.world,game.player.transform.position,pools,-1,out site,out _);
#endif
        private void Spawn()
        {
            var type = current.cave.spec.type;
            var prefab = settings.RollMonster(type);
#if UNITY_EDITOR
            if (Application.isBatchMode && TestOverride) prefab = TestOverride;
#endif
            if (!prefab)
            {
                Debug.LogWarning($"CaveTest: no monster configured for {type}.");
                return;
            }
            // The petrified miners need the network game's list of floor places.
            if (prefab.TryGetComponent<Monsters.Petrified>(out _)) prefab = settings.monsterPrefab;
            if (prefab.TryGetComponent<Monsters.BriarRing>(out _))
            {
                var ring = Instantiate(prefab).GetComponent<Monsters.BriarRing>();
                ring.SetCave(current);
                monster = ring.GetComponent<NetworkObject>();
                monster.Spawn(true);
                PlayerRegistry.Register(this);
                return;
            }
            if (prefab.TryGetComponent<Monsters.SpiderColony>(out _))
            {
                var colony = Instantiate(prefab).GetComponent<Monsters.SpiderColony>();
                colony.SetCave(current);
                monster = colony.GetComponent<NetworkObject>();
                monster.Spawn(true);
                PlayerRegistry.Register(this);
                return;
            }
            int previous = lastRooms.TryGetValue(type, out var room) ? room : -1;
            if (!CaveLair.Choose(current, Body.position, settings, previous, out var pose, out int id))
            {
                Debug.LogWarning($"CaveTest: no safe monster lair for {type} seed {current.cave.seed}.");
                return;
            }
            lastRooms[type] = id;
            monster = Instantiate(prefab, pose.position, pose.rotation).GetComponent<NetworkObject>();
            monster.Spawn(true);
            PlayerRegistry.Register(this);
        }

        private void EndEncounter()
        {
            vaultImpact = default;
            PlayerRegistry.Unregister(this);
            if (monster && monster.IsSpawned && host && host.IsListening) monster.Despawn();
            monster = null;
            current = null;
            walked = 0;
        }

        private void OnDisable()
        {
            EndEncounter();
            if (!host) return;
            host.Shutdown();
            Destroy(host.gameObject);
        }

        public ulong ClientId => NetworkManager.ServerClientId;
        internal CaveTest.Player Miner => game.player;
        internal bool InCave => current && current == game.world && !game.busy;
        public Transform Body => game.player.transform;
        public bool IsAlive => current && current == game.world && !game.busy &&
            !game.player.locked && !game.player.fly && game.player.health > 0;

        public void ServerTakeDamage(int amount, DeathCause cause)
        {
            if (!host || !host.IsServer || !IsAlive || amount <= 0) return;
            var position = Body.position;
            game.player.Hurt(amount, Vector3.zero);
            if (game.player.health <= 0 || !game.world)
                GameEvents.RaisePlayerDied(new PlayerDiedInfo { ClientId = ClientId, Position = position, Cause = cause });
        }

        public void ServerKill(DeathCause cause) => ServerTakeDamage(Mathf.CeilToInt(game.player.health), cause);

        public void ServerTeleport(Vector3 position, Quaternion rotation)
        {
            if (!host || !host.IsServer) return;
            vaultImpact = default;
            float health = game.player.health;
            game.player.Teleport(position, rotation.eulerAngles.y);
            game.player.health = health;
        }

        public void ServerRevive(Vector3 position)
        {
            vaultImpact = default;
            if (host && host.IsServer) game.player.Teleport(position, 0);
        }
    }
}

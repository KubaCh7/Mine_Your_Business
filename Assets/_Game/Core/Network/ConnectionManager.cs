using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;
using MineYourBusiness.Economy;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // Starts and ends network sessions. Lives on the NetworkManager object.
    // For now the connection is direct: the host listens on a UDP port and the join code is the host's IP address.
    // Join codes through Relay replace this later, behind the same IConnectionService.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkManager), typeof(UnityTransport))]
    public sealed class ConnectionManager : MonoBehaviour, IConnectionService
    {
        public const int MaxPlayers = 4;
        public const ushort DefaultPort = 7777;
        private const string Localhost = "127.0.0.1";
        private const string LobbyFull = "Lobby is full";
        // The crew is away with the train. A new player waits for it to come back.
        private const string Away = "Shift in progress";
        public const string Lost = "Disconnected";
        private const string Failed = "Could not connect";

        public enum Phase { Menu, Connecting, Playing }

        // Automated tests use another port and listen on 127.0.0.1 only.
        public ushort Port { get; set; } = DefaultPort;
        public string ListenAddress { get; set; } = "0.0.0.0";

        public Phase State { get; private set; }
        public bool Hosting => State == Phase.Playing && manager && manager.IsHost;
        // Status or error line for the menu. Empty when there is nothing to say.
        public string Message { get; private set; } = "";
        // The player has read the error and goes on in the menu.
        public void Dismiss() { if (State == Phase.Menu) Message = ""; }
        // The host's address in the local network, for the other players to type in.
        public string JoinCode { get; private set; } = "";
        // True between Leave() and the moment Netcode has finished shutting down.
        public bool Busy => manager && manager.ShutdownInProgress;

        // Spawned by the host right after it starts. Mine Your Business > Build Main scene sets it.
        [SerializeField] private NetworkObject dayManager;

        private NetworkManager manager;
        private UnityTransport transport;
        private readonly bool[] slots = new bool[MaxPlayers];
        private readonly Dictionary<ulong, int> assigned = new();
        private TaskCompletionSource<bool> joining;
        private bool connected, leaving;

        private void Awake()
        {
            manager = GetComponent<NetworkManager>();
            transport = GetComponent<UnityTransport>();
            GameServices.Connection = this;
        }

        private void Start()
        {
            // Prefabs that Core spawns itself. Host and clients register the same ones, so their lists stay equal.
            // A prefab that is already on the manager's list is left alone.
            Register(dayManager);
            if (dayManager && dayManager.TryGetComponent<LobbyFixtures>(out var lobby))
            {
                foreach (var fixture in lobby.All) Register(fixture.prefab);
                foreach (var prefab in lobby.SpawnedLater) Register(prefab);
            }
            if (dayManager && dayManager.TryGetComponent<CaveMonster>(out var cave))
                foreach (var monster in cave.Prefabs) Register(monster);
            if (dayManager && dayManager.TryGetComponent<CaveOres>(out var ores))
            {
                Register(ores.Prefab);
                Register(ores.CrystalPrefab);
            }
            if (dayManager && dayManager.TryGetComponent<QuotaManager>(out var quota) && quota.CashPrefab)
                Register(quota.CashPrefab.GetComponent<NetworkObject>());
            manager.ConnectionApprovalCallback = Approve;
            manager.OnClientConnectedCallback += ClientConnected;
            manager.OnClientDisconnectCallback += ClientDisconnected;
            manager.OnClientStopped += Stopped;
            manager.OnServerStopped += Stopped;
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(GameServices.Connection, this)) GameServices.Connection = null;
            if (!manager) return;
            manager.OnClientConnectedCallback -= ClientConnected;
            manager.OnClientDisconnectCallback -= ClientDisconnected;
            manager.OnClientStopped -= Stopped;
            manager.OnServerStopped -= Stopped;
        }

        // The existing editor smoke test starts scenes through SendMessage("Begin", true).
        public void Begin(bool host)
        {
            if (host) HostAsync();
            else JoinAsync(Localhost);
        }

        public Task<bool> HostAsync()
        {
            if (!CanStart()) return Task.FromResult(false);
            Array.Clear(slots, 0, slots.Length);
            assigned.Clear();
            // Forced: the transport's own -port and -ip command line arguments must not change this.
            transport.SetConnectionData(true, Localhost, Port, ListenAddress);
            connected = leaving = false;
            Message = "";
            if (!manager.StartHost())
            {
                Message = "Could not start the host";
                State = Phase.Menu;
                return Task.FromResult(false);
            }
            JoinCode = LanAddress();
            State = Phase.Playing;
            if (dayManager) Instantiate(dayManager).Spawn();
            return Task.FromResult(true);
        }

        // The join code is the host's IP address. Empty means this computer.
        public Task<bool> JoinAsync(string joinCode)
        {
            if (!CanStart()) return Task.FromResult(false);
            string address = string.IsNullOrWhiteSpace(joinCode) ? Localhost : joinCode.Trim();
            if (address.Equals("localhost", StringComparison.OrdinalIgnoreCase)) address = Localhost;
            if (!IPAddress.TryParse(address, out var parsed) || parsed.AddressFamily != AddressFamily.InterNetwork)
            {
                Message = "Invalid host address";
                return Task.FromResult(false);
            }
            transport.SetConnectionData(true, address, Port);
            connected = leaving = false;
            JoinCode = "";
            Message = "Connecting...";
            State = Phase.Connecting;
            joining = new TaskCompletionSource<bool>();
            var result = joining.Task;
            if (!manager.StartClient()) Finish(Failed);
            return result;
        }

        public void Leave()
        {
            leaving = true;
            if (manager && (manager.IsListening || State != Phase.Menu)) manager.Shutdown();
            Finish("");
        }

        private void Register(NetworkObject prefab)
        {
            if (prefab && !manager.NetworkConfig.Prefabs.Contains(prefab.gameObject)) manager.AddNetworkPrefab(prefab.gameObject);
        }

        // The lobby place (0-3) the host gave that player. 0 for a player it does not know.
        public int SlotOf(ulong clientId) => assigned.TryGetValue(clientId, out int slot) ? slot : 0;

        private bool CanStart() => manager && State == Phase.Menu && !manager.IsListening && !manager.ShutdownInProgress;

        // Host side. Each player gets one of the four lobby places and keeps it until they leave.
        private void Approve(NetworkManager.ConnectionApprovalRequest request,
            NetworkManager.ConnectionApprovalResponse response)
        {
            int slot = Array.IndexOf(slots, false);
            if (slot < 0)
            {
                response.Approved = false;
                response.Reason = LobbyFull;
                return;
            }
            // The lobby and the cave never exist together, so nobody joins while the crew is on a trip.
            if (GameServices.Day is DayManager day && !day.CrewInLobby)
            {
                response.Approved = false;
                response.Reason = Away;
                return;
            }
            slots[slot] = true;
            assigned[request.ClientNetworkId] = slot;
            var position = Vector3.zero;
            float yaw = 0f;
            GameServices.World?.GetLobbySpawn(slot, out position, out yaw);
            response.Approved = true;
            response.CreatePlayerObject = true;
            response.Position = position;
            response.Rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        private void ClientConnected(ulong id)
        {
            if (id != manager.LocalClientId) return;
            connected = true;
            Message = "";
            State = Phase.Playing;
            joining?.TrySetResult(true);
            joining = null;
        }

        private void ClientDisconnected(ulong id)
        {
            if (manager.IsServer && assigned.Remove(id, out int slot)) slots[slot] = false;
            if (manager.IsServer || id != manager.LocalClientId || leaving) return;
            // The host tells a refused client why: the lobby is full, or the crew is away. Any other reason is
            // Netcode's own technical text, so the menu shows a plain lost or failed connection instead.
            string reason = manager.DisconnectReason ?? "";
            Finish(reason.Contains(LobbyFull) ? LobbyFull : reason.Contains(Away) ? Away : connected ? Lost : Failed);
        }

        private void Stopped(bool wasHost)
        {
            if (State == Phase.Menu) return;
            Finish(leaving ? "" : connected ? Lost : Failed);
        }

        // Back to the menu state. The first reason wins, so a later generic one does not replace it.
        private void Finish(string message)
        {
            if (State != Phase.Menu || joining != null) Message = message;
            State = Phase.Menu;
            JoinCode = "";
            connected = false;
            Array.Clear(slots, 0, slots.Length);
            assigned.Clear();
            joining?.TrySetResult(false);
            joining = null;
        }

        private static string LanAddress()
        {
            try
            {
                foreach (var card in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (card.OperationalStatus != OperationalStatus.Up ||
                        card.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    var properties = card.GetIPProperties();
                    if (properties.GatewayAddresses.Count == 0) continue;
                    foreach (var entry in properties.UnicastAddresses)
                        if (entry.Address.AddressFamily == AddressFamily.InterNetwork)
                            return entry.Address.ToString();
                }
            }
            catch (Exception)
            {
                // Some platforms do not let the game list network cards. The menu then shows localhost.
            }
            return Localhost;
        }
    }
}

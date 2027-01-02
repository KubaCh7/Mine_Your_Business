using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;
using MineYourBusiness.Economy;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport.Relay;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // Starts and ends network sessions. Lives on the NetworkManager object.
    // There are two kinds of game. A direct one: the host listens on a UDP port and the join code is the host's IP
    // address, for one computer or one local network. And one through the internet: OpenLineAsync gets a place on a
    // relay server first, HostAsync then starts there, and the join code is the short code of that place.
    // JoinAsync takes both: an address has dots, a code never does.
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
        private const string Asleep = "Crew is asleep";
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
        // What the other players type in: the host's address in the local network, or the code of an internet game.
        // A guest knows only the code it typed in itself, and no address.
        public string JoinCode { get; private set; } = "";
        // True between Leave() and the moment Netcode has finished shutting down.
        public bool Busy => manager && manager.ShutdownInProgress;

        // The game that runs, or is being called, goes through the internet.
        public bool Online { get; private set; }
        // OpenLineAsync is waiting for the online service.
        public bool Opening { get; private set; }
        // Tests and tools: no online service and no voice, so nothing leaves this computer.
        public bool DirectOnly { get; set; }

        // Set just before HostAsync, for that one game: the players gather in the waiting room (ICrewRoom) until the
        // host starts. Without it the game begins at once.
        public bool WaitForCrew { get; set; }

        // Set just before HostAsync, for that one game: the save it goes on with and is written to. Null: nothing is saved.
        public SaveGame Save { get; set; }

        // Spawned by the host right after it starts. Mine Your Business > Build Main scene sets it.
        [SerializeField] private NetworkObject dayManager;

        private NetworkManager manager;
        private UnityTransport transport;
        private readonly bool[] slots = new bool[MaxPlayers];
        private readonly Dictionary<ulong, int> assigned = new();
        private TaskCompletionSource<bool> joining;
        private bool connected, leaving;
        private RelayServerData? line;
        private string lineCode = "";
        // Goes up with every start, call and hang-up. An answer of the online service to an older one is ignored.
        private int turn;

        private void Awake()
        {
            manager = GetComponent<NetworkManager>();
            transport = GetComponent<UnityTransport>();
            GameServices.Connection = this;
            if (!TryGetComponent<VoiceChat>(out _)) gameObject.AddComponent<VoiceChat>();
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

        // Before HostAsync, for a game through the internet. False: Message says why, or the player gave up.
        public async Task<bool> OpenLineAsync()
        {
            if (!CanStart() || Opening || DirectOnly) return false;
            int mine = ++turn;
            Opening = true;
            Message = "";
            line = null;
            try
            {
                var (place, code) = await OnlineServices.OpenLine(MaxPlayers - 1);
                if (mine != turn) return false;
                line = place;
                lineCode = code;
                return true;
            }
            catch (Exception e)
            {
                string why = OnlineServices.Explain(e);
                if (mine == turn) Message = why == OnlineServices.NoGame ? OnlineServices.NoService : why;
                return false;
            }
            finally
            {
                if (mine == turn) Opening = false;
            }
        }

        public void CancelLine()
        {
            if (!Opening && line == null) return;
            turn++;
            Opening = false;
            line = null;
        }

        // Starts a direct game, or one through the line that OpenLineAsync has opened.
        public Task<bool> HostAsync()
        {
            if (!CanStart()) return Task.FromResult(false);
            turn++;
            Opening = false;
            var relay = line;
            line = null;
            Online = relay.HasValue;
            Array.Clear(slots, 0, slots.Length);
            assigned.Clear();
            // Forced: the transport's own -port and -ip command line arguments must not change this.
            if (relay.HasValue) transport.SetRelayServerData(relay.Value);
            else transport.SetConnectionData(true, Localhost, Port, ListenAddress);
            connected = leaving = false;
            Message = "";
            if (!manager.StartHost())
            {
                Message = "Could not start the host";
                State = Phase.Menu;
                Online = false;
                WaitForCrew = false;
                Save = null;
                return Task.FromResult(false);
            }
            JoinCode = relay.HasValue ? lineCode : LanAddress();
            State = Phase.Playing;
            if (dayManager) Instantiate(dayManager).Spawn();
            WaitForCrew = false;
            Save = null;
            return Task.FromResult(true);
        }

        // The join code is the host's IP address or the code of an internet game. Empty means this computer.
        public Task<bool> JoinAsync(string joinCode)
        {
            if (!CanStart()) return Task.FromResult(false);
            string address = string.IsNullOrWhiteSpace(joinCode) ? Localhost : joinCode.Trim();
            if (address.Equals("localhost", StringComparison.OrdinalIgnoreCase)) address = Localhost;
            if (LooksLikeCode(address)) return JoinByCode(address.ToUpperInvariant());
            if (!IPAddress.TryParse(address, out var parsed) || parsed.AddressFamily != AddressFamily.InterNetwork)
            {
                Message = "Invalid host address";
                return Task.FromResult(false);
            }
            transport.SetConnectionData(true, address, Port);
            var result = Call(false);
            if (!manager.StartClient()) Finish(Failed);
            return result;
        }

        // Six to twelve letters and digits. An address has dots, so the two are never mixed up.
        public static bool LooksLikeCode(string text)
        {
            if (text == null || text.Length < 6 || text.Length > 12) return false;
            foreach (char ch in text)
                if (!(ch >= '0' && ch <= '9' || ch >= 'A' && ch <= 'Z' || ch >= 'a' && ch <= 'z')) return false;
            return true;
        }

        private Task<bool> Call(bool online)
        {
            turn++;
            Opening = false;
            line = null;
            Online = online;
            connected = leaving = false;
            JoinCode = "";
            Message = "Connecting...";
            State = Phase.Connecting;
            joining = new TaskCompletionSource<bool>();
            return joining.Task;
        }

        private Task<bool> JoinByCode(string code)
        {
            if (DirectOnly)
            {
                Message = OnlineServices.NoService;
                return Task.FromResult(false);
            }
            var result = Call(true);
            JoinCode = code;
            Dial(code, turn);
            return result;
        }

        private async void Dial(string code, int mine)
        {
            try
            {
                var place = await OnlineServices.FindLine(code);
                if (mine != turn || !this) return;
                transport.SetRelayServerData(place);
                if (!manager.StartClient()) Finish(Failed);
            }
            catch (Exception e)
            {
                string why = OnlineServices.Explain(e);
                if (mine == turn && this) Finish(why);
            }
        }

        public void Leave()
        {
            if (Hosting && GameServices.Day is DayManager day) day.ServerSave();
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
            // A night takes seconds. Nobody appears in the middle of it, or of the cutscene.
            if (GameServices.Night is { Part: not NightPart.None })
            {
                response.Approved = false;
                response.Reason = Asleep;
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
            turn++;
            Opening = false;
            line = null;
            Online = false;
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

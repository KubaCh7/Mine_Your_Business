using System;
using System.Collections.Generic;
using MineYourBusiness.Player;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The working day, the train timetable and the lift: decided by the host, read by every machine.
    // The host spawns one from the prefab named on ConnectionManager. It is not placed in any scene, because Netcode's
    // scene management is off.
    //
    // A day: somebody orders the train at the platform terminal (Lobby) -> the train takes the whole crew to the cave
    // -> DayStarted, the shift clock runs (Expedition) -> the doors close, who is not aboard dies, the train goes
    // home -> Settlement in the lobby: the dead wake up in the crew quarters if anybody came home alive -> the crew
    // sleeps in the quarters, which raises DayEnded and starts the next day (DayManager.Night.cs). Until then the train
    // takes no order: one trip a day.
    //
    // The lobby and the cave are built at the same coordinates and a machine holds only one of them, so the crew
    // always travels together, the dead included (they watch the living).
    // The world on each machine plays its own train and lift from the state kept here (ITrain, ILift) and answers
    // through IWorldService. Numbers come from DaySettings.
    [DisallowMultipleComponent]
    public sealed partial class DayManager : NetworkBehaviour, IDayState, ITrain, ILift, INight, ICrewRoom
    {
        // For tests only: the host's shift length in seconds, in place of DaySettings.shiftSeconds.
        private const string ShiftArgument = "-shift";
        // The train rolls into the next place a moment after the host says so, so all machines see it start together.
        private const double Lead = .3;
        private const float LobbyDeathSeconds = 6f;   // on the floor of the lobby before the player comes back
        private const byte SlowLoad = 1, OtherCave = 2, WokeUp = 3, Missing = 4, TooPoor = 5;
        private const int MaxRefusalLines = 5;   // log lines about lift requests that were not taken, per game

        [SerializeField] private DaySettings settings;

        private struct Day : INetworkSerializeByMemcpy
        {
            public DayPhase Phase;
            public int Number, InQuota;
            public double ShiftEnd;     // server time at which the doors close in the cave, 0 outside a shift
            public float Shift;         // length of the running shift in seconds
            public bool CaveIn;         // the mine has come down behind the train (DayManager.CaveIn.cs)
        }

        private struct Rail : INetworkSerializeByMemcpy
        {
            public TrainStage Stage;
            public bool ToCave;
            public double Start;
            public int Cave, Seed;
        }

        private struct Freight : INetworkSerializeByMemcpy
        {
            public double Start;
            public int Way;
        }

        private struct Shaft : INetworkSerializeByMemcpy
        {
            public float From, Goal;
            public double Start;
        }

        private readonly NetworkVariable<Day> day = new(new Day { Phase = DayPhase.Lobby, Number = 1, InQuota = 1 });
        private readonly NetworkVariable<Rail> rail = new();
        private readonly NetworkVariable<Freight> freight = new();
        private readonly NetworkVariable<Shaft> shaft = new();
        private readonly NetworkVariable<FixedString64Bytes> gameId = new();
        private FixedString64Bytes namedId;
        private string gameName = "";

        // Host only: what each machine reported after building the place the train is heading for.
        private readonly Dictionary<ulong, int> ready = new();
        // Host only: the dead of the last trip who still have to wake up in the quarters.
        private readonly HashSet<ulong> fallen = new();
        // Host only: who died at the bottom of the lift and has not come back to life yet.
        private readonly HashSet<ulong> deep = new();
        private int refused;
        private float shift;
        private int warned;
        private bool running, lost, won;
        private int paidFilm;   // host: the cutscene of the quota that was just paid, 0 = none
        private float fallenAt = -1f;   // Time.time at which the lobby first had a dead player it must not wait with

        // ---------- IDayState ----------
        public DayPhase Phase => day.Value.Phase;
        public int DayNumber => day.Value.Number;
        public int DayInQuota => day.Value.InQuota;
        public string GameId
        {
            get
            {
                if (!IsSpawned) return "";
                // Asked for every frame.
                if (!gameId.Value.Equals(namedId)) gameName = (namedId = gameId.Value).ToString();
                return gameName;
            }
        }
        public int DaysPerQuota => settings.daysPerQuota;
        // Length of the shift that is running, or that ran last.
        public float ShiftSeconds => day.Value.Shift;

        // How urgent that many seconds before the doors close are: from the first warning on, and from the last one.
        public TermTone Hurry(float secondsLeft)
        {
            var times = settings.warningSeconds;
            if (times.Length == 0 || secondsLeft > times[0]) return TermTone.Normal;
            return secondsLeft <= times[times.Length - 1] ? TermTone.Bad : TermTone.Warn;
        }

        // Until the train's doors close: in the cave during the shift, in the lobby while it is boarding.
        public float SecondsLeft
        {
            get
            {
                if (!IsSpawned) return 0f;
                var r = rail.Value;
                if (r.Stage == TrainStage.Boarding) return Mathf.Max(0f, settings.boardingSeconds - (float)(Now - r.Start));
                if (r.Stage == TrainStage.Waiting && r.ToCave && day.Value.Phase == DayPhase.Expedition)
                    return Mathf.Max(0f, (float)(day.Value.ShiftEnd - Now));
                return 0f;
            }
        }

        // ---------- ITrain ----------
        public TrainStage Stage => rail.Value.Stage;
        public bool ToCave => rail.Value.ToCave;
        public double StageStart => rail.Value.Start;
        public double Now => NetworkManager ? NetworkManager.ServerTime.Time : 0d;
        public int CaveType => rail.Value.Cave;
        public int Seed => rail.Value.Seed;
        public float WaitSeconds => settings.trainWaitSeconds;
        public float BoardSeconds => settings.boardingSeconds;
        public double FreightStart => freight.Value.Start;
        public int FreightWay => freight.Value.Way;
        public bool CanOrder(int caveType) => OpensOn(caveType) > 0 && day.Value.Number >= OpensOn(caveType);

        // The caves open one after the other and stay open until a new game starts from day 1.
        public int OpensOn(int caveType)
        {
            int place = Array.IndexOf(settings.openCaves, caveType);
            return place < 0 ? 0 : AllCavesOpen ? 1 : 1 + place * settings.daysPerCave;
        }

        // ---------- the fare ----------
        // Cash is a thing. The one who orders pays with what they hold, then with the stacks around their feet, the
        // nearest first, because the menu of the terminal leaves no hand to hold a stack. What is too much stays in the
        // stack. One payment is one ride: nothing is left of it on the next day.
        private const float PayReach = 3.5f;   // metres from the feet. The terminal answers from 2.9 m.
        private readonly List<OreItem> purse = new();
        private int fare;                      // host: paid for a train that has not left yet. A save gives it back.

        public int FareTo(int caveType)
        {
            int place = Array.IndexOf(settings.openCaves, caveType);
            return AllCavesOpen || place < 0 || place >= settings.fares.Length ? 0 : Mathf.Max(0, settings.fares[place]);
        }

        public int CashAtHand => IsSpawned ? Purse(PlayerOf(NetworkManager.LocalClientId)) : 0;

        private int Purse(IPlayer payer)
        {
            purse.Clear();
            if (payer is not { IsAlive: true } || !payer.Body || !payer.Body.TryGetComponent<PlayerCarry>(out var hands)) return 0;
            var feet = payer.Body.position;
            int sum = 0;
            foreach (var thing in NetworkManager.SpawnManager.SpawnedObjectsList)
            {
                if (!thing.TryGetComponent<OreItem>(out var cash) || cash.Amount <= 0) continue;
                if (cash.IsCarried ? !InHand(hands, cash) : Vector3.Distance(cash.transform.position, feet) > PayReach) continue;
                purse.Add(cash);
                sum += cash.Amount;
            }
            return sum;
        }

        private static bool InHand(PlayerCarry hands, OreItem cash) => ReferenceEquals(hands.Right, cash) || ReferenceEquals(hands.Left, cash);

        // All or nothing.
        private bool ServerCharge(IPlayer payer, int dollars)
        {
            if (dollars <= 0) return true;
            if (Purse(payer) < dollars) return false;
            var feet = payer.Body.position;
            purse.Sort((a, b) => a.IsCarried != b.IsCarried ? (a.IsCarried ? -1 : 1) :
                Vector3.Distance(a.transform.position, feet).CompareTo(Vector3.Distance(b.transform.position, feet)));
            foreach (var cash in purse)
            {
                int part = Mathf.Min(dollars, cash.Amount);
                cash.ServerSpend(part);
                dollars -= part;
                if (dollars == 0) break;
            }
            return true;
        }

        // ---------- ILift ----------
        public float From => shaft.Value.From;
        public float Goal => shaft.Value.Goal;
        public double Start => shaft.Value.Start;

        // The crew stands in the lobby and no doors are about to close: a new player can still join.
        public bool CrewInLobby
        {
            get
            {
                var r = rail.Value;
                return r.Stage == TrainStage.Away || r.Stage == TrainStage.Coming || r.Stage == TrainStage.Waiting && !r.ToCave;
            }
        }

        // A line for the player from the host: a warning before the train leaves, or a problem with this machine's cave.
        public string Notice { get; private set; } = "";
        public bool NoticeBad { get; private set; }
        public float NoticeAt { get; private set; } = float.NegativeInfinity;   // Time.unscaledTime
        public float NoticeSeconds { get; private set; }

        public override void OnNetworkSpawn()
        {
            GameServices.Day = this;
            GameServices.Train = this;
            GameServices.Lift = this;
            GameServices.Night = this;
            GameServices.Room = this;
            SpawnTeam();
            if (!IsServer)
            {
                SendKey();
                return;
            }
            OpenSave();
            OpenRoom();
            shift = settings.shiftSeconds;
            string[] args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, ShiftArgument);
            if (at >= 0 && at + 1 < args.Length && float.TryParse(args[at + 1], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float seconds) && seconds > 0f)
            {
                shift = seconds;
                Debug.Log("DayManager: test shift of " + seconds.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " s");
            }
            GameEvents.RunFailed += OnRunFailed;
            GameEvents.RunWon += OnRunWon;
            GameEvents.QuotaFilmDue += OnQuotaFilmDue;
            GameEvents.PlayerDied += OnPlayerDied;
            if (TryGetComponent<LobbyFixtures>(out var fixtures)) fixtures.ServerSpawn();
        }

        public override void OnNetworkDespawn()
        {
            if (ReferenceEquals(GameServices.Day, this)) GameServices.Day = null;
            if (ReferenceEquals(GameServices.Train, this)) GameServices.Train = null;
            if (ReferenceEquals(GameServices.Lift, this)) GameServices.Lift = null;
            if (ReferenceEquals(GameServices.Night, this)) GameServices.Night = null;
            if (ReferenceEquals(GameServices.Room, this)) GameServices.Room = null;
            DespawnTeam();
            CloseSave();
            GameEvents.RunFailed -= OnRunFailed;
            GameEvents.RunWon -= OnRunWon;
            GameEvents.QuotaFilmDue -= OnQuotaFilmDue;
            GameEvents.PlayerDied -= OnPlayerDied;
        }

        // ---------- the timetable, host only ----------

        private void Update()
        {
            if (!IsSpawned) return;
            TickTeam();
            TickAdmin();
            if (!IsServer) return;
            // The first game starts as soon as everything in the lobby stands, so what the crew buys before its first
            // train is not wiped by the start of the game. The next one starts after the night of a GameOver.
            if (!running) StartRun();
            TickSave();
            TickTrolley();
            TickRoom();
            Awaken();
            TickNight();
            var r = rail.Value;
            float age = (float)(Now - r.Start);
            var world = GameServices.World;
            switch (r.Stage)
            {
                case TrainStage.Coming:
                    if (age < settings.trainWaitSeconds) break;
                    ServerSave(true);
                    Go(TrainStage.Boarding);
                    break;
                case TrainStage.Boarding:
                    if (age < settings.boardingSeconds) break;
                    // Nobody starts a shift dead.
                    if (!Everyone()) ReviveAll();
                    fare = 0;
                    SeatWatchers();
                    Go(TrainStage.Closing);
                    break;
                case TrainStage.Closing:
                    if (age < Seconds(world, TrainStage.Closing)) break;
                    // Leaving the cave: the doors are shut, who is outside stays behind.
                    if (!r.ToCave) LeaveBehind();
                    Go(TrainStage.Leaving);
                    break;
                case TrainStage.Leaving:
                    if (age < Seconds(world, TrainStage.Leaving)) break;
                    ready.Clear();
                    Go(TrainStage.Loading);
                    break;
                case TrainStage.Loading:
                    Loading(r, age);
                    break;
                case TrainStage.Arriving:
                    if (age >= Seconds(world, TrainStage.Arriving)) Arrived(r);
                    break;
                case TrainStage.Waiting:
                    if (r.ToCave && day.Value.Phase == DayPhase.Expedition) Shift();
                    break;
            }
        }

        private void StartRun()
        {
            running = true;
            fare = 0;
            // SaveLoss has counted the loss before the next game starts, so that one gets another name.
            gameId.Value = new FixedString64Bytes(save != null ? save.id + "-" + save.lost : Guid.NewGuid().ToString("N"));
            readyAt = Time.time + 3f;
            GameEvents.RaiseRunStarted();
        }

        private static float Seconds(IWorldService world, TrainStage stage) => world != null ? world.TrainSeconds(stage) : 0f;

        private void Go(TrainStage stage, double lead = 0d)
        {
            var r = rail.Value;
            r.Stage = stage;
            r.Start = Now + lead;
            rail.Value = r;
            if (stage == TrainStage.Closing) HornRpc();
        }

        public void Order(int caveType)
        {
            if (!IsSpawned) return;
            if (IsServer) ServerOrder(caveType, PlayerOf(NetworkManager.LocalClientId));
            else OrderRpc(caveType);
        }

        [Rpc(SendTo.Server)]
        private void OrderRpc(int caveType, RpcParams rpc = default) => ServerOrder(caveType, PlayerOf(rpc.Receive.SenderClientId));

        // team: the team menu may also go to a cave that opens on a later day, and rides for free.
        private void ServerOrder(int caveType, IPlayer payer, bool team = false)
        {
            var r = rail.Value;
            bool standing = r.Stage == TrainStage.Waiting && !r.ToCave;
            if (r.Stage != TrainStage.Away && !standing || !(team ? OpensOn(caveType) > 0 : CanOrder(caveType))) return;

            // One trip a day: the crew has to sleep first.
            if (night.Value.Part != NightPart.None || day.Value.Phase != DayPhase.Lobby)
            {
                if (SleepOnOrder) SleepThenOrder(caveType);
                return;
            }
            // Before the fare is taken: a save knows no train that is only ordered.
            ServerSave(true);
            // Last of all: from here on nothing can stop the train any more.
            int price = team ? 0 : FareTo(caveType);
            if (!ServerCharge(payer, price))
            {
                if (payer != null) TellRpc(TooPoor, RpcTarget.Single(payer.ClientId, RpcTargetUse.Temp));
                return;
            }
            if (price > 0) Debug.Log("DayManager: player " + payer.ClientId + " paid $" + price + " for a ride to cave " + caveType);
            fare = price;
            r.Cave = caveType;
            r.Seed = UnityEngine.Random.Range(1, 99999);
            r.ToCave = true;
            rail.Value = r;
            Go(standing ? TrainStage.Boarding : TrainStage.Coming);
        }

        public void CallFreight(int way)
        {
            if (!IsSpawned) return;
            if (IsServer) ServerFreight(way);
            else FreightRpc(way);
        }

        [Rpc(SendTo.Server)]
        private void FreightRpc(int way) => ServerFreight(way);

        // The rail has to be free: no passenger train at the platform, and the last freight train is through.
        private void ServerFreight(int way)
        {
            var stage = rail.Value.Stage;
            if (stage != TrainStage.Away && stage != TrainStage.Coming) return;
            var f = freight.Value;
            if (f.Way != 0 && Now < f.Start + settings.freightGapSeconds) return;
            // An ordered train is right behind, so the freight train goes ahead of it and never against it.
            if (stage == TrainStage.Coming) way = 1;
            freight.Value = new Freight { Start = Now + Lead, Way = way < 0 ? -1 : 1 };
        }

        public void WorldReady(int checksum)
        {
            if (!IsSpawned) return;
            if (IsServer) ServerReady(NetworkManager.LocalClientId, checksum);
            else ReadyRpc(checksum);
        }

        [Rpc(SendTo.Server)]
        private void ReadyRpc(int checksum, RpcParams rpc = default) => ServerReady(rpc.Receive.SenderClientId, checksum);

        private void ServerReady(ulong client, int checksum)
        {
            var r = rail.Value;
            bool late = r.Stage != TrainStage.Loading;
            ready[client] = checksum;
            // The train has already gone on without this machine. Its cave is still compared with the host's.
            if (late && r.ToCave && ready.TryGetValue(NetworkManager.LocalClientId, out int mine)) Compare(client, checksum, mine, r);
        }

        // Every machine builds the place the train is heading for and reports. The host's own world has to stand.
        // The others get loadTimeoutSeconds, then the train goes on without waiting for them.
        private void Loading(Rail r, float age)
        {
            ulong host = NetworkManager.LocalClientId;
            if (!ready.TryGetValue(host, out int mine)) return;
            if (mine < 0)
            {
                Debug.LogError("DayManager: the host could not build cave type " + r.Cave + " seed " + r.Seed + ". The trip is called off.");
                r.ToCave = false;
                rail.Value = r;
                Go(TrainStage.Away);
                return;
            }
            bool all = true;
            foreach (ulong id in NetworkManager.ConnectedClientsIds)
                if (!ready.ContainsKey(id)) all = false;
            if (!all && age < settings.loadTimeoutSeconds) return;

            foreach (ulong id in NetworkManager.ConnectedClientsIds)
            {
                if (id == host) continue;
                if (!ready.TryGetValue(id, out int theirs))
                {
                    Debug.LogWarning("DayManager: player " + id + " is still loading after " + age.ToString("0.0") +
                                     " s. The train goes on without waiting.");
                    TellRpc(SlowLoad, RpcTarget.Single(id, RpcTargetUse.Temp));
                }
                else if (r.ToCave) Compare(id, theirs, mine, r);
            }
            Go(TrainStage.Arriving, Lead);
        }

        private void Compare(ulong client, int theirs, int mine, Rail r)
        {
            if (theirs == mine || client == NetworkManager.LocalClientId) return;
            Debug.LogWarning("DayManager: player " + client + " built a different cave than the host (checksum " + theirs +
                             ", host " + mine + ", type " + r.Cave + ", seed " + r.Seed + "). The game goes on.");
            TellRpc(OtherCave, RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        private void Arrived(Rail r)
        {
            Go(TrainStage.Waiting);
            var d = day.Value;
            if (r.ToCave)
            {
                d.Phase = DayPhase.Expedition;
                d.ShiftEnd = Now + shift;
                d.Shift = shift;
                d.CaveIn = false;
                day.Value = d;
                warned = 0;
                leverEnd.Value = 0d;
                GameEvents.RaiseDayStarted(Info(d));
                return;
            }
            d.Phase = DayPhase.Settlement;
            d.ShiftEnd = 0d;
            d.CaveIn = false;
            day.Value = d;
            // Somebody came home, so the dead wake up in the quarters (Awaken). With nobody alive the crew starts over
            // on the square.
            if (!AnyoneAlive())
            {
                ReviveAll();
                return;
            }
            foreach (var player in PlayerRegistry.All)
                if (!player.IsAlive) fallen.Add(player.ClientId);
        }

        // The shift clock. The train does not leave before it runs out, unless nobody is left alive or the whole living
        // crew is aboard and has pulled the lever (DayManager.Lever.cs).
        private void Shift()
        {
            var d = day.Value;
            double left = d.ShiftEnd - Now;
            bool nobody = !AnyoneAlive();
            if (left > 0d && !nobody && !LeverDue())
            {
                // The countdown of the lever is on. A warning that falls due now comes after it, if the train stays.
                if (leverEnd.Value > 0d) return;
                // Warnings, longest first. Each is given once.
                var times = settings.warningSeconds;
                for (int i = warned; i < times.Length; i++)
                {
                    if (left > times[i]) break;
                    warned = i + 1;
                    // A shift shorter than a warning skips that warning.
                    if (shift > times[i]) WarnRpc(Mathf.RoundToInt(Mathf.Min(times[i], (float)left)));
                }
                return;
            }
            d.CaveIn = ComesDown(left);
            if (left > 0d) d.ShiftEnd = Now;
            day.Value = d;
            if (d.CaveIn) CaveInRpc();
            leverEnd.Value = 0d;
            SeatWatchers();
            var r = rail.Value;
            r.ToCave = false;
            rail.Value = r;
            Go(TrainStage.Closing);
        }

        private void LeaveBehind()
        {
            var players = new List<IPlayer>(PlayerRegistry.All);
            foreach (var player in players)
                if (player.IsAlive && !Aboard(player)) player.ServerKill(DeathCause.LeftBehind);
        }

        // The owner of each player says which moving floor it stands on (PlatformRider).
        // An admin who watches somebody never misses the train (SeatWatchers), so nobody waits for one.
        private static bool Aboard(IPlayer player) => TeamPerks.Watching(player.ClientId) || InCarriage(player);

        private static bool InCarriage(IPlayer player) =>
            player.Body && player.Body.TryGetComponent<PlatformRider>(out var rider) && rider.Platform == Platforms.Train;

        private static bool AnyoneAlive()
        {
            foreach (var player in PlayerRegistry.All)
                if (player.IsAlive) return true;
            return false;
        }

        private static bool Everyone()
        {
            foreach (var player in PlayerRegistry.All)
                if (!player.IsAlive) return false;
            return true;
        }

        // Nobody stays dead in the lobby. The dead of a trip wake up in the quarters as soon as their own machine has
        // built the lobby. Whoever dies in the lobby itself comes back after a moment.
        private void Awaken()
        {
            bool home = CrewInLobby || rail.Value.Stage == TrainStage.Boarding;
            if (home && fallen.Count > 0) WakeFallen();
            if (!home || fallen.Count > 0 || Everyone())
            {
                fallenAt = -1f;
                return;
            }
            if (fallenAt < 0f) fallenAt = Time.time;
            if (Time.time - fallenAt < LobbyDeathSeconds) return;
            fallenAt = -1f;
            ReviveAll();
        }

        private void WakeFallen()
        {
            var players = new List<IPlayer>(PlayerRegistry.All);
            // Who has left the game, or lives again already, is not waited for.
            fallen.RemoveWhere(id => !players.Exists(p => p.ClientId == id && !p.IsAlive));
            var world = GameServices.World;
            var connection = GameServices.Connection as ConnectionManager;
            if (world == null || !connection) return;
            foreach (var player in players)
            {
                // The cave stands at the same coordinates as the lobby. A machine that still shows it would drop its
                // player into the rock.
                if (!fallen.Contains(player.ClientId) || !ready.ContainsKey(player.ClientId)) continue;
                fallen.Remove(player.ClientId);
                // As many quarters are open as there are players, so they are given out by the order of the places.
                int slot = connection.SlotOf(player.ClientId), room = 0;
                foreach (var other in players)
                    if (connection.SlotOf(other.ClientId) < slot) room++;
                world.GetQuarters(room, out var position, out float yaw);
                Revive(player, position, yaw);
                TellRpc(WokeUp, RpcTarget.Single(player.ClientId, RpcTargetUse.Temp));
                Debug.Log("DayManager: player " + player.ClientId + " wakes up in quarter " + room);
            }
        }

        private void EndDay()
        {
            var d = day.Value;
            // On the last day of a quota the quota manager answers at once with QuotaMet or RunFailed.
            GameEvents.RaiseDayEnded(Info(d));
            ReviveAll();
            if (lost)
            {
                d.Phase = DayPhase.GameOver;
                day.Value = d;
                return;
            }
            d.Phase = DayPhase.Lobby;
            d.Number++;
            d.InQuota = d.InQuota >= settings.daysPerQuota ? 1 : d.InQuota + 1;
            d.ShiftEnd = 0d;
            day.Value = d;
        }

        // Everybody who is dead stands on a lobby place of the square again.
        private void ReviveAll()
        {
            fallen.Clear();
            var connection = GameServices.Connection as ConnectionManager;
            var world = GameServices.World;
            var players = new List<IPlayer>(PlayerRegistry.All);
            foreach (var player in players)
            {
                if (player.IsAlive) continue;
                var position = player.Body ? player.Body.position : Vector3.zero;
                float yaw = 0f;
                if (world != null && connection)
                {
                    int slot = connection.SlotOf(player.ClientId);
                    // The crew is at the boss with the platform: who died there stays with it.
                    if (deep.Contains(player.ClientId) && CrewBelow()) world.GetRoomSpawn(slot, out position, out yaw);
                    else world.GetLobbySpawn(slot, out position, out yaw);
                }
                Revive(player, position, yaw);
            }
            deep.Clear();
        }

        // In the lobby, with the lift at the bottom or on its way there, and somebody alive down there.
        private const float Deep = -9f;
        private bool CrewBelow()
        {
            if (!CrewInLobby || night.Value.Part != NightPart.None || shaft.Value.Goal > Deep) return false;
            foreach (var player in PlayerRegistry.All)
                if (player.IsAlive && player.Body && player.Body.position.y < Deep) return true;
            return false;
        }

        private static void Revive(IPlayer player, Vector3 position, float yaw)
        {
            player.ServerRevive(position);
            player.ServerTeleport(position, Quaternion.Euler(0f, yaw, 0f));
        }

        private DayInfo Info(Day d) => new DayInfo
        {
            DayNumber = d.Number, DayInQuota = d.InQuota, IsQuotaDay = d.InQuota >= settings.daysPerQuota
        };

        // The quota manager answers DayEnded with this (EndDay). Should it ever come at another time, the crew does not
        // survive its next night.
        private void OnRunFailed(QuotaResultInfo result)
        {
            lost = true;
            SaveLoss();
        }

        // Comes with DayEnded too. The night is longer by the cutscene, nothing else changes.
        private void OnRunWon() => won = true;
        private void OnQuotaFilmDue(int quota) => paidFilm = quota;

        // Nothing to do at once: the shift clock sees every frame whether anybody is still alive.
        private void OnPlayerDied(PlayerDiedInfo info)
        {
            if (CrewInLobby && info.Position.y < Deep) deep.Add(info.ClientId);
            else deep.Remove(info.ClientId);
            Debug.Log("DayManager: player " + info.ClientId + " died (" + info.Cause + ") on day " + day.Value.Number);
        }

        // ---------- lines and sounds for every machine ----------

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void WarnRpc(int seconds)
        {
            Say("TRAIN LEAVES IN " + seconds + " S" + (seconds <= CaveInWarning ? ". THE MINE IS CAVING IN" : ""), false);
            Horn();
        }

        // The doors start to close, in the lobby and in the cave.
        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void HornRpc() => Horn();

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void TellRpc(byte line, RpcParams target)
        {
            if (line == WokeUp) Say("THE CREW MADE IT HOME. YOU LIVE", false);
            else if (line == Missing) Say("SOMEBODY IS OUTSIDE. THE TRAIN WAITS", true);
            else if (line == TooPoor) Say("NOT ENOUGH CASH FOR THE TRAIN", true);
            else Say(line == SlowLoad ? "SLOW LOADING. THE TRAIN DID NOT WAIT" : "YOUR CAVE DIFFERS FROM THE HOST'S", true);
        }

        private void Say(string line, bool bad, float seconds = 6f)
        {
            NoticeSeconds = seconds;
            Notice = line;
            NoticeBad = bad;
            NoticeAt = Time.unscaledTime;
        }

        private static void Horn()
        {
            var train = Platforms.Get(Platforms.Train);
            LocalSounds.Play(SoundId.TrainHorn, train ? train.position : Vector3.zero);
        }

        // ---------- the lift ----------

        public void Send(float goal)
        {
            if (!IsSpawned) return;
            if (IsServer) ServerSend(goal, false);
            else SendRpc(goal);
        }

        public void Force(float goal)
        {
            if (IsSpawned && IsServer) ServerSend(goal, true);
        }

        [Rpc(SendTo.Server)]
        private void SendRpc(float goal, RpcParams rpc = default)
        {
            float asked = goal;
            if (Stop(GameServices.World, ref goal)) ServerSend(goal, false);
            else if (refused++ < MaxRefusalLines)
                Debug.LogWarning("DayManager: player " + rpc.Receive.SenderClientId + " asked the lift for level " +
                                 asked.ToString(System.Globalization.CultureInfo.InvariantCulture) + ", which is not a stop of the shaft. Ignored.");
        }

        // Any machine may ask for a ride, so the number can be anything. Only a level the world's shaft really stops at
        // is taken, and it is taken as the world's own number.
        private static bool Stop(IWorldService world, ref float goal)
        {
            if (world == null || float.IsNaN(goal) || float.IsInfinity(goal)) return false;
            var stops = world.LiftStops;
            for (int i = 0; i < stops.Count; i++)
                if (Mathf.Abs(stops[i] - goal) < .01f)
                {
                    goal = stops[i];
                    return true;
                }
            return false;
        }

        private void ServerSend(float goal, bool force)
        {
            var s = shaft.Value;
            var world = GameServices.World;
            if (!Stop(world, ref goal)) return;
            float level = world != null ? world.LiftLevel : s.Goal;
            bool moving = Mathf.Abs(level - s.Goal) > .01f;
            if (moving && !force || Mathf.Abs(goal - level) < .01f && !moving) return;
            shaft.Value = new Shaft { From = level, Goal = goal, Start = Now };
        }
    }
}

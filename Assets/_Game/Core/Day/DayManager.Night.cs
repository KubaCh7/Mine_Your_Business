using System.Collections.Generic;
using MineYourBusiness.Economy;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The night: how a day ends (INight).
    //
    // Settlement: everybody may lie down in a bed of the crew quarters and get up again. Once the whole crew lies, or
    // DaySettings.sleepWaitSeconds after half of it does, the night falls and whoever is still up is put into a free bed.
    // Behind closed eyes DayEnded goes out. The quota was not paid: Loss, the cutscene, then a new game. Otherwise it is
    // the next morning, after the last quota with the cutscene of the winners before it (Win), after the first one with
    // a short one about the boss (Paid, another one after each of the first four quotas). Either way everybody wakes up in bed and stands beside it a moment later.
    //
    // While a quota is due no bed takes anybody. The crew settles with the boss first: enough, and it may sleep; too
    // little (ServerShort), and the boss looks at it (Short). Then the crew is in bed behind a black screen and Loss runs.
    public sealed partial class DayManager
    {
        private const float Fall = 4.5f, Rise = 3.2f, BedReach = 4f;
        private const float QuickNight = .5f, QuickLoss = 3f;   // with SleepOnOrder

        // For tests about something else: an order after the trip sends the whole crew through a short night, and the
        // train comes when it is over. Never set in the game.
        public static bool SleepOnOrder { get; set; }

        // For tests that ride to any cave on day 1, and for free. Set on every machine, because each one asks for itself.
        public static bool AllCavesOpen { get; set; }

        private struct Rest : INetworkSerializeByMemcpy
        {
            public NightPart Part;
            public byte Film;         // Paid: the quota whose cutscene runs, 1 to 4
            public double Start;      // server time at which Part began
            public double Due;        // server time at which the others are put to bed, 0 while nobody waits
            public ulong Bed0, Bed1, Bed2, Bed3;   // who lies there, as client id + 1, 0 = empty

            public ulong this[int room]
            {
                get => room switch { 0 => Bed0, 1 => Bed1, 2 => Bed2, _ => Bed3 };
                set
                {
                    if (room == 0) Bed0 = value;
                    else if (room == 1) Bed1 = value;
                    else if (room == 2) Bed2 = value;
                    else Bed3 = value;
                }
            }
        }

        private const int Beds = 4;
        private readonly NetworkVariable<Rest> night = new();
        private int orderAfter = -1;   // host, SleepOnOrder: the cave of the order that waits for the morning

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetNight() => SleepOnOrder = AllCavesOpen = false;

        // ---------- INight ----------
        public NightPart Part => night.Value.Part;
        public float PartAge => IsSpawned && Part != NightPart.None ? Mathf.Max(0f, (float)(Now - night.Value.Start)) : 0f;
        public bool Tired => IsSpawned && Part == NightPart.None && day.Value.Phase == DayPhase.Settlement;
        public float FallSeconds => SleepOnOrder ? QuickNight : Fall;
        public float LossSeconds => SleepOnOrder ? QuickLoss : Part == NightPart.Win ? settings.winSeconds : Part == NightPart.Paid ? PaidSeconds(PaidFilm) : Part == NightPart.Short ? settings.shortSeconds : settings.lossSeconds;
        public int PaidFilm => night.Value.Film;
        /// How long the cutscene after this quota lasts.
        public float PaidSeconds(int film) => settings.paidSeconds[Mathf.Clamp(film, 1, settings.paidSeconds.Length) - 1];
        public float LossAge => Part is NightPart.Loss or NightPart.Win or NightPart.Paid or NightPart.Short ? PartAge : 0f;
        public float Countdown => Tired && night.Value.Due > 0d ? Mathf.Max(0f, (float)(night.Value.Due - Now)) : -1f;

        public int InBed
        {
            get
            {
                var rest = night.Value;
                int count = 0;
                for (int i = 0; i < Beds; i++)
                    if (rest[i] != 0) count++;
                return count;
            }
        }

        public int BedOf(ulong clientId) => BedIn(night.Value, clientId);

        private static int BedIn(Rest rest, ulong clientId)
        {
            for (int i = 0; i < Beds; i++)
                if (rest[i] == clientId + 1) return i;
            return -1;
        }

        public void LieDown(int room)
        {
            if (IsSpawned) LieDownRpc(room);
        }

        public void GetUp()
        {
            if (IsSpawned) GetUpRpc();
        }

        // ---------- the host ----------

        [Rpc(SendTo.Server)]
        private void LieDownRpc(int room, RpcParams rpc = default)
        {
            var world = GameServices.World;
            var player = PlayerOf(rpc.Receive.SenderClientId);
            if (!Tired || MustSettle || room < 0 || room >= Beds || world == null || player == null || !player.IsAlive || !player.Body) return;
            var rest = night.Value;
            world.GetBed(room, out var bed, out _);
            if (rest[room] != 0 || BedIn(rest, player.ClientId) >= 0 || Vector3.Distance(player.Body.position, bed) > BedReach) return;
            PutToBed(ref rest, player, room);
            night.Value = rest;
        }

        [Rpc(SendTo.Server)]
        private void GetUpRpc(RpcParams rpc = default)
        {
            // Once the eyes close nobody gets up.
            if (!Tired) return;
            var rest = night.Value;
            int room = BedIn(rest, rpc.Receive.SenderClientId);
            if (room < 0) return;
            rest[room] = 0;
            night.Value = rest;
        }

        private static IPlayer PlayerOf(ulong clientId)
        {
            foreach (var player in PlayerRegistry.All)
                if (player.ClientId == clientId) return player;
            return null;
        }

        // Whatever the hands hold stays where the player stood, except money. The slots are kept.
        private static void PutToBed(ref Rest rest, IPlayer player, int room)
        {
            if (player.Body && player.Body.TryGetComponent<PlayerCarry>(out var carry)) carry.ServerReleaseCargo(keepCash: true);
            rest[room] = player.ClientId + 1;
        }

        private void TickNight()
        {
            var rest = night.Value;
            switch (rest.Part)
            {
                case NightPart.None:
                    Bedtime(rest);
                    break;
                case NightPart.Falling:
                    if (PartAge < FallSeconds) break;
                    won = false;
                    paidFilm = 0;
                    EndDay();
                    Go(won ? NightPart.Win : paidFilm > 0 && !SleepOnOrder ? NightPart.Paid : NightPart.Rising, NightPart.Loss, day.Value.Phase == DayPhase.GameOver);
                    break;
                case NightPart.Short:
                    if (PartAge < LossSeconds) break;
                    ReviveAll();
                    night.Value = Asleep(rest);
                    Go(NightPart.Loss);
                    break;
                case NightPart.Win:
                case NightPart.Paid:
                    if (PartAge >= LossSeconds) Go(NightPart.Rising);
                    break;
                case NightPart.Loss:
                    if (PartAge < LossSeconds) break;
                    // A new game from zero. Everything of the old one is cleared away while the screens are black.
                    lost = false;
                    orderAfter = -1;
                    day.Value = new Day { Phase = DayPhase.Lobby, Number = 1, InQuota = 1 };
                    StartRun();
                    Go(NightPart.Rising);
                    break;
                case NightPart.Rising:
                    if (PartAge < (SleepOnOrder ? QuickNight : Rise)) break;
                    night.Value = default;
                    if (orderAfter < 0) break;
                    int cave = orderAfter;
                    orderAfter = -1;
                    ServerOrder(cave, null);
                    break;
            }
        }

        private void Go(NightPart part, NightPart instead = NightPart.None, bool other = false)
        {
            var rest = night.Value;
            rest.Part = other ? instead : part;
            rest.Film = rest.Part == NightPart.Paid ? (byte)paidFilm : (byte)0;
            rest.Start = Now;
            rest.Due = 0d;
            night.Value = rest;
        }

        // Is the crew asleep, and how long is it worth waiting for the others.
        private void Bedtime(Rest rest)
        {
            var before = rest;
            int crew = PlayerRegistry.All.Count, lying = 0;
            for (int i = 0; i < Beds; i++)
            {
                if (rest[i] == 0) continue;
                // Who left the game, or died, does not lie there any more.
                if (!Tired || PlayerOf(rest[i] - 1) is not { IsAlive: true }) rest[i] = 0;
                else lying++;
            }
            bool all = lying > 0 && lying == crew;
            bool wait = lying > 0 && lying * 2 >= crew && !all;
            if (!wait) rest.Due = 0d;
            else if (rest.Due <= 0d) rest.Due = Now + settings.sleepWaitSeconds;
            // The dead come back by themselves (Awaken). The night waits for that.
            bool falls = (all || wait && Now >= rest.Due) && Everyone();
            if (falls) rest = Asleep(rest);
            if (!Same(before, rest)) night.Value = rest;
        }

        private static bool Same(Rest a, Rest b) => a.Part == b.Part && a.Start == b.Start && a.Due == b.Due &&
            a.Bed0 == b.Bed0 && a.Bed1 == b.Bed1 && a.Bed2 == b.Bed2 && a.Bed3 == b.Bed3;

        // The quota is due: first the boss, then the bed.
        private static bool MustSettle => !QuotaManager.Off && GameServices.Quota is { Open: true };

        // Host: the crew settled with the boss and it was not enough. The day ends here and the game is lost, also for the
        // save, before anybody sees the film.
        internal void ServerShort()
        {
            if (!Tired) return;
            EndDay();
            if (lost) Go(NightPart.Short);
        }

        // Everybody who is still up gets a free bed, the own quarter first.
        private Rest Asleep(Rest rest)
        {
            var connection = GameServices.Connection as ConnectionManager;
            var players = new List<IPlayer>(PlayerRegistry.All);
            foreach (var player in players)
            {
                if (BedIn(rest, player.ClientId) >= 0) continue;
                int room = 0;
                if (connection)
                    foreach (var other in players)
                        if (connection.SlotOf(other.ClientId) < connection.SlotOf(player.ClientId)) room++;
                for (int i = 0; i < Beds && (room >= Beds || rest[room] != 0); i++) room = i;
                if (rest[room] != 0) continue;
                PutToBed(ref rest, player, room);
            }
            rest.Part = NightPart.Falling;
            rest.Start = Now;
            rest.Due = 0d;
            Debug.Log("DayManager: the night after day " + day.Value.Number + " falls, " + players.Count + " player(s) in bed");
            return rest;
        }

        // For tests: the crew sleeps now, wherever it is. The host calls this during the settlement.
        internal void ServerSleepNow() => SleepThenOrder(-1);

        // It goes past the beds, so a quota that is due is lost in this night, without the boss.
        private void SleepThenOrder(int caveType)
        {
            if (!Tired) return;
            orderAfter = caveType;
            ReviveAll();
            night.Value = Asleep(night.Value);
        }
    }
}

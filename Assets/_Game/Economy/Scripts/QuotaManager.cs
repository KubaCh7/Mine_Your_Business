using System;
using System.Collections.Generic;
using MineYourBusiness.Core;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Economy
{
    // The quota: what the crew owes the boss after every three trips. The host counts, everybody reads (IQuotaState).
    //
    // The ore the crew brings home stays in the lobby and Stash is its value right now. After the last trip the intake
    // in the boss's room opens and takes every ore that is let go of over it. Once enough is in, somebody pays with
    // Settle: the rest comes out of the pipe over the lift as stacks of cash, and the next quota starts with the next
    // train. Until then nobody can sleep. A crew that has not got enough hands over what there is (HandOver), and that
    // ends the game (RunFailed). A new game clears the lobby.
    //
    // The room, the intake, the pipe and the screen on the square are the world's (IWorldService, QuotaBoard).
    // Sits on the DayManager prefab. "-noquota" on the host's command line never asks for a payment, for tests.
    [RequireComponent(typeof(DayManager))]
    public sealed class QuotaManager : NetworkBehaviour, IQuotaState
    {
        private const string OffArgument = "-noquota";
        private const float LookEvery = .25f;

        // Tests that ride for days without ore switch this on before the host starts.
        public static bool Off { get; set; }

        [SerializeField] private QuotaSettings settings;
        [SerializeField] private OreItem cashPrefab;

        private struct Bill : INetworkSerializeByMemcpy
        {
            public int Round, Target, Earned, Stash, Change;
            public bool Paid;
        }

        private readonly NetworkVariable<Bill> bill = new();
        private readonly Queue<int> stacks = new();
        private readonly List<ICargo> ores = new();
        private readonly List<NetworkObject> leftovers = new();
        private DayManager day;
        private float lookAt, nextStack;

        public OreItem CashPrefab => cashPrefab;
        internal QuotaSettings Settings => settings;   // for tests
        internal int FirstTarget => settings.TargetOf(0);
        public int Round => bill.Value.Round;
        public int Target => bill.Value.Target;
        public int Earned => bill.Value.Earned;
        public int Stash => bill.Value.Stash;
        public int Change => bill.Value.Change;
        public bool Paid => bill.Value.Paid;
        public bool Open => IsSpawned && !Paid && day.Phase == DayPhase.Settlement && day.DayInQuota >= day.DaysPerQuota;

        public int DaysLeft
        {
            get
            {
                if (!IsSpawned || Paid) return day.DaysPerQuota;
                bool today = day.Phase == DayPhase.Lobby || day.Phase == DayPhase.Expedition;
                return Mathf.Max(0, day.DaysPerQuota - day.DayInQuota + (today ? 1 : 0));
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Off = Array.IndexOf(Environment.GetCommandLineArgs(), OffArgument) >= 0;

        private void Awake() => day = GetComponent<DayManager>();

        public override void OnNetworkSpawn()
        {
            GameServices.Quota = this;
            if (!IsServer) return;
            stacks.Clear();
            bill.Value = new Bill { Target = settings.TargetOf(0) };
            GameEvents.RunStarted += NewRun;
            GameEvents.DayEnded += EndDay;
        }

        public override void OnNetworkDespawn()
        {
            if (ReferenceEquals(GameServices.Quota, this)) GameServices.Quota = null;
            GameEvents.RunStarted -= NewRun;
            GameEvents.DayEnded -= EndDay;
        }

        // ---------- the rules, host only ----------

        // Everything the last crew owned is gone: ore and cash. The shop and the rack look after themselves.
        private void NewRun()
        {
            stacks.Clear();
            bill.Value = new Bill { Target = settings.TargetOf(0) };
            if (Off) return;
            leftovers.Clear();
            foreach (var thing in NetworkManager.SpawnManager.SpawnedObjectsList)
                if (thing.TryGetComponent<ICargo>(out _)) leftovers.Add(thing);
            foreach (var thing in leftovers) thing.Despawn();
            leftovers.Clear();
        }

        // Host: for the saved game, and out of it.
        internal void ServerTake(SaveGame game)
        {
            var b = bill.Value;
            game.round = b.Round;
            game.target = b.Target;
            game.earned = b.Earned;
            game.change = b.Change;
            game.paid = b.Paid;
            game.daysLeft = DaysLeft;
        }

        internal void ServerRestore(SaveGame game)
        {
            bill.Value = new Bill
            {
                Round = game.round, Target = settings.TargetOf(game.round), Earned = Mathf.Max(0, game.earned), Change = Mathf.Max(0, game.change), Paid = game.paid
            };
            // What has not come out of the pipe yet.
            stacks.Clear();
            for (int change = game.change; change > 0; change -= settings.stack) stacks.Enqueue(Mathf.Min(change, settings.stack));
        }

        // The day is over: the crew slept, or it handed over too little. DayManager waits for the answer to this very event.
        private void EndDay(DayInfo info)
        {
            if (!info.IsQuotaDay) return;
            var b = bill.Value;
            if (b.Paid)
            {
                b.Paid = false;
                bill.Value = b;
                // Round already counts the one that was just paid.
                if (b.Round == settings.winAfter) GameEvents.RaiseRunWon();
                // The fourth one says that one quota is left, so it only fits a game that is won with the fifth.
                else if (b.Round is >= 1 and <= 3 || b.Round == 4 && settings.winAfter == 5) GameEvents.RaiseQuotaFilmDue(b.Round);
            }
            else if (!Off) GameEvents.RaiseRunFailed(new QuotaResultInfo { Earned = b.Earned, Target = b.Target });
        }

        private void Update()
        {
            if (!IsSpawned || !IsServer) return;
            // In the cave and on the way there the lobby does not exist. What lies in it keeps its value.
            if (!day.CrewInLobby || GameServices.World is not { Ready: true, CaveReady: false }) return;
            if (Time.time >= lookAt)
            {
                lookAt = Time.time + LookEvery;
                Look();
            }
            PayOut();
        }

        // Adds up the ore in the lobby. The intake takes what lies in its reach.
        private void Look()
        {
            var world = GameServices.World;
            var b = bill.Value;
            bool open = Open;
            b.Stash = 0;
            ores.Clear();
            foreach (var thing in NetworkManager.SpawnManager.SpawnedObjectsList)
            {
                if (!thing.TryGetComponent<ICargo>(out var ore) || ore.Value <= 0) continue;
                // The intake takes ore, not the cart it lies in.
                if (open && !ore.IsCarried && ore is OreItem && world.InIntake(thing.transform.position)) ores.Add(ore);
                else b.Stash += ore.Value;
            }
            foreach (var ore in ores)
            {
                b.Earned += ore.Value;
                var info = new OreDeliveredInfo { OreTypeId = ore.OreTypeId, Value = ore.Value, ClientId = ore.LastCarrierId };
                ore.ServerConsume();
                TakenRpc(info.Value);
                GameEvents.RaiseOreDelivered(info);
            }
            if (!b.Equals(bill.Value)) bill.Value = b;
        }

        public void Settle()
        {
            if (IsSpawned) SettleRpc();
        }

        [Rpc(SendTo.Server)]
        private void SettleRpc(RpcParams rpc = default)
        {
            var b = bill.Value;
            var world = GameServices.World;
            if (!Open || b.Earned < b.Target || world == null || !Near(rpc.Receive.SenderClientId, world.Intake)) return;
            Pay(b);
        }

        public void HandOver()
        {
            if (IsSpawned) HandOverRpc();
        }

        [Rpc(SendTo.Server)]
        private void HandOverRpc(RpcParams rpc = default)
        {
            var world = GameServices.World;
            if (Off || !Open || world == null || !Near(rpc.Receive.SenderClientId, world.Intake)) return;
            // An ore may have dropped in since the last look.
            Look();
            var b = bill.Value;
            if (b.Earned >= b.Target) Pay(b);
            else day.ServerShort();
        }

        // For the team menu, host only: the boss forgets this quota, on any day. Ore that was already handed in counts as
        // usual, so what lies above the quota comes out of the pipe. False when it is paid already.
        public bool ServerForgive()
        {
            var b = bill.Value;
            if (!IsSpawned || !IsServer || b.Paid) return false;
            b.Earned = Mathf.Max(b.Earned, b.Target);
            Pay(b);
            return true;
        }

        // For the admin, host only: the quota of another day, with nothing handed in. Cash that is still in the pipe stays.
        internal void ServerSetRound(int round)
        {
            if (!IsSpawned || !IsServer) return;
            var b = bill.Value;
            b.Round = Mathf.Max(0, round);
            b.Target = settings.TargetOf(b.Round);
            b.Earned = 0;
            b.Paid = false;
            bill.Value = b;
        }

        private void Pay(Bill b)
        {
            var result = new QuotaResultInfo { Earned = b.Earned, Target = b.Target };
            int change = b.Earned - b.Target;
            b.Change += change;
            for (; change > 0; change -= settings.stack) stacks.Enqueue(Mathf.Min(change, settings.stack));
            b.Round++;
            b.Target = settings.TargetOf(b.Round);
            b.Earned = 0;
            b.Paid = true;
            bill.Value = b;
            nextStack = Time.time + 1.5f;
            Debug.Log("QuotaManager: quota " + b.Round + " paid, $" + result.Earned + " of $" + result.Target);
            GameEvents.RaiseQuotaMet(result);
        }

        private bool Near(ulong clientId, Vector3 point)
        {
            foreach (var player in PlayerRegistry.All)
                if (player.ClientId == clientId)
                    return player.IsAlive && player.Body && Vector3.Distance(player.Body.position, point) < settings.reach;
            return false;
        }

        // The pipe waits until the platform stands still at the bottom, so nothing falls into an empty shaft.
        private void PayOut()
        {
            if (stacks.Count == 0 || Time.time < nextStack) return;
            var world = GameServices.World;
            float bottom = world.LiftStops[world.LiftStops.Count - 1];
            if (Mathf.Abs(world.LiftLevel - bottom) > .02f || Mathf.Abs(day.Goal - bottom) > .02f) return;
            nextStack = Time.time + settings.secondsPerStack;
            int amount = stacks.Dequeue();
            world.GetCashPipe(out var mouth, out var velocity);
            var stack = Instantiate(cashPrefab, mouth, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));
            stack.ServerSetupCash(amount);
            stack.NetworkObject.Spawn(true);
            stack.Throw(velocity + new Vector3(UnityEngine.Random.Range(-.9f, .9f), 0f, UnityEngine.Random.Range(-.7f, .7f)));
            var b = bill.Value;
            b.Change = Mathf.Max(0, b.Change - amount);
            bill.Value = b;
        }

        // ---------- what everybody sees and hears ----------

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void TakenRpc(int value)
        {
            var world = GameServices.World;
            if (world == null) return;
            LocalSounds.Play(SoundId.OreDelivered, world.Intake);
            OrePopup.Show(world.Intake + Vector3.up * .5f, "+$" + value, GameFont.Green, 1.2f);
        }
    }
}

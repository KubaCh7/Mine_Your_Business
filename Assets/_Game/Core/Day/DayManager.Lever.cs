using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The lever in the train: the crew goes home before the shift is over.
    //
    // Nobody can leave a friend behind with it. The host takes the lever only from a living player in the train, and only
    // while every living player is in there. The train then counts down DaySettings.leverSeconds. Somebody steps out, or
    // the lever is pulled again: the train waits and the shift goes on as if nothing had happened. The dead do not count.
    //
    // The shift clock (SecondsLeft) is not touched before the doors close, because monsters and cave events go by it.
    // The ride home is the usual one (Shift, Closing, Arrived).
    public sealed partial class DayManager
    {
        private const double LeverPause = 1d;   // one pull a second, so a double press does not take the first one back

        private readonly NetworkVariable<double> leverEnd = new();   // server time at which the doors close, 0 = not pulled
        private double leverAgain;   // host only

        // ---------- ITrain ----------
        public float LeverSeconds => settings.leverSeconds;

        public float LeverLeft
        {
            get
            {
                var r = rail.Value;
                if (!IsSpawned || leverEnd.Value <= 0d || r.Stage != TrainStage.Waiting || !r.ToCave) return -1f;
                return Mathf.Max(0f, (float)(leverEnd.Value - Now));
            }
        }

        public int Outside
        {
            get
            {
                int count = 0;
                IReadOnlyList<IPlayer> players = PlayerRegistry.All;
                for (int i = 0; i < players.Count; i++)
                    if (players[i].IsAlive && !Aboard(players[i])) count++;
                return count;
            }
        }

        public void PullLever()
        {
            if (!IsSpawned) return;
            if (IsServer) ServerLever(NetworkManager.LocalClientId);
            else LeverRpc();
        }

        [Rpc(SendTo.Server)]
        private void LeverRpc(RpcParams rpc = default) => ServerLever(rpc.Receive.SenderClientId);

        private void ServerLever(ulong client)
        {
            var r = rail.Value;
            if (settings.leverSeconds <= 0f || r.Stage != TrainStage.Waiting || !r.ToCave || day.Value.Phase != DayPhase.Expedition) return;
            IPlayer hand = null;
            foreach (var player in PlayerRegistry.All)
                if (player.ClientId == client) hand = player;
            if (hand == null || !hand.IsAlive || !Aboard(hand) || Now < leverAgain) return;
            leverAgain = Now + LeverPause;

            if (leverEnd.Value > 0d)
            {
                leverEnd.Value = 0d;
                StayRpc(false);
                return;
            }
            // The train leaves by itself before the lever could send it.
            if (day.Value.ShiftEnd - Now <= settings.leverSeconds) return;
            if (Outside > 0)
            {
                TellRpc(Missing, RpcTarget.Single(client, RpcTargetUse.Temp));
                return;
            }
            leverEnd.Value = Now + settings.leverSeconds;
            LeverPulledRpc(Mathf.RoundToInt(settings.leverSeconds));
            Debug.Log("DayManager: player " + client + " pulled the lever, " + (day.Value.ShiftEnd - Now).ToString("0") + " s before the end of the shift");
        }

        // Host, every frame of the shift: is it time to go because of the lever.
        private bool LeverDue()
        {
            if (leverEnd.Value <= 0d) return false;
            if (Outside > 0)
            {
                leverEnd.Value = 0d;
                StayRpc(true);
                return false;
            }
            return Now >= leverEnd.Value;
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void LeverPulledRpc(int seconds)
        {
            Say("LEVER PULLED. DOORS CLOSE IN " + seconds + " S", false);
            Horn();
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void StayRpc(bool outside) =>
            Say(outside ? "SOMEBODY IS OUTSIDE. THE TRAIN WAITS" : "LEVER PULLED BACK. THE TRAIN WAITS", false);
    }
}

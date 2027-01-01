using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The end of the shift: the whole mine comes down.
    //
    // The host only decides that it happens (Day.CaveIn). Every machine shows it by itself from CaveInAge, and the deaths
    // are those of LeaveBehind: who is not in the train when its doors are shut. A crew that leaves by the lever in good
    // time leaves a mine that still stands.
    public sealed partial class DayManager
    {
        private const float CaveInShare = .25f;   // the warning is never longer than that part of a short test shift

        private bool sentHome;   // host: the team menu has ended the shift, nothing comes down

        // ---------- ITrain ----------
        public float CaveInWarning => Mathf.Min(settings.caveInSeconds, day.Value.Shift * CaveInShare);

        public float CaveInAge
        {
            get
            {
                if (!IsSpawned || CaveInWarning <= 0f) return float.NegativeInfinity;
                var d = day.Value;
                var r = rail.Value;
                if (d.Phase != DayPhase.Expedition) return float.NegativeInfinity;
                float age = (float)(Now - d.ShiftEnd);
                if (r.ToCave) return r.Stage == TrainStage.Waiting && age >= -CaveInWarning ? Mathf.Min(age, 0f) : float.NegativeInfinity;
                return d.CaveIn ? Mathf.Max(age, 0f) : float.NegativeInfinity;
            }
        }

        // Host, when the doors start to close with that many seconds left on the clock. In the last minute it is too late
        // to save the mine, also for a crew that pulled the lever or died.
        private bool ComesDown(double left)
        {
            bool spared = sentHome;
            sentHome = false;
            return !spared && CaveInWarning > 0f && left <= CaveInWarning;
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void CaveInRpc() => Say("THE MINE IS COMING DOWN", true);
    }
}

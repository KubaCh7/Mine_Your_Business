using MineYourBusiness.Core;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Economy
{
    // A place in the lobby where cash buys credit: the bar and the roulette table. The crew shares one credit there.
    // A stack of cash handed over (E, or letting go of it over the desk) is added to it, and what is left comes back as
    // cash when somebody with empty hands asks for it. The host owns the credit. The front is local -Z.
    public abstract class CashDesk : NetworkBehaviour, IInteractable, IInteractPrompt, ICashReceiver
    {
        [SerializeField] private OreItem cashPrefab;
        [SerializeField] private Transform changeSpot;
        [SerializeField] private PixelPlate speech;
        [SerializeField] private GameObject speechBubble;

        private const int Stack = 500;               // the largest stack that is given back
        private const int Room = 4;                  // stacks that may lie on the tray
        private readonly NetworkVariable<int> credit = new();
        private float speechUntil;

        public int Credit { get => credit.Value; protected set => credit.Value = value; }
        // Everything the crew would lose if the desk were gone.
        public virtual int Holds => Credit;

        public override void OnNetworkSpawn()
        {
            speechBubble.SetActive(false);
            credit.OnValueChanged += CreditChanged;
            if (!IsServer) return;
            GameEvents.RunStarted += ServerNewRun;
            GameEvents.DayStarted += ServerNewDay;
        }

        public override void OnNetworkDespawn()
        {
            credit.OnValueChanged -= CreditChanged;
            GameEvents.RunStarted -= ServerNewRun;
            GameEvents.DayStarted -= ServerNewDay;
        }

        internal void ServerRestore(int dollars) => Credit = Mathf.Max(0, dollars);

        private void CreditChanged(int before, int now) => Repaint();
        protected abstract void Repaint();
        protected abstract string Words(byte line, int number);
        protected virtual void ServerNewRun() => Credit = 0;
        protected abstract void ServerNewDay(DayInfo info);

        protected virtual void Update()
        {
            if (speechUntil <= 0f || Time.time < speechUntil) return;
            speechUntil = 0f;
            speechBubble.SetActive(false);
        }

        // ---------- cash ----------

        public abstract string InteractPrompt { get; }
        public abstract void ServerInteract(ulong clientId);
        public abstract string CashPrompt { get; }

        public void ServerTakeCash(ICash stack)
        {
            if (!IsServer || !IsSpawned || stack == null || stack.Amount <= 0) return;
            int dollars = stack.Amount;
            stack.ServerTake();
            Credit += dollars;
            ServerPaidIn(dollars);
        }

        protected virtual void ServerPaidIn(int dollars) { }

        // Full stacks first, the rest on top of them. A fortune does not fit on the tray at once: what is left stays
        // credit until somebody has made room. Says how much was given.
        protected int ServerGiveBack()
        {
            int lying = 0;
            foreach (var thing in NetworkManager.SpawnManager.SpawnedObjectsList)
                if (thing.TryGetComponent<OreItem>(out var cash) && cash.Amount > 0 && !cash.IsCarried &&
                    Vector3.Distance(cash.transform.position, changeSpot.position + Vector3.up * .4f) < .8f) lying++;
            int dollars = Mathf.Min(Credit, Mathf.Max(0, Room - lying) * Stack);
            Credit -= dollars;
            for (int i = lying, left = dollars; left > 0; i++, left -= Stack)
            {
                var stack = Instantiate(cashPrefab, changeSpot.position + Vector3.up * (.12f + .22f * i), changeSpot.rotation);
                stack.ServerSetupCash(Mathf.Min(left, Stack));
                stack.NetworkObject.Spawn(true);
            }
            return dollars;
        }

        protected void Say(byte line, int number = 0) => SayRpc(line, number);

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void SayRpc(byte line, int number)
        {
            speechBubble.SetActive(true);
            Shop.PaintSpeech(speech, Words(line, number));
            speechUntil = Time.time + 3.5f;
        }
    }
}

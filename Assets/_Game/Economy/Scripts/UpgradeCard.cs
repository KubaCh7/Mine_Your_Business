using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Economy
{
    // One upgrade on the board in the workshop. E buys the next level. Cash in the hand is paid in first.
    public sealed class UpgradeCard : MonoBehaviour, IInteractable, IInteractPrompt, ICashReceiver
    {
        [SerializeField] private UpgradeDesk desk;
        [SerializeField] private Upgrade kind;

        public Upgrade Kind => kind;
        public string InteractPrompt => desk.BuyPrompt(kind);
        public void ServerInteract(ulong clientId) => desk.ServerBuy(kind);
        // Nothing takes the money of somebody who looks at an upgrade that is complete.
        public string CashPrompt => desk.PayPrompt(kind);

        public void ServerTakeCash(ICash stack)
        {
            if (desk.PayPrompt(kind) == null) return;
            desk.ServerTakeCash(stack);
            desk.ServerBuy(kind);
        }
    }
}

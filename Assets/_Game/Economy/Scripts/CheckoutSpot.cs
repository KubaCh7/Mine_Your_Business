using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Economy
{
    // Sits on the counter and the cashier. Everything else in the shop is not interactive.
    public sealed class CheckoutSpot : MonoBehaviour, IInteractable, IInteractPrompt, IGoodsReceiver, ICashReceiver
    {
        [SerializeField] private Shop shop;

        public string InteractPrompt => shop.PayPrompt;
        public void ServerInteract(ulong clientId) => shop.ServerPay();
        public string HandoverPrompt(IGoods goods) => shop.HandoverPrompt(goods);
        public void ServerHandover(ulong clientId, IGoods goods) => shop.ServerHandover(goods);
        public string CashPrompt => "Put on the counter";
        public void ServerTakeCash(ICash stack) => shop.ServerTakeCash(stack);
    }
}

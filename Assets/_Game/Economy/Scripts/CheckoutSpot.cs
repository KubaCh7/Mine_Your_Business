using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Economy
{
    // Sits on the counter and the cashier. Everything else in the shop is not interactive.
    public sealed class CheckoutSpot : MonoBehaviour, IInteractable, IInteractPrompt, IGoodsReceiver
    {
        [SerializeField] private Shop shop;

        public string InteractPrompt => shop.PayPrompt;
        public void ServerInteract(ulong clientId) => shop.ServerPay();
        public string HandoverPrompt(IGoods goods) => shop.HandoverPrompt(goods);
        public void ServerHandover(ulong clientId, IGoods goods) => shop.ServerHandover(goods);
    }
}

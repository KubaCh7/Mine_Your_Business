using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Economy
{
    // The small cart on the lowest shelf. It puts a real one on the bill, or takes it off again.
    public sealed class CartOffer : MonoBehaviour, IInteractable, IInteractPrompt
    {
        [SerializeField] private Shop shop;

        public string InteractPrompt => shop.CartPrompt;
        public void ServerInteract(ulong clientId) => shop.ServerOrderCart();
    }
}

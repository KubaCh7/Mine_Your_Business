using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // The bar at the back of the cart. Seizing it always pushes, also when the cart is loaded.
    public sealed class CartHandle : MonoBehaviour, IInteractable
    {
        [SerializeField] private Cart cart;

        public void ServerInteract(ulong clientId) => cart.ServerUse(clientId, false);
    }
}

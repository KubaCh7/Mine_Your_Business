using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Economy
{
    // A card with a drink and its price on the counter of the bar. E orders it. Cash in the hand goes on the tab first.
    public sealed class DrinkCard : MonoBehaviour, IInteractable, IInteractPrompt, ICashReceiver
    {
        [SerializeField] private Bar bar;
        [SerializeField] private int drink;

        public string InteractPrompt => bar.OrderPrompt(drink);
        public void ServerInteract(ulong clientId) => bar.ServerOrder(drink, transform.position);
        public string CashPrompt => bar.PayPrompt(drink);

        public void ServerTakeCash(ICash stack)
        {
            bar.ServerTakeCash(stack);
            bar.ServerOrder(drink, transform.position);
        }
    }
}

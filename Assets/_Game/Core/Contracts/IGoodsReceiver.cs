using UnityEngine;

namespace MineYourBusiness.Core
{
    // Miejsce, które przyjmuje przedmiot z rąk gracza, np. lada albo regał.
    public interface IGoodsReceiver
    {
        string HandoverPrompt(IGoods goods);  // u klienta i hosta; null = nie przyjmuje
        void ServerHandover(ulong clientId, IGoods goods);
    }

    // Stół, na który gracz odkłada rudę, np. przy ruletce. Implementuje Economy, pyta Player.
    public interface IOreStand
    {
        // Czy celownik wskazuje blat, i gdzie ma być środek rudy o tym promieniu, żeby na nim legła.
        bool OrePlace(Vector3 from, Vector3 direction, float reach, float radius, out Vector3 middle);
    }

    // Własny napis przy celowniku dla IInteractable, gdy gracz ma puste ręce.
    public interface IInteractPrompt
    {
        string InteractPrompt { get; }        // null = teraz nie ma czego użyć
    }
}

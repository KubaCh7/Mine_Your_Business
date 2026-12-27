namespace MineYourBusiness.Core
{
    // Miejsce, które przyjmuje przedmiot z rąk gracza, np. lada albo regał.
    public interface IGoodsReceiver
    {
        string HandoverPrompt(IGoods goods);  // u klienta i hosta; null = nie przyjmuje
        void ServerHandover(ulong clientId, IGoods goods);
    }

    // Własny napis przy celowniku dla IInteractable, gdy gracz ma puste ręce.
    public interface IInteractPrompt
    {
        string InteractPrompt { get; }        // null = teraz nie ma czego użyć
    }
}

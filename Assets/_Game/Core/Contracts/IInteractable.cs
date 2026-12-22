namespace MineYourBusiness.Core
{
    // Obiekt, którego gracz używa klawiszem, np. dźwignia pociągu (Core).
    // Player wykrywa go przed kamerą i prosi hosta, host woła ServerInteract.
    public interface IInteractable
    {
        void ServerInteract(ulong clientId);
    }
}

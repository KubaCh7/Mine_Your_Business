using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Economy
{
    // A table or a stool that belongs to the prefab of a cash desk but offers nothing. Without it the player would be
    // asked to talk to the barmaid while looking at a chair at the other end of the room.
    public sealed class DeskFurniture : MonoBehaviour, IInteractable, IInteractPrompt
    {
        public string InteractPrompt => null;
        public void ServerInteract(ulong clientId) { }
    }
}

using UnityEngine;

namespace MineYourBusiness.Core
{
    // The safe place for ore in the lobby. Implemented by Economy (OreBay), written into GameServices.OreBay.
    public interface IOreBay
    {
        // The point lies over the floor of the bay. Nothing that lands there is damaged.
        bool Holds(Vector3 point);

        // Host: the thing has fallen out of the lobby. True: the bay has it now, so it must not be removed.
        bool ServerRescue(ICargo thing);
    }
}

using MineYourBusiness.Player;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The old shopping trolley of the lobby (Cart.Old), host only. There is always one and it costs nothing: a new game
    // takes all cargo away, and a moment later an empty one stands at its place again (LobbyPlaces.Trolley). It uses the
    // network prefab of the cart from the shop.
    public sealed partial class DayManager
    {
        private const float TrolleyEvery = 1f;
        private float trolleyAt;
        private bool noTrolley;

        // After TickSave: a saved game brings its own one with what lay in it.
        private void TickTrolley()
        {
            if (noTrolley || Time.unscaledTime < trolleyAt || save != null && !restored || !LobbyStands) return;
            trolleyAt = Time.unscaledTime + TrolleyEvery;
            noTrolley = !ServerTrolley();
        }

        // The one of this lobby, made now if there is none. Null: there is no prefab or no place for it.
        private Cart ServerTrolley()
        {
            foreach (var thing in NetworkManager.SpawnManager.SpawnedObjectsList)
                if (thing.TryGetComponent<Cart>(out var there) && there.Old) return there;
            var prefab = PrefabOf<Cart>();
            if (!prefab || !GameServices.World.GetLobbyPlace(LobbyPlaces.Trolley, out var place, out float yaw)) return null;
            var trolley = Instantiate(prefab, place + Vector3.up * .05f, Quaternion.Euler(0f, yaw, 0f));
            trolley.ServerMakeOld();
            trolley.NetworkObject.Spawn(true);
            return trolley;
        }
    }
}

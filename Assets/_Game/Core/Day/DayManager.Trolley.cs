using MineYourBusiness.Player;
using Unity.Netcode;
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

        // ---------- what fell out of the lobby ----------

        // Host: it fell off the platform or down the shaft. True: it lies on the floor beside the trolley now, so it
        // must not be removed. In a cave, and while the lobby does not stand, nothing is brought back.
        internal bool ServerRescue(ICargo thing)
        {
            if (!IsSpawned || !IsServer || thing is not NetworkBehaviour { IsSpawned: true } item || !item || thing.IsCarried ||
                GameServices.World is not { Ready: true, CaveReady: false } world || !CrewInLobby && Stage != TrainStage.Boarding ||
                !world.GetLobbyPlace(LobbyPlaces.LostOre, out var middle, out float yaw)) return false;
            // Several can come back in one frame, and physics has not seen the first of them yet.
            Physics.SyncTransforms();
            thing.ServerTeleport(LostSpot(middle, Quaternion.Euler(0f, yaw, 0f)));
            return true;
        }

        // Over the floor where nothing lies. Everything taken: on top of the others.
        private static Vector3 LostSpot(Vector3 middle, Quaternion turn)
        {
            for (int row = 0; row < 3; row++)
                for (int i = 0; i < 6; i++)
                {
                    var spot = middle + turn * new Vector3((i - 2.5f) * .85f, .7f, (1 - row) * .8f);
                    if (!Physics.CheckSphere(spot + Vector3.down * .25f, .35f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return spot;
                }
            return middle + turn * new Vector3(Random.Range(-2f, 2f), 1.5f, Random.Range(-.8f, .8f));
        }
    }
}

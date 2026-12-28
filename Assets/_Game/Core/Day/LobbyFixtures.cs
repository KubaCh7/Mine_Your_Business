using System;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // Things the host stands in the lobby when a game starts, such as the shop and the storage rack.
    // Each entry is a prefab with a NetworkObject and the name of its place in the lobby (LobbyPlaces); the world
    // says where that place is. The list is empty until those prefabs exist: add them on the DayManager prefab.
    // ConnectionManager registers the prefabs on every machine, so nothing else has to be set up.
    // In the cave these things are hidden like everything else that stays in the lobby (CargoKeeper).
    public sealed class LobbyFixtures : MonoBehaviour
    {
        [Serializable]
        public struct Fixture
        {
            public NetworkObject prefab;
            public string place;
        }

        [SerializeField] private Fixture[] fixtures = Array.Empty<Fixture>();

        public Fixture[] All => fixtures;

        // Host only, once per game.
        public void ServerSpawn()
        {
            var world = GameServices.World;
            foreach (var fixture in fixtures)
            {
                if (!fixture.prefab) continue;
                if (world == null || !world.GetLobbyPlace(fixture.place, out var position, out float yaw))
                {
                    Debug.LogWarning("LobbyFixtures: the lobby has no place named \"" + fixture.place + "\" for " + fixture.prefab.name);
                    continue;
                }
                Instantiate(fixture.prefab, position, Quaternion.Euler(0f, yaw, 0f)).Spawn();
            }
        }
    }
}

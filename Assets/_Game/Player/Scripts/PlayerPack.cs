using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // The backpack of this player (Backpack): off the hook in the train, from the back into the hands and back (G), and
    // down onto the floor (Q).
    public sealed partial class PlayerCarry : IBackpackTaker
    {
        private const float FloorAhead = .8f;
        private static Backpack packPrefab;

        // The one on the back, on every machine. The one in the hands is Right, like everything they hold.
        internal Backpack Pack { get; set; }
        internal Backpack HeldPack => Right as Backpack;
        private bool HandsEmpty => !Loose && Left == null;

        public bool CanTakeBackpack => IsSpawned && !Pack && !HeldPack;

        public void TakeBackpack()
        {
            if (CanTakeBackpack && IsOwner) TakeBackpackRpc();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void TakeBackpackRpc()
        {
            var world = GameServices.World;
            // They are only handed out in the mine, by the door of the train.
            if (!CanTakeBackpack || Backpacks.Hanging == 0 || !GetComponent<PlayerHealth>().IsAlive ||
                world == null || !world.CaveReady || !world.InTrain(transform.position)) return;
            var prefab = PackPrefab;
            if (!prefab) return;
            var pack = Instantiate(prefab, WorldGrip, transform.rotation);
            pack.NetworkObject.Spawn(true);
            pack.ServerGive(this, true);
        }

        // From the list of network prefabs, so the player prefab needs no link to it.
        private Backpack PackPrefab
        {
            get
            {
                if (packPrefab) return packPrefab;
                foreach (var entry in NetworkManager.NetworkConfig.Prefabs.Prefabs)
                    if (entry.Prefab && entry.Prefab.TryGetComponent<Backpack>(out var pack)) return packPrefab = pack;
                Debug.LogError("PlayerPack: Backpack.prefab is not in the list of network prefabs. Run Build Main scene.");
                return null;
            }
        }

        // Host, for G: off the back, onto the back, or up from the floor.
        internal void ServerSwapPack(Backpack onFloor)
        {
            if (!IsServer) return;
            if (HeldPack) HeldPack.ServerGive(this, true);
            else if (!HandsEmpty) return;
            else if (Pack) Pack.ServerGive(this, false);
            else if (onFloor && !onFloor.IsCarried) onFloor.ServerGive(this, false);
        }

        // Host, for Q: on the floor in front of the feet, the pockets towards the player.
        internal void ServerSetPackDown()
        {
            if (IsServer && HeldPack) HeldPack.ServerRelease(PackSpot(FloorAhead), transform.eulerAngles.y + 180f);
        }

        private Vector3 PackSpot(float ahead)
        {
            const float height = .75f, half = .25f;
            var middle = ReleasePoint(transform.position + Vector3.up * height + transform.forward * ahead, height, .22f);
            // Down to the floor at once if it is near, so it does not drop out of the hands with a thud.
            float down = Physics.Raycast(middle, Vector3.down, out var floor, 1.1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? floor.distance - .03f : half;
            return middle + Vector3.down * Mathf.Max(0f, down);
        }
    }
}

using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // Owner: the host says in which bed of the crew quarters this player lies (INight), and the body goes there and back.
    // The root stands on the floor under the mattress, PlayerMiner lays the visible body on the bed on every machine.
    public sealed partial class PlayerMovement
    {
        private const float Mattress = .6f;   // from the floor to its top
        private int bed = -1;

        // True while this player lies in bed: nothing else moves it.
        private bool Sleeping()
        {
            var world = GameServices.World;
            int now = GameServices.Night?.BedOf(OwnerClientId) ?? -1;
            if (now != bed && world != null)
            {
                int was = bed;
                bed = now;
                if (now >= 0)
                {
                    LetGo();
                    health.CloseChart();
                    world.GetBed(now, out var place, out float yaw);
                    Teleport(place + Vector3.down * Mattress, yaw);
                    view.SetTumbling(true);
                }
                else
                {
                    world.GetQuarters(was, out var place, out float yaw);
                    view.SetTumbling(false);
                    Teleport(place, yaw);
                }
            }
            if (bed < 0) return false;
            // Kept off, whatever switched it on: it stands in the middle of the bed.
            body.enabled = false;
            planarVelocity = Velocity = Vector3.zero;
            grace = pendingJump = verticalSpeed = 0;
            Stamina = MaxStamina;
            exhausted = false;
            pickaxe.Stow();
            interactor.TickOwner(false, default);
            interactor.KeepCash();
            return true;
        }
    }
}

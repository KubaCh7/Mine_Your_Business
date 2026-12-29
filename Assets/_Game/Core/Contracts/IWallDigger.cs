using UnityEngine;

namespace MineYourBusiness.Core
{
    // The stone of the cave walls. Every wall can be dug a little, on every machine alike. Implemented by CaveOres.
    public interface IWallDigger
    {
        // Host only. Presses the wall in at this point, normal looks out of it. False when nothing gives way there:
        // no wall, something hangs on it, or it is as deep as it gets. "sure" skips that question, for stone round an ore.
        bool ServerDig(Vector3 point, Vector3 normal, float radius, float depth, bool sure = false);
    }
}

using UnityEngine;

namespace MineYourBusiness.Player
{
    // A solid mining target. Extraction and depletion will use this same surface.
    public sealed class OreDeposit : MonoBehaviour
    {
        [SerializeField, Min(1)] private int oreTypeId = 1;
        public int OreTypeId => oreTypeId;
    }
}

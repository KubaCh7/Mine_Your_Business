using MineYourBusiness.World;
using UnityEngine;

namespace MineYourBusiness.Economy
{
    // Somebody who works behind a counter: the miner's body in one of four sets of clothes, breathing.
    // Clerk.prefab goes into any shop, bar or casino as it is; "look" says who it is. No network of its own.
    [RequireComponent(typeof(CharacterCustomizer))]
    public sealed class Clerk : MonoBehaviour
    {
        public enum Look { Shopkeeper, Barmaid, Mechanic, Croupier }

        // The code of CharacterCustomizer: fourteen slots, hair, skin, build.
        private static readonly string[] Codes =
        {
            "Eyes_Sleepy,Mouth_Grumpy,Hair_Balding,Beard_Full,Hat_FlatCap,,Top_Flannel,,Bottom_Jeans,Shoes_WorkBoots,,,,;5A4636;E0A888;1",
            "Eyes_Normal,Mouth_Smile,Hair_Long,,,,Top_TankTop,,Bottom_Jeans,Shoes_DressShoes,,,,Neck_GoldChain;A8421F;F0BE9C;-0.5",
            "Eyes_Angry,Mouth_GapTooth,Hair_Short,Beard_Handlebar,Hat_Beanie,Eyewear_Goggles,Top_TShirt,,Bottom_Overalls,Shoes_WorkBoots,Gloves_Work,,Belt_ToolBelt,;2A2320;B98056;0.4",
            "Eyes_Normal,Mouth_GoldTooth,Hair_Short,Beard_Mustache,,Eyewear_Sunglasses,Top_Suit,,Bottom_TrackPants,Shoes_DressShoes,,,,;151210;D9A27C;-0.3"
        };

        [SerializeField] private Look look;

        public static int Looks => Codes.Length;

        private void Awake() => Wear((int)look);

        public void Wear(int number)
        {
            look = (Look)(number % Codes.Length);
            if (!GetComponent<CharacterCustomizer>().ApplyCode(Codes[(int)look])) Debug.LogError("Clerk: bad code of " + look);
        }
    }
}

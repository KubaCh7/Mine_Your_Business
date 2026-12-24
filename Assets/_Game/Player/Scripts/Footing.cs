using UnityEngine;

namespace MineYourBusiness.Player
{
    public sealed class Footing : MonoBehaviour
    {
        public enum MaterialKind : byte { Stone, Metal, Wood, Dust }
        public MaterialKind surface;

        internal static float Loudness(MaterialKind kind) => kind switch
        {
            MaterialKind.Metal => 1.28f,
            MaterialKind.Wood => 1.09f,
            MaterialKind.Dust => .67f,
            _ => 1f
        };
    }
}

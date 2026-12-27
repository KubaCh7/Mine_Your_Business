using System;
using UnityEngine;

namespace MineYourBusiness.Core
{
    public enum OreRarity : byte { Common, Uncommon, Rare, Epic, Legendary }
    public enum OreShape : byte { Lump, Nugget, Slab, Cluster, Cut, Shard }

    [Serializable]
    public struct OreType
    {
        public string name;
        public OreRarity rarity;
        [Min(.1f)] public float minKg, maxKg;
        [Min(0f)] public float pricePerKg;
        [Range(0f, 1f)] public float fragility;   // 0 = metal, 1 = gem
        public OreShape shape;
        public Color main, accent;
        [Range(0f, 1f)] public float metallic, smoothness;
    }

    // Every ore in the game. OreTypeId = position in "types" + 1, so only add new ores at the end.
    // Value = weight x price per kg x condition. The multiplier of a cave decides how much it
    // holds and how good it is (PoolFor, Roll). Never multiply the value by it again when selling.
    // The game reads Core/Resources/OreCatalog.asset. Without the asset these defaults are used.
    [CreateAssetMenu(menuName = "Mine Your Business/Ore catalog")]
    public sealed class OreCatalog : ScriptableObject
    {
        [Header("Caves: worst (multiplier 1.5) and best (2.2)")]
        public float worstMultiplier = 1.5f;
        public float bestMultiplier = 2.2f;
        public float worstPool = 10000f;                             // $ in the whole worst cave
        public float[] worstChances = { 50, 28, 14, 6, 2 };          // by rarity
        public float[] bestChances = { 32, 30, 21, 12, 5 };
        public float worstSizeBias = 2.2f, bestSizeBias = 1.6f;      // higher = small ores more often

        public OreType[] types = Defaults();

        private static OreCatalog main;
        public static OreCatalog Main
        {
            get
            {
                if (!main) main = Resources.Load<OreCatalog>("OreCatalog");
                if (!main) main = CreateInstance<OreCatalog>();
                return main;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => main = null;

        // The big two-person crystal.
        public int HeavyTypeId => types.Length > 25 ? 25 : types.Length;

        public OreType Get(int typeId) => types[Mathf.Clamp(typeId, 1, types.Length) - 1];

        public int ValueOf(int typeId, float kg, float condition = 1f) =>
            Mathf.Max(5, Mathf.RoundToInt(kg * Get(typeId).pricePerKg * condition / 5f) * 5);

        public float PoolFor(float multiplier) => worstPool * multiplier / worstMultiplier;

        // Same generator state, same ore. The heavy crystal has its own prefab and is not rolled here.
        public void Roll(System.Random random, float multiplier, out int typeId, out float kg)
        {
            float better = Mathf.InverseLerp(worstMultiplier, bestMultiplier, multiplier);
            float sum = 0;
            for (int i = 0; i < 5; i++) sum += Mathf.Lerp(worstChances[i], bestChances[i], better);
            float pick = (float)random.NextDouble() * sum;
            int rarity = 0;
            for (; rarity < 4; rarity++)
            {
                pick -= Mathf.Lerp(worstChances[rarity], bestChances[rarity], better);
                if (pick < 0) break;
            }
            int count = 0;
            for (int i = 0; i < types.Length; i++)
                if ((int)types[i].rarity == rarity && i + 1 != HeavyTypeId) count++;
            int index = random.Next(Mathf.Max(1, count));
            typeId = 1;
            for (int i = 0; i < types.Length; i++)
                if ((int)types[i].rarity == rarity && i + 1 != HeavyTypeId && index-- == 0) typeId = i + 1;
            kg = RollWeight(random, typeId, multiplier);
        }

        public float RollWeight(System.Random random, int typeId, float multiplier)
        {
            var type = Get(typeId);
            float bias = Mathf.Lerp(worstSizeBias, bestSizeBias,
                Mathf.InverseLerp(worstMultiplier, bestMultiplier, multiplier));
            float kg = Mathf.Lerp(type.minKg, type.maxKg, Mathf.Pow((float)random.NextDouble(), bias));
            return Mathf.Round(kg * 10f) / 10f;
        }

        // Radius in metres. The same rule for every ore, so size always tells the weight.
        public static float RadiusOf(float kg) => .105f * Mathf.Pow(Mathf.Max(.1f, kg), 1f / 3f);

        public static Color ColorOf(OreRarity rarity) => rarity switch
        {
            OreRarity.Common => new Color(.80f, .82f, .84f),
            OreRarity.Uncommon => new Color(.42f, .88f, .42f),
            OreRarity.Rare => new Color(.35f, .67f, 1f),
            OreRarity.Epic => new Color(.78f, .46f, 1f),
            _ => new Color(1f, .70f, .20f)
        };

        public static string NameOf(OreRarity rarity) => rarity switch
        {
            OreRarity.Common => "common",
            OreRarity.Uncommon => "uncommon",
            OreRarity.Rare => "rare",
            OreRarity.Epic => "epic",
            _ => "legendary"
        };

        private static OreType[] Defaults()
        {
            const OreRarity c = OreRarity.Common, u = OreRarity.Uncommon, r = OreRarity.Rare,
                e = OreRarity.Epic, l = OreRarity.Legendary;
            return new[]
            {
                Ore("Coal", c, 3, 20, 5, .5f, OreShape.Lump, 0x26272B, 0x43454C, 0, .35f),
                Ore("Iron", c, 4, 25, 6, .1f, OreShape.Lump, 0x7A6A62, 0xA5502E, .5f, .3f),
                Ore("Copper", c, 3, 20, 8, .1f, OreShape.Nugget, 0xB8623A, 0x4FA08A, .6f, .45f),
                Ore("Tin", c, 2, 15, 10, .15f, OreShape.Slab, 0xA9B0B5, 0x7D858C, .6f, .5f),
                Ore("Quartz", c, 2, 14, 12, .8f, OreShape.Cluster, 0xECE8E2, 0xCFC6BE, 0, .75f),
                Ore("Nickel", u, 3, 20, 16, .1f, OreShape.Nugget, 0xC2BFA8, 0x8E8B72, .7f, .55f),
                Ore("Malachite", u, 2, 14, 24, .6f, OreShape.Lump, 0x1F8A5B, 0x0F5A3D, 0, .55f),
                Ore("Amber", u, 1, 8, 42, .8f, OreShape.Nugget, 0xF09A1E, 0xFFC24A, 0, .8f),
                Ore("Amethyst", u, 1, 10, 38, .9f, OreShape.Cluster, 0x8A4FD0, 0xB58AF0, 0, .8f),
                Ore("Silver", u, 2, 12, 30, .1f, OreShape.Nugget, 0xDDE3E8, 0xA8B2BC, .85f, .7f),
                Ore("Turquoise", r, 1, 10, 75, .7f, OreShape.Nugget, 0x2FC4BE, 0x7A5A3C, 0, .55f),
                Ore("Garnet", r, 1, 9, 85, .8f, OreShape.Cut, 0x8E1428, 0xC03048, 0, .85f),
                Ore("Topaz", r, 1, 8, 100, .9f, OreShape.Shard, 0xF5B83C, 0xFFE08A, 0, .88f),
                Ore("Aquamarine", r, 1, 8, 105, .9f, OreShape.Shard, 0x66D0E8, 0xB4F0FA, 0, .88f),
                Ore("Gold", r, 2, 14, 60, .05f, OreShape.Nugget, 0xFFC52E, 0xE09A14, .9f, .7f),
                Ore("Opal", e, 1, 8, 190, 1, OreShape.Nugget, 0xF2ECF4, 0x7AD8E0, 0, .9f),
                Ore("Sapphire", e, 1, 7, 230, .85f, OreShape.Cut, 0x1D4FD8, 0x5A8CFF, 0, .92f),
                Ore("Ruby", e, 1, 7, 240, .85f, OreShape.Cut, 0xD8143C, 0xFF5A78, 0, .92f),
                Ore("Emerald", e, 1, 8, 215, 1, OreShape.Shard, 0x12A85A, 0x5AF0A0, 0, .9f),
                Ore("Platinum", e, 2, 12, 130, .05f, OreShape.Lump, 0xBCCCE4, 0xC0CCD8, .95f, .85f),
                Ore("Uranium", l, 3, 16, 210, .3f, OreShape.Cluster, 0x5BE03A, 0x2C3A28, .2f, .6f),
                Ore("Meteorite", l, 5, 30, 130, .1f, OreShape.Lump, 0x3A3436, 0xFF6A1E, .6f, .5f),
                Ore("Diamond", l, 1, 6, 620, .75f, OreShape.Cut, 0xE8FAFF, 0xA8E4FF, .1f, .97f),
                Ore("Black Diamond", l, 1, 6, 700, .75f, OreShape.Cut, 0x15151C, 0x4A3A6A, .3f, .97f),
                Ore("Heart of the Mountain", l, 8, 35, 120, .6f, OreShape.Cluster, 0xFF3A5A, 0xFFB0A0, 0, .9f)
            };
        }

        private static OreType Ore(string name, OreRarity rarity, float min, float max, float price, float fragility,
            OreShape shape, int main, int accent, float metallic, float smoothness) => new()
        {
            name = name, rarity = rarity, minKg = min, maxKg = max, pricePerKg = price, fragility = fragility,
            shape = shape, main = Hex(main), accent = Hex(accent), metallic = metallic, smoothness = smoothness
        };

        private static Color Hex(int rgb) =>
            new((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f);
    }
}

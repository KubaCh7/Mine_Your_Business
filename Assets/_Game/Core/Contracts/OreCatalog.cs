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
    // Value = weight x price per kg x condition. The multiplier of a cave decides how good its
    // ores are, and how much it holds (Roll, PoolFor). Never multiply the value by it again when selling.
    // The game reads Core/Resources/OreCatalog.asset. Without the asset these defaults are used.
    [CreateAssetMenu(menuName = "Mine Your Business/Ore catalog")]
    public sealed class OreCatalog : ScriptableObject
    {
        [Header("Caves: worst (multiplier 1.5) and best (2.2)")]
        public float worstMultiplier = 1.5f;
        public float bestMultiplier = 2.2f;
        // All ores of one cave together, and so the most a crew can earn in one day. A cave never holds more.
        public float worstPool = 2000f, bestPool = 2000f;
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
            Mathf.Max(1, Mathf.RoundToInt(kg * Get(typeId).pricePerKg * condition));

        public float PoolFor(float multiplier) =>
            Mathf.Lerp(worstPool, bestPool, Mathf.InverseLerp(worstMultiplier, bestMultiplier, multiplier));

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
                Ore("Coal", c, 3, 20, 1, .5f, OreShape.Lump, 0x26272B, 0x43454C, 0, .35f),
                Ore("Iron", c, 4, 25, 1.2f, .1f, OreShape.Lump, 0x7A6A62, 0xA5502E, .5f, .3f),
                Ore("Copper", c, 3, 20, 1.6f, .1f, OreShape.Nugget, 0xB8623A, 0x4FA08A, .6f, .45f),
                Ore("Tin", c, 2, 15, 2, .15f, OreShape.Slab, 0x7C868E, 0x565F66, .6f, .5f),
                Ore("Quartz", c, 2, 14, 2.4f, .8f, OreShape.Cluster, 0xECE8E2, 0xCFC6BE, 0, .75f),
                Ore("Nickel", u, 3, 20, 3.2f, .1f, OreShape.Nugget, 0xC2BFA8, 0x8E8B72, .7f, .55f),
                Ore("Malachite", u, 2, 14, 4.8f, .6f, OreShape.Lump, 0x1F8A5B, 0x0F5A3D, 0, .55f),
                Ore("Amber", u, 1, 8, 8.4f, .8f, OreShape.Nugget, 0xC2600C, 0xF2A030, 0, .8f),
                Ore("Amethyst", u, 1, 10, 7.6f, .9f, OreShape.Cluster, 0x8A4FD0, 0xB58AF0, 0, .8f),
                Ore("Silver", u, 2, 12, 6, .1f, OreShape.Nugget, 0xDDE3E8, 0xA8B2BC, .85f, .7f),
                Ore("Turquoise", r, 1, 10, 15, .7f, OreShape.Nugget, 0x2FC4BE, 0x7A5A3C, 0, .55f),
                Ore("Garnet", r, 1, 9, 17, .8f, OreShape.Cut, 0x5E0F1E, 0x8A2A2A, 0, .85f),
                Ore("Topaz", r, 1, 8, 20, .9f, OreShape.Shard, 0xF5B83C, 0xFFE08A, 0, .88f),
                Ore("Aquamarine", r, 1, 8, 21, .9f, OreShape.Shard, 0x66D0E8, 0xB4F0FA, 0, .88f),
                Ore("Gold", r, 2, 14, 12, .05f, OreShape.Nugget, 0xFFC52E, 0xE09A14, .9f, .7f),
                Ore("Opal", e, 1, 8, 38, 1, OreShape.Nugget, 0xF2ECF4, 0x7AD8E0, 0, .9f),
                Ore("Sapphire", e, 1, 7, 46, .85f, OreShape.Cut, 0x1D4FD8, 0x5A8CFF, 0, .92f),
                Ore("Ruby", e, 1, 7, 48, .85f, OreShape.Cut, 0xD8143C, 0xFF5A78, 0, .92f),
                Ore("Emerald", e, 1, 8, 43, 1, OreShape.Shard, 0x12A85A, 0x5AF0A0, 0, .9f),
                Ore("Platinum", e, 2, 12, 26, .05f, OreShape.Lump, 0xBCCCE4, 0xC0CCD8, .95f, .85f),
                Ore("Uranium", l, 3, 16, 42, .3f, OreShape.Cluster, 0x5BE03A, 0x2C3A28, .2f, .6f),
                Ore("Meteorite", l, 5, 30, 26, .1f, OreShape.Lump, 0x3A3436, 0xFF6A1E, .6f, .5f),
                Ore("Diamond", l, 1, 6, 124, .75f, OreShape.Cut, 0xE8FAFF, 0xA8E4FF, .1f, .97f),
                Ore("Black Diamond", l, 1, 6, 140, .75f, OreShape.Cut, 0x15151C, 0x4A3A6A, .3f, .97f),
                Ore("Heart of the Mountain", l, 8, 35, 24, .6f, OreShape.Cluster, 0xFF3A5A, 0xFFB0A0, 0, .9f)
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

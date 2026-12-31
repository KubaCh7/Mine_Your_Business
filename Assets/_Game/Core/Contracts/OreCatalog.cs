using System;
using UnityEngine;

namespace MineYourBusiness.Core
{
    public enum OreRarity : byte { Common, Uncommon, Rare, Epic, Legendary }
    // Saved as a number in the catalog asset: new shapes go to the end.
    public enum OreShape : byte { Lump, Nugget, Slab, Cluster, Cut, Shard, Cubes, Needles, Plates, Grapes, Geode, Star }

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
        [Header("Caves: worst (multiplier 1.5 and less) and best (2.2)")]
        public float worstMultiplier = 1.5f;
        public float bestMultiplier = 2.2f;
        // All ores of one cave together, and so the most a crew can earn in one day. A cave never holds more.
        // 1800 / 1890 / 2000 $ in the three caves: the calm one pays least. Never above 2000.
        public float worstPool = 1800f, bestPool = 2000f;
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
        public int HeavyTypeId => Mathf.Min(25, types.Length);

        public OreType Get(int typeId) => types[Mathf.Clamp(typeId, 1, types.Length) - 1];

        public int ValueOf(int typeId, float kg, float condition = 1f) =>
            Mathf.Max(1, Mathf.RoundToInt(kg * Get(typeId).pricePerKg * condition));

        // 0 = the worst cave, 1 = the best one.
        public float QualityOf(float multiplier) => Mathf.InverseLerp(worstMultiplier, bestMultiplier, multiplier);

        // Rounded to $10, because the ticket terminal shows it.
        public float PoolFor(float multiplier) =>
            Mathf.Round(Mathf.Lerp(worstPool, bestPool, QualityOf(multiplier)) / 10f) * 10f;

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

        // The name of an ore in its hologram.
        public static Color ColorOf(OreRarity rarity) => rarity switch
        {
            OreRarity.Common => new Color(.78f, .80f, .82f),
            OreRarity.Uncommon => new Color(.20f, 1f, .30f),
            OreRarity.Rare => new Color(.20f, .58f, 1f),
            OreRarity.Epic => new Color(.58f, .24f, 1f),
            _ => new Color(1f, .62f, .08f)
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
                Ore("Heart of the Mountain", l, 20, 35, 14, .6f, OreShape.Cluster, 0xFF3A5A, 0xFFB0A0, 0, .9f),

                // New ones only after this line: the number of an ore is its place in this list.
                Ore("Galena", c, 4, 24, 1.4f, .2f, OreShape.Cubes, 0x7D8794, 0xA9B4C2, .8f, .7f),
                Ore("Fool's Gold", c, 3, 18, 2.2f, .2f, OreShape.Cubes, 0xD9B64A, 0xA8843A, .85f, .7f),
                Ore("Rock Salt", c, 2, 16, 1.4f, .9f, OreShape.Cubes, 0xF2D9D2, 0xE7AFA6, 0, .7f),
                Ore("Gypsum", c, 2, 16, 1.5f, .9f, OreShape.Plates, 0xEDE8DC, 0xCFC6B2, 0, .4f),
                Ore("Mica", c, 2, 12, 2.2f, .95f, OreShape.Plates, 0x8F7A5C, 0xC9B48C, .3f, .75f),
                Ore("Hematite", c, 4, 24, 1.3f, .15f, OreShape.Grapes, 0x5A2A28, 0x8E4038, .5f, .65f),
                Ore("Limonite", c, 4, 24, .9f, .4f, OreShape.Lump, 0xB07A2A, 0x7A4E1C, 0, .2f),
                Ore("Bauxite", c, 4, 25, .9f, .4f, OreShape.Lump, 0xA6492C, 0xD08A5C, 0, .15f),
                Ore("Graphite", c, 2, 15, 1.9f, .7f, OreShape.Slab, 0x34363C, 0x5A5E68, .4f, .45f),
                Ore("Sulfur", c, 2, 14, 2.1f, .9f, OreShape.Cluster, 0xE8D22E, 0xB8A020, 0, .45f),
                Ore("Flint", c, 3, 18, 1.3f, .6f, OreShape.Shard, 0x4A4640, 0x8A8274, 0, .35f),
                Ore("Calcite", c, 2, 16, 1.9f, .85f, OreShape.Cut, 0xF0E2B8, 0xD9BE7C, 0, .7f),
                Ore("Feldspar", c, 3, 20, 1.3f, .6f, OreShape.Slab, 0xD9A08C, 0xF0D2C4, 0, .3f),
                Ore("Zinc", c, 3, 20, 1.8f, .1f, OreShape.Nugget, 0x98A6B4, 0x6A7884, .7f, .5f),
                Ore("Lead", c, 5, 30, 1.1f, .05f, OreShape.Lump, 0x5C6470, 0x7E8894, .6f, .35f),
                Ore("Magnetite", c, 4, 24, 1.4f, .15f, OreShape.Cubes, 0x2E3036, 0x4C505A, .6f, .4f),
                Ore("Serpentine", c, 3, 18, 1.7f, .5f, OreShape.Slab, 0x4E7A4A, 0x2C4A30, 0, .5f),
                Ore("Talc", c, 2, 15, 1.4f, 1, OreShape.Slab, 0xC8DCC8, 0xA2BCA4, 0, .2f),
                Ore("Jasper", c, 2, 15, 2.6f, .4f, OreShape.Nugget, 0xA83A28, 0xD88A4A, 0, .55f),
                Ore("Desert Rose", c, 2, 14, 2.7f, .95f, OreShape.Plates, 0xD8A878, 0xB07E54, 0, .2f),
                Ore("Cobalt", u, 3, 18, 4, .1f, OreShape.Nugget, 0x3E5CA8, 0x7A90C8, .7f, .55f),
                Ore("Titanium", u, 2, 16, 5.2f, .05f, OreShape.Slab, 0xA8AEB8, 0x6E7684, .8f, .7f),
                Ore("Tungsten", u, 4, 24, 3.1f, .05f, OreShape.Lump, 0x4A4E50, 0x7C8488, .75f, .5f),
                Ore("Chromite", u, 3, 20, 3.1f, .1f, OreShape.Grapes, 0x6E7470, 0xA4B0AA, .75f, .75f),
                Ore("Cinnabar", u, 2, 14, 5, .8f, OreShape.Cluster, 0xC42A1E, 0x7E1814, 0, .6f),
                Ore("Obsidian", u, 2, 14, 4.3f, 1, OreShape.Shard, 0x1C1A22, 0x4A3E5C, 0, .9f),
                Ore("Azurite", u, 1, 10, 8.4f, .75f, OreShape.Cluster, 0x1E3EB4, 0x3E78D8, 0, .7f),
                Ore("Fluorite", u, 2, 12, 5.7f, .9f, OreShape.Cubes, 0x7E4AC8, 0x4AC89A, 0, .85f),
                Ore("Carnelian", u, 1, 9, 8.3f, .6f, OreShape.Nugget, 0xD8501E, 0xF28A3A, 0, .8f),
                Ore("Onyx", u, 1, 10, 8.4f, .6f, OreShape.Cut, 0x1A1A1E, 0xE8E4DC, 0, .85f),
                Ore("Agate", u, 2, 14, 5, .7f, OreShape.Geode, 0x7AA6C8, 0x8A5A3C, 0, .75f),
                Ore("Moonstone", u, 1, 8, 11, .8f, OreShape.Nugget, 0xD8E0F0, 0x9AB4E8, 0, .85f),
                Ore("Rose Quartz", u, 1, 12, 5.9f, .8f, OreShape.Cut, 0xF0A8B8, 0xF8D0D8, 0, .8f),
                Ore("Smoky Quartz", u, 1, 12, 5.2f, .8f, OreShape.Cluster, 0x6A5040, 0xA08468, 0, .8f),
                Ore("Citrine", u, 1, 9, 9.1f, .85f, OreShape.Shard, 0xF0A81E, 0xFAD470, 0, .85f),
                Ore("Rhodonite", u, 2, 13, 4.8f, .6f, OreShape.Lump, 0xD8567A, 0x3A2A30, 0, .5f),
                Ore("Sodalite", u, 2, 13, 4.5f, .6f, OreShape.Slab, 0x2E4A9A, 0xE0E4F0, 0, .45f),
                Ore("Tiger's Eye", u, 1, 10, 8.7f, .5f, OreShape.Slab, 0xB8781E, 0x5A3414, .2f, .75f),
                Ore("Bismuth", u, 2, 14, 6.1f, .4f, OreShape.Cubes, 0xD86AA8, 0x5AC8C0, .6f, .8f),
                Ore("Grape Agate", u, 1, 9, 9.5f, .8f, OreShape.Grapes, 0x8A5AB8, 0xC4A0DC, 0, .6f),
                Ore("Lapis Lazuli", r, 1, 10, 17, .6f, OreShape.Slab, 0x1C3AA0, 0xE8C04A, 0, .55f),
                Ore("Jade", r, 1, 10, 20, .3f, OreShape.Nugget, 0x3EA46A, 0xA8DCB0, 0, .7f),
                Ore("Peridot", r, 1, 8, 20, .85f, OreShape.Cut, 0x9ACC2E, 0xD0EE7A, 0, .9f),
                Ore("Zircon", r, 1, 8, 17, .8f, OreShape.Cut, 0xC87A3A, 0xF4C48A, 0, .92f),
                Ore("Tourmaline", r, 1, 8, 21, .9f, OreShape.Needles, 0xE0487E, 0x4AB87A, 0, .88f),
                Ore("Spinel", r, 1, 7, 26, .75f, OreShape.Cut, 0xE0305A, 0xFF8AA0, 0, .92f),
                Ore("Kunzite", r, 1, 9, 18, .95f, OreShape.Shard, 0xD49AE8, 0xF0D0FA, 0, .9f),
                Ore("Rhodochrosite", r, 1, 10, 16, .8f, OreShape.Geode, 0xF0647E, 0x7A4A44, 0, .75f),
                Ore("Sunstone", r, 1, 8, 18, .7f, OreShape.Nugget, 0xF07A2E, 0xFFCB6A, .1f, .82f),
                Ore("Labradorite", r, 1, 11, 13, .6f, OreShape.Plates, 0x4A6478, 0x4AB4E0, .1f, .85f),
                Ore("Iolite", r, 1, 8, 18, .8f, OreShape.Cut, 0x4E48B8, 0x9A94E8, 0, .88f),
                Ore("Morganite", r, 1, 8, 21, .85f, OreShape.Shard, 0xF8B49A, 0xFFDCCB, 0, .88f),
                Ore("Rutile", r, 1, 9, 16, .7f, OreShape.Needles, 0xC8862A, 0xF2C860, .4f, .8f),
                Ore("Electrum", r, 2, 14, 12, .05f, OreShape.Nugget, 0xE8D48A, 0xC4AA5A, .9f, .72f),
                Ore("Palladium", r, 2, 13, 13, .05f, OreShape.Slab, 0xD8D4CC, 0xA8A49C, .9f, .8f),
                Ore("Amazonite", r, 1, 11, 12, .6f, OreShape.Cluster, 0x3EC4A8, 0xC8F0E0, 0, .6f),
                Ore("Celestite", r, 1, 10, 17, .95f, OreShape.Geode, 0x8AC4F0, 0x8A7E70, 0, .88f),
                Ore("Tanzanite", e, 1, 7, 47, .9f, OreShape.Cut, 0x4438D8, 0x8E6AF0, 0, .93f),
                Ore("Alexandrite", e, 1, 6, 57, .75f, OreShape.Cut, 0x1E9A72, 0xC83A8A, 0, .93f),
                Ore("Red Beryl", e, 1, 7, 47, .85f, OreShape.Needles, 0xE01E3A, 0xFF7A7A, 0, .92f),
                Ore("Imperial Topaz", e, 1, 8, 34, .9f, OreShape.Shard, 0xFF8A3A, 0xFFC48A, 0, .92f),
                Ore("Fire Opal", e, 1, 8, 34, 1, OreShape.Nugget, 0xFF5A1E, 0xFFD23A, 0, .9f),
                Ore("Star Sapphire", e, 1, 7, 49, .7f, OreShape.Star, 0x3A62E0, 0xBCD0FF, 0, .92f),
                Ore("Benitoite", e, 1, 6, 50, .85f, OreShape.Star, 0x2A5AF0, 0x7ADCFF, 0, .93f),
                Ore("Black Opal", e, 1, 8, 46, 1, OreShape.Nugget, 0x1E2438, 0x3AE0B0, 0, .92f),
                Ore("Rhodium", e, 2, 11, 28, .05f, OreShape.Cubes, 0xE8ECF4, 0xB8C0D0, .95f, .92f),
                Ore("Neon Tourmaline", e, 1, 6, 57, .9f, OreShape.Needles, 0x1EE0D8, 0x8AFFF0, 0, .92f),
                Ore("Iridium", e, 2, 12, 25, .05f, OreShape.Grapes, 0xC8CCDC, 0xF4F0E4, .95f, .88f),
                Ore("Pink Diamond", l, 1, 6, 135, .75f, OreShape.Cut, 0xFFA8D0, 0xFFE0F0, .1f, .97f),
                Ore("Blue Diamond", l, 1, 6, 141, .75f, OreShape.Cut, 0x4A9AFF, 0xC0E4FF, .1f, .97f),
                Ore("Painite", l, 1, 7, 110, .8f, OreShape.Star, 0xA82A1E, 0xFF8A4A, 0, .93f),
                Ore("Star Glass", l, 1, 9, 76, .95f, OreShape.Plates, 0x5AE06A, 0xC8FFB0, 0, .95f),
                Ore("Void Shard", l, 2, 10, 74, .7f, OreShape.Needles, 0x1A1030, 0xA03AFF, .1f, .93f),
                Ore("Frozen Lightning", l, 1, 8, 99, 1, OreShape.Star, 0xBCE8FF, 0xFFF6A0, 0, .95f),
                Ore("Phoenix Geode", l, 2, 12, 58, .85f, OreShape.Geode, 0xFF6A1E, 0x4A2A28, 0, .93f)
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

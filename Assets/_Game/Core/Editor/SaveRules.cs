using System;
using System.IO;
using UnityEditor;

namespace MineYourBusiness.Core.EditorTools
{
    // The saves of the players hold numbers and lie in a folder named after the company and the game. Whoever changes one
    // of these breaks every save there is, so TestPlayerBuild asks here first and stops. Adding at the end is fine: then
    // add it here too. Something that has to change anyway needs code that moves the old saves over first.
    public static class SaveRules
    {
        private const string Company = "DefaultCompany", Product = "Mine Your Business";
        private const string Things = "Ore|Crystal|Cart|Backpack|Trolley|Goods", Holds = "Floor|Right|Left|Slot1|Slot2|Slot3|Back|Pocket";
        private const string Upgrades = "Stamina|Recovery|Speed|Health|Digging|Strength|Quiet|Lungs";
        private const string Ores =
            "Coal|Iron|Copper|Tin|Quartz|Nickel|Malachite|Amber|Amethyst|Silver|Turquoise|Garnet|Topaz|Aquamarine|Gold|Opal|Sapphire|Ruby|Emerald|Platinum|Uranium|" +
            "Meteorite|Diamond|Black Diamond|Heart of the Mountain|Galena|Fool's Gold|Rock Salt|Gypsum|Mica|Hematite|Limonite|Bauxite|Graphite|Sulfur|Flint|Calcite|" +
            "Feldspar|Zinc|Lead|Magnetite|Serpentine|Talc|Jasper|Desert Rose|Cobalt|Titanium|Tungsten|Chromite|Cinnabar|Obsidian|Azurite|Fluorite|Carnelian|Onyx|" +
            "Agate|Moonstone|Rose Quartz|Smoky Quartz|Citrine|Rhodonite|Sodalite|Tiger's Eye|Bismuth|Grape Agate|Lapis Lazuli|Jade|Peridot|Zircon|Tourmaline|Spinel|" +
            "Kunzite|Rhodochrosite|Sunstone|Labradorite|Iolite|Morganite|Rutile|Electrum|Palladium|Amazonite|Celestite|Tanzanite|Alexandrite|Red Beryl|" +
            "Imperial Topaz|Fire Opal|Star Sapphire|Benitoite|Black Opal|Rhodium|Neon Tourmaline|Iridium|Pink Diamond|Blue Diamond|Painite|Star Glass|Void Shard|" +
            "Frozen Lightning|Phoenix Geode";

        [MenuItem("Mine Your Business/Check save rules")]
        public static void Check()
        {
            if (PlayerSettings.companyName != Company || PlayerSettings.productName != Product)
                throw new InvalidOperationException("SaveRules: the company or product name has changed. The game would look for its saves and settings in another folder.");
            Same("SavedKind", Things, Enum.GetNames(typeof(SavedKind)));
            Same("SavedHold", Holds, Enum.GetNames(typeof(SavedHold)));
            Same("Upgrade", Upgrades, Enum.GetNames(typeof(Upgrade)));
            Same("OreCatalog", Ores, Array.ConvertAll(OreCatalog.Main.types, type => type.name));
        }

        private static void Same(string what, string before, string[] now)
        {
            string[] names = before.Split('|');
            for (int i = 0; i < names.Length; i++)
                if (i >= now.Length || now[i] != names[i])
                    throw new InvalidOperationException("SaveRules: " + what + " " + i + " was " + names[i] + " and is " + (i < now.Length ? now[i] : "gone") + ". Old saves would hold something else.");
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace MineYourBusiness.World
{
    // Add to the MinerCharacter object. Mesh names are "Slot_Variant" (Hat_MinerHelmet), so new
    // parts exported with the same naming show up here without touching this code.
    // Networking: the owner asks the host to change the look, the host stores GetCode()
    // in a NetworkVariable and every client calls ApplyCode().
    public class CharacterCustomizer : MonoBehaviour
    {
        public const string None = "";

        public static readonly string[] Slots =
        {
            "Eyes", "Mouth", "Hair", "Beard", "Hat", "Eyewear", "Top", "Vest",
            "Bottom", "Shoes", "Gloves", "Back", "Belt", "Neck"
        };

        // Saved codes depend on this order. Add new presets at the end.
        public static readonly string[] Presets =
        {
            "Eyes_Sleepy,Mouth_GapTooth,Hair_Balding,Beard_Mustache,,,Top_TankTop,,Bottom_TrackPants,Shoes_SocksSandals,,,,Neck_GoldChain;6B4A2F;EAB28C;1",
            "Eyes_Angry,Mouth_Grumpy,,Beard_Full,Hat_MinerHelmet,,Top_Flannel,Vest_HiVis,Bottom_Jeans,Shoes_WorkBoots,Gloves_Work,,Belt_ToolBelt,;B5562A;E2A27C;0",
            "Eyes_Crazy,Mouth_GoldTooth,Hair_Mohawk,,,Eyewear_EyePatch,Top_TShirt,,Bottom_Overalls,Shoes_Wellies,Gloves_Work,Back_Backpack,Belt_Dynamite,;3FAE5A;8A5A3C;-1",
            "Eyes_Normal,Mouth_GoldTooth,Hair_Bun,Beard_Goatee,,Eyewear_Sunglasses,Top_Suit,,Bottom_TrackPants,Shoes_DressShoes,,,,Neck_Scarf;1F1A18;C98D64;0"
        };

        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [SerializeField, Range(0, 3)] private int startPreset = 1;

        private readonly Dictionary<string, SkinnedMeshRenderer> parts = new Dictionary<string, SkinnedMeshRenderer>();
        private readonly Dictionary<string, string> worn = new Dictionary<string, string>();
        private MaterialPropertyBlock block;
        private Color hairColor;
        private Color skinColor;
        private float build;
        private bool ready;

        private void Awake()
        {
            Init();
            if (worn.Count == 0) ApplyCode(Presets[startPreset]);
        }

        public List<string> GetVariants(string slot)
        {
            Init();
            var result = new List<string>();
            foreach (string part in parts.Keys)
                if (part.StartsWith(slot + "_", StringComparison.Ordinal)) result.Add(part);
            result.Sort(StringComparer.Ordinal);
            return result;
        }

        // part: full mesh name, e.g. "Hat_Crown", or None to take the slot off.
        public void SetPart(string slot, string part)
        {
            Init();
            worn[slot] = parts.ContainsKey(part) && part.StartsWith(slot + "_", StringComparison.Ordinal) ? part : None;
            RefreshVisibility();
        }

        public void SetHairColor(Color color)
        {
            Init();
            hairColor = color;
            Tint("Hair", color);
        }

        public void SetSkinColor(Color color)
        {
            Init();
            skinColor = color;
            Tint("Skin", color);
        }

        // Main colour of one part (materials named "Tint_...").
        public void SetPartColor(string part, Color color)
        {
            Init();
            Tint("Tint_" + part, color);
        }

        // -1 thin, 0 normal, 1 fat
        public void SetBuild(float value)
        {
            Init();
            build = Mathf.Clamp(value, -1f, 1f);
            SetShape("Fat", Mathf.Max(0f, build));
            SetShape("Thin", Mathf.Max(0f, -build));
        }

        public void SetBigHead(float value) => SetShape("BigHead", Mathf.Clamp01(value));

        // "part,part,...;hair;skin;build". Fits FixedString512Bytes.
        // Part tints and BigHead are not included.
        public string GetCode()
        {
            Init();
            var names = new string[Slots.Length];
            for (int i = 0; i < Slots.Length; i++) names[i] = Worn(Slots[i]);
            return string.Join(",", names) + ";" + ColorUtility.ToHtmlStringRGB(hairColor) + ";"
                + ColorUtility.ToHtmlStringRGB(skinColor) + ";"
                + build.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        }

        // Returns false and changes nothing when the code is malformed (it may come from another player).
        public bool ApplyCode(string code)
        {
            Init();
            string[] fields = (code ?? "").Split(';');
            if (fields.Length != 4) return false;
            string[] names = fields[0].Split(',');
            if (names.Length != Slots.Length
                || !ColorUtility.TryParseHtmlString("#" + fields[1], out Color hair)
                || !ColorUtility.TryParseHtmlString("#" + fields[2], out Color skin)
                || !float.TryParse(fields[3], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float newBuild)) return false;

            for (int i = 0; i < Slots.Length; i++)
                worn[Slots[i]] = parts.ContainsKey(names[i]) && names[i].StartsWith(Slots[i] + "_", StringComparison.Ordinal)
                    ? names[i] : None;
            RefreshVisibility();
            SetHairColor(hair);
            SetSkinColor(skin);
            SetBuild(newBuild);
            return true;
        }

        private void Init()
        {
            if (ready) return;
            ready = true;
            block = new MaterialPropertyBlock();
            foreach (SkinnedMeshRenderer part in GetComponentsInChildren<SkinnedMeshRenderer>(true))
                parts[part.name] = part;
        }

        private string Worn(string slot) => worn.TryGetValue(slot, out string part) ? part : None;

        private void RefreshVisibility()
        {
            string top = Worn("Top");
            string bottom = Worn("Bottom");
            string hair = Worn("Hair");

            // Tall hair would stick out of a hat. Leave only what shows below the brim.
            if (Worn("Hat") != None)
            {
                if (hair == "Hair_Mohawk") hair = None;
                else if (hair == "Hair_Short" || hair == "Hair_Afro" || hair == "Hair_Bun") hair = "Hair_Balding";
            }

            foreach (KeyValuePair<string, SkinnedMeshRenderer> part in parts)
            {
                string slot = part.Key.Split('_')[0];
                bool visible;
                switch (part.Key)
                {
                    // Skin fully covered by clothes is hidden, so it never pokes through.
                    case "Body_Head": visible = true; break;
                    case "Body_Torso": visible = top == None; break;
                    case "Body_Arms": visible = top == None || top == "Top_TShirt" || top == "Top_TankTop"; break;
                    case "Body_Hands": visible = Worn("Gloves") == None; break;
                    case "Body_Legs": visible = bottom == None || bottom == "Bottom_Shorts" || Worn("Shoes") == None; break;
                    default: visible = part.Key == (slot == "Hair" ? hair : Worn(slot)); break;
                }
                part.Value.gameObject.SetActive(visible);
            }
        }

        private void Tint(string materialName, Color color)
        {
            foreach (SkinnedMeshRenderer part in parts.Values)
            {
                Material[] materials = part.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null || materials[i].name != materialName) continue;
                    part.GetPropertyBlock(block, i);
                    block.SetColor(BaseColor, color);
                    part.SetPropertyBlock(block, i);
                }
            }
        }

        private void SetShape(string shape, float value)
        {
            Init();
            foreach (SkinnedMeshRenderer part in parts.Values)
            {
                int index = part.sharedMesh.GetBlendShapeIndex(shape);
                if (index >= 0) part.SetBlendShapeWeight(index, value * 100f);
            }
        }
    }
}

using System.Linq;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

namespace MineYourBusiness.Monsters.EditorTools
{
    internal static class BriarSetup
    {
        private const string Root = "Assets/_Game/Monsters/";
        public static void Check()
        {
            Build();
            EditorApplication.delayCall += Player.EditorTools.CaveEncounterTest.Run;
        }

        public static void Build()
        {
            const string data = Root+"Data/BriarSettings.asset";
            const string path = Root+"Prefabs/BriarRing.prefab";
            var settings = AssetDatabase.LoadAssetAtPath<BriarSettings>(data);
            if (!settings)
            {
                settings = ScriptableObject.CreateInstance<BriarSettings>();
                settings.sounds = AssetDatabase.LoadAssetAtPath<MonsterSettings>(Root+"Data/MonsterSettings.asset");
                AssetDatabase.CreateAsset(settings,data);
            }
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(settings);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!prefab)
            {
                var root = new GameObject("BriarRing");
                root.AddComponent<NetworkObject>();
                var ring = root.AddComponent<BriarRing>();
                ring.rules = settings;
                ring.shader = Shader.Find("Mine Your Business/Briar");
                if (!ring.shader || !settings.sounds) throw new System.Exception("Missing Briar assets");
                prefab = PrefabUtility.SaveAsPrefabAsset(root,path);
                Object.DestroyImmediate(root);
                EditorUtility.SetDirty(prefab.GetComponent<NetworkObject>());
                AssetDatabase.SaveAssetIfDirty(prefab);
            }
            else
            {
                using var edit = new PrefabUtility.EditPrefabContentsScope(path);
                edit.prefabContentsRoot.GetComponent<BriarRing>().shader = Shader.Find("Mine Your Business/Briar");
            }
            var pools = Resources.Load<CaveEncounterSettings>("CaveEncounterSettings");
            GameObject[] With(GameObject[] cave) => cave.Contains(prefab) ? cave : cave.Append(prefab).ToArray();
            pools.rustyVeinMonsters = With(pools.rustyVeinMonsters);
            pools.fungalHollowMonsters = With(pools.fungalHollowMonsters);
            pools.floodedShaftMonsters = With(pools.floodedShaftMonsters);
            EditorUtility.SetDirty(pools);
            AssetDatabase.SaveAssetIfDirty(pools);
            Debug.Log("BRIAR setup ready");
        }
    }
}

using System;
using System.Linq;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MineYourBusiness.Monsters.EditorTools
{
    // Makes the settings and the prefab of the petrified miners and puts them into the pool of every cave.
    // Safe to run again. Batch mode: -executeMethod MineYourBusiness.Monsters.EditorTools.PetrifiedSetup.Build
    public static class PetrifiedSetup
    {
        private const string Root = "Assets/_Game/Monsters/";

        [MenuItem("Mine Your Business/Build petrified miners")]
        public static void Build()
        {
            const string data = Root + "Data/PetrifiedSettings.asset", path = Root + "Prefabs/Petrified.prefab";
            var settings = AssetDatabase.LoadAssetAtPath<PetrifiedSettings>(data);
            if (!settings)
            {
                settings = ScriptableObject.CreateInstance<PetrifiedSettings>();
                settings.sounds = AssetDatabase.LoadAssetAtPath<MonsterSettings>(Root + "Data/MonsterSettings.asset");
                AssetDatabase.CreateAsset(settings, data);
            }
            var shader = Shader.Find("Mine Your Business/Briar");
            if (!shader || !settings.sounds) throw new Exception("Petrified: the shader or the sounds are missing");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!prefab)
            {
                var root = new GameObject("Petrified");
                root.AddComponent<NetworkObject>();
                var colony = root.AddComponent<Petrified>();
                colony.rules = settings;
                colony.shader = shader;
                prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
                Object.DestroyImmediate(root);
                // Once more, now that the file has an id: the network needs it in the prefab.
                EditorUtility.SetDirty(prefab.GetComponent<NetworkObject>());
                AssetDatabase.SaveAssetIfDirty(prefab);
            }
            var pools = Resources.Load<CaveEncounterSettings>("CaveEncounterSettings");
            pools.rustyVeinMonsters = With(pools.rustyVeinMonsters, prefab);
            pools.fungalHollowMonsters = With(pools.fungalHollowMonsters, prefab);
            pools.floodedShaftMonsters = With(pools.floodedShaftMonsters, prefab);
            EditorUtility.SetDirty(pools);
            AssetDatabase.SaveAssetIfDirty(pools);
            Debug.Log("PETRIFIED setup ready");
        }

        private static GameObject[] With(GameObject[] pool, GameObject prefab) =>
            pool.Contains(prefab) ? pool : pool.Append(prefab).ToArray();
    }
}

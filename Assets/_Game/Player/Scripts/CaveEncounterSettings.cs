using UnityEngine;
using CaveTest;
using MineYourBusiness.Core;
using Unity.Netcode;
using System.Collections.Generic;

namespace MineYourBusiness.Player
{
    public sealed class CaveEncounterSettings : MonsterPool
    {
        public GameObject monsterPrefab;
        [Tooltip("Monster prefabs available in each cave. Empty pools use the legacy prefab.")]
        public GameObject[] rustyVeinMonsters = new GameObject[0];
        public GameObject[] fungalHollowMonsters = new GameObject[0];
        public GameObject[] floodedShaftMonsters = new GameObject[0];
        [Min(30)] public float safeDistance = 30;
        [Min(2)] public int minTunnels = 2;
        [Min(1)] public float stepDistance = 1.65f;
        public float walkRadius = 6;
        public float runRadius = 12;

        [Header("Spider colony")]
        [Range(3, 4)] public int minPits = 3, maxPits = 4;
        [Min(.5f)] public float grabRadius = 2.85f;
        [Min(.1f)] public float chaseSpeed = 5.3f;
        [Min(0)] public float emergeSeconds = .28f;
        [Min(.5f)] public float chaseRadius = 6.5f;
        [Min(.5f)] public float chaseSeconds = 2.4f;
        [Min(.1f)] public float contactRadius = .36f;
        [Min(.5f)] public float pullSeconds = 2.55f;
        [Min(0)] public float extraDragSeconds = 1.65f;
        [Min(.1f)] public float rescueSeconds = .55f;
        [Min(.5f)] public float rescueRadius = 2.3f;
        [Min(.1f)] public float riseSeconds = .65f;
        [Min(0)] public float rescueGraceSeconds = 3;
        [Min(.2f)] public float darknessSeconds = 1.65f;
        [Min(.35f)] public float ejectSeconds = .8f;
        [Min(1)] public float scatterSeconds = 2.4f;
        [Min(.5f)] public float venomInterval = 4f;
        [Min(.2f)] public float selfSeconds = 2.25f, helpSeconds = .8f;

        public IEnumerable<GameObject> MonstersFor(CaveType type)
        {
            GameObject[] pool = type switch
            {
                CaveType.RustyVein => rustyVeinMonsters,
                CaveType.FungalHollow => fungalHollowMonsters,
                CaveType.FloodedShaft => floodedShaftMonsters,
                _ => null
            };
            var seen = new HashSet<GameObject>();
            if (pool != null)
                foreach (var prefab in pool)
                    if (IsMonsterPrefab(prefab) && seen.Add(prefab)) yield return prefab;
            if (seen.Count == 0 && IsMonsterPrefab(monsterPrefab)) yield return monsterPrefab;
        }

        public override IEnumerable<GameObject> PrefabsFor(int caveType) => MonstersFor((CaveType)caveType);
        public override GameObject Roll(int caveType) => RollMonster((CaveType)caveType);

        private static bool IsMonsterPrefab(GameObject prefab) =>
            prefab && prefab.GetComponent<NetworkObject>();

        public GameObject RollMonster(CaveType type)
        {
            GameObject chosen = null;
            int count = 0;
            foreach (var prefab in MonstersFor(type))
                if (Random.Range(0, ++count) == 0) chosen = prefab;
            return chosen;
        }
    }
}

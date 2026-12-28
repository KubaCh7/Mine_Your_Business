using UnityEngine;

namespace MineYourBusiness.Player
{
    public sealed class CaveEncounterSettings : ScriptableObject
    {
        public GameObject monsterPrefab;
        [Min(30)] public float safeDistance = 30;
        [Min(2)] public int minTunnels = 2;
        [Min(1)] public float stepDistance = 1.65f;
        public float walkRadius = 6;
        public float runRadius = 12;
    }
}

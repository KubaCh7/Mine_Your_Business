using System.Collections.Generic;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // Which monsters live in which cave. The host draws one entry for a trip (CaveMonster). Core knows an entry only
    // as a network prefab. The list itself belongs to the monsters: Player/Resources/CaveEncounterSettings.asset.
    public abstract class MonsterPool : ScriptableObject
    {
        // Every prefab of that cave, each once. caveType is the number the train carries (ITrain.CaveType).
        public abstract IEnumerable<GameObject> PrefabsFor(int caveType);
        // One of them, all equally likely. Null for an empty pool.
        public abstract GameObject Roll(int caveType);
    }
}

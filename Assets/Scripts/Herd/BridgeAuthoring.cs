using Unity.Entities;
using UnityEngine;

namespace Esc.Herd
{
    // Висит в подсцене HerdSubScene на синглтоне PrefabHolder.
    // Запекает все три компонента моста на одну и ту же Entity (вместе с PrefabsHolder из PrefabHolderAuthoring).
    public class BridgeAuthoring : MonoBehaviour
    {
        class BridgeBaker : Baker<BridgeAuthoring>
        {
            public override void Bake(BridgeAuthoring authoring)
            {
                // TransformUsageFlags.None — этому синглтону не нужны компоненты позиции/трансформа.
                Entity entity = GetEntity(TransformUsageFlags.None);
                AddComponent(entity, new ShepherdInput());
                AddComponent(entity, new HerdHudData());
                AddComponent(entity, new FlockCleared());
            }
        }
    }
}

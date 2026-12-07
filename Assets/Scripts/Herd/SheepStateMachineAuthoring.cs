using Unity.Entities;
using UnityEngine;

namespace Esc.Herd
{
    public class SheepStateMachineAuthoring : MonoBehaviour
    {
        class SheepStateMachineBaker : Baker<SheepStateMachineAuthoring>
        {
            public override void Bake(SheepStateMachineAuthoring authoring)
            {
                Entity entity = GetEntity(TransformUsageFlags.Dynamic);

                AddComponent<SheepGoToPenState>(entity);
                AddComponent<SheepFollowShepherdState>(entity);
                AddComponent<SheepRestState>(entity);

                SetComponentEnabled<SheepGoToPenState>(entity, true);
                SetComponentEnabled<SheepFollowShepherdState>(entity, false);
                SetComponentEnabled<SheepRestState>(entity, false);
            }
        }
    }
}

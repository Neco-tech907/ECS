using Unity.Entities;
using UnityEngine;

namespace Esc.Herd
{
    // [ШАГ 5 — ЗАПЕКАНИЕ СОСТОЯНИЙ НА ОВЦУ]
    // Висит на префабе Sheep.prefab и овцах подсцены.
    // Запекает на каждую овцу сразу все 3 тега состояний, чтобы потом не делать структурных изменений,
    // но включает только стартовое состояние — SheepGoToPenState.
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

                // В каждый момент времени должен быть включён ровно один тег состояния.
                SetComponentEnabled<SheepGoToPenState>(entity, true);
                SetComponentEnabled<SheepFollowShepherdState>(entity, false);
                SetComponentEnabled<SheepRestState>(entity, false);
                // -> Теперь открываем SheepStateMachineSystems.cs — там логика всех трёх состояний и переходы между ними.
            }
        }
    }
}

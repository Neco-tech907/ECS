using Unity.Entities;
using UnityEngine;

namespace Esc.Herd
{
    // [ШАГ 4А — БЕЙКЕР СТАРТОВОГО СОСТОЯНИЯ АНИМАЦИИ]
    // Вешается на Sheep.prefab и задаёт начальный клип (Walk), время 0 и скорость воспроизведения 1.
    public class AnimationStateAuthoring : MonoBehaviour
    {
        public int InitialClipID = SheepAnimationClipId.Walk;
        public float InitialSpeed = 1f;

        public class Baker : Baker<AnimationStateAuthoring>
        {
            public override void Bake(AnimationStateAuthoring authoring)
            {
                Entity entity = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent(entity, new SheepAnimationState
                {
                    CurrentClipID = authoring.InitialClipID,
                    Time = 0f,
                    Speed = authoring.InitialSpeed > 0f ? authoring.InitialSpeed : 1f
                });
            }
        }
    }
}

using Unity.Entities;
using UnityEngine;

namespace Esc.Herd
{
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

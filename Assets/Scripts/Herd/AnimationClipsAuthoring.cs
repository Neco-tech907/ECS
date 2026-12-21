using System.Collections.Generic;
using Latios.Authoring;
using Latios.Kinemation;
using Latios.Kinemation.Authoring;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace Esc.Herd
{
    public class AnimationClipsAuthoring : MonoBehaviour
    {
        public List<AnimationClip> Clips = new List<AnimationClip>();
    }

    [TemporaryBakingType]
    public struct AnimationClipsSmartBakeItem : ISmartBakeItem<AnimationClipsAuthoring>
    {
        private SmartBlobberHandle<SkeletonClipSetBlob> _blob;

        public bool Bake(AnimationClipsAuthoring authoring, IBaker baker)
        {
            if (authoring.Clips == null || authoring.Clips.Count == 0)
                return false;

            Animator animator = baker.GetComponent<Animator>();
            if (animator == null)
                animator = baker.GetComponentInChildren<Animator>();

            if (animator == null)
                return false;

            Entity entity = baker.GetEntity(TransformUsageFlags.Dynamic);
            baker.AddComponent<AnimationClipsHolder>(entity);

            var clips = new NativeArray<SkeletonClipConfig>(authoring.Clips.Count, Allocator.Temp);
            for (int i = 0; i < authoring.Clips.Count; i++)
            {
                AnimationClip clip = authoring.Clips[i];
                if (clip == null)
                    return false;

                clips[i] = new SkeletonClipConfig
                {
                    clip = clip,
                    settings = SkeletonClipCompressionSettings.kDefaultSettings.WithRootMotionOverride(false),
                    events = clip.ExtractKinemationClipEvents(Allocator.Temp)
                };
            }

            _blob = baker.RequestCreateBlobAsset(animator, clips);
            return true;
        }

        public void PostProcessBlobRequests(EntityManager entityManager, Entity entity)
        {
            entityManager.SetComponentData(entity, new AnimationClipsHolder
            {
                AnimationsReference = _blob.Resolve(entityManager)
            });
        }
    }

    public class AnimationClipsBaker : SmartBaker<AnimationClipsAuthoring, AnimationClipsSmartBakeItem>
    {
    }
}

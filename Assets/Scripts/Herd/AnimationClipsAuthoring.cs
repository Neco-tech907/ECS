using System.Collections.Generic;
using Latios.Authoring;
using Latios.Kinemation;
using Latios.Kinemation.Authoring;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace Esc.Herd
{
    // [ШАГ 3 — ЗАПЕКАНИЕ КЛИПОВ В BLOB ЧЕРЕЗ SMARTBLOBBER]
    // Вешается на префаб Sheep.prefab рядом с Animator (у Animator задан только Avatar скелета, Controller = None).
    // В инспекторе сюда сложены 4 клипа: 0 = Idle, 1 = Walk, 2 = Run, 3 = Eating (все с Anim. Compression = Off).
    public class AnimationClipsAuthoring : MonoBehaviour
    {
        public List<AnimationClip> Clips = new List<AnimationClip>();
    }

    // SmartBlobber от Latios — «чёрный ящик», в который мы передаём Animator и массив AnimationClip,
    // а на этапе запекания он сам строит готовый сжатый SkeletonClipSetBlob со всеми кривыми костей.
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

            // Готовим конфигурации клипов (отключаем root motion, т.к. движением управляет наша ECS-физика).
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

            // Запрашиваем асинхронное создание Blob-ассета у Latios SmartBlobber.
            _blob = baker.RequestCreateBlobAsset(animator, clips);
            return true;
        }

        // Когда SmartBlobber закончит сборку Blob, записываем готовую ссылку в AnimationClipsHolder на Entity.
        public void PostProcessBlobRequests(EntityManager entityManager, Entity entity)
        {
            entityManager.SetComponentData(entity, new AnimationClipsHolder
            {
                AnimationsReference = _blob.Resolve(entityManager)
            });
            // -> Дальше мельком показываем AnimationStateAuthoring.cs и AnimationTransitionAuthoring.cs (бейкеры старта и переходов).
        }
    }

    public class AnimationClipsBaker : SmartBaker<AnimationClipsAuthoring, AnimationClipsSmartBakeItem>
    {
    }
}

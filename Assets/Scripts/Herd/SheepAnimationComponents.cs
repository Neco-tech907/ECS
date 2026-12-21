using Latios.Kinemation;
using Unity.Burst;
using Unity.Entities;

namespace Esc.Herd
{
    // [ШАГ 2 — ECS-КОМПОНЕНТЫ АНИМАЦИИ И ПЛАВНЫХ ПЕРЕХОДОВ]
    // Все данные анимации — чистые unmanaged-структуры (IComponentData), без managed-компонентов.

    // Индексы 4 запечённых клипов овцы в общем Blob-ассете.
    public static class SheepAnimationClipId
    {
        public const int Idle = 0;
        public const int Walk = 1;
        public const int Run = 2;
        public const int Eating = 3;
    }

    // Альтернатива AnimationClip (который класс): ссылка на статический Blob с позами и таймингами всех клипов.
    // Запекается один раз через Latios SmartBlobber и разделяется между всеми овцами.
    public struct AnimationClipsHolder : IComponentData
    {
        public BlobAssetReference<SkeletonClipSetBlob> AnimationsReference;
    }

    // Текущее состояние проигрывания: какой клип сейчас идёт, на каком времени и с какой скоростью.
    public struct SheepAnimationState : IComponentData
    {
        public int CurrentClipID;
        public float Time;
        public float Speed;
    }

    // Данные текущего плавного перехода между анимациями (чтобы не было резкого скачка за 1 кадр).
    // NeedsStart = 1 срабатывает ровно один раз в момент старта перехода (запускает инерционное смешивание) и сразу сбрасывается.
    // Active = 1 показывает, что переход сейчас идёт, пока Elapsed не дойдёт до Duration.
    public struct AnimationTransition : IComponentData
    {
        public int TargetClipID;
        public float TargetTime;
        public float Duration;
        public float Elapsed;
        public byte Active;
        public byte NeedsStart;
    }

    public struct TransitionInfo
    {
        public int TargetClipID;
        public float TargetTime;
        public float Duration;
    }

    // Burst-утилита, чтобы любая система могла удобно запустить плавный переход к новому клипу.
    [BurstCompile]
    public static class AnimationUtilities
    {
        [BurstCompile]
        public static void StartAnimationTransition(
            in TransitionInfo transitionInfo,
            in SheepAnimationState currentState,
            ref AnimationTransition transition)
        {
            // Если этот клип уже играет (или мы уже в процессе перехода именно к нему) — ничего не перезапускаем.
            if (transition.Active == 0 && transitionInfo.TargetClipID == currentState.CurrentClipID)
                return;

            if (transition.Active == 1 && transitionInfo.TargetClipID == transition.TargetClipID)
                return;

            transition.Active = 1;
            transition.NeedsStart = 1;
            transition.Elapsed = 0f;
            transition.Duration = transitionInfo.Duration;
            transition.TargetClipID = transitionInfo.TargetClipID;
            transition.TargetTime = transitionInfo.TargetTime;
            // -> Дальше открываем AnimationClipsAuthoring.cs: как список обычных AnimationClip запекается в Blob через SmartBlobber.
        }
    }
}

using Latios.Kinemation;
using Unity.Burst;
using Unity.Entities;

namespace Esc.Herd
{
    public static class SheepAnimationClipId
    {
        public const int Idle = 0;
        public const int Walk = 1;
        public const int Run = 2;
        public const int Eating = 3;
    }

    public struct AnimationClipsHolder : IComponentData
    {
        public BlobAssetReference<SkeletonClipSetBlob> AnimationsReference;
    }

    public struct SheepAnimationState : IComponentData
    {
        public int CurrentClipID;
        public float Time;
        public float Speed;
    }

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

    [BurstCompile]
    public static class AnimationUtilities
    {
        [BurstCompile]
        public static void StartAnimationTransition(
            in TransitionInfo transitionInfo,
            in SheepAnimationState currentState,
            ref AnimationTransition transition)
        {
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
        }
    }
}

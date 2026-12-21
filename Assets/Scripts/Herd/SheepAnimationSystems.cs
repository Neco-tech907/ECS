using Latios.Kinemation;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

namespace Esc.Herd
{
    [BurstCompile]
    [UpdateAfter(typeof(SheepRestStateSystem))]
    public partial struct SheepStateAnimationSystem : ISystem
    {
        private EntityQuery _query;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _query = SystemAPI.QueryBuilder()
                .WithAll<SheepTag, AnimationClipsHolder, SheepAnimationState, AnimationTransition, PhysicsVelocity>()
                .WithPresent<SheepGoToPenState, SheepFollowShepherdState, SheepRestState>()
                .WithDisabled<Dead>()
                .Build();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var job = new SheepStateAnimationJob();
            state.Dependency = job.ScheduleParallel(_query, state.Dependency);
        }
    }

    [BurstCompile]
    public partial struct SheepStateAnimationJob : IJobEntity
    {
        [BurstCompile]
        public void Execute(
            in AnimationClipsHolder clipsHolder,
            ref SheepAnimationState animationState,
            ref AnimationTransition transition,
            in PhysicsVelocity velocity,
            EnabledRefRO<SheepGoToPenState> goToPenState,
            EnabledRefRO<SheepFollowShepherdState> followShepherdState,
            EnabledRefRO<SheepRestState> restState)
        {
            if (!clipsHolder.AnimationsReference.IsCreated)
                return;

            int clipCount = clipsHolder.AnimationsReference.Value.clips.Length;
            if (clipCount == 0)
                return;

            float horizontalSpeedSq = math.lengthsq(velocity.Linear.xz);
            bool isMoving = horizontalSpeedSq > 0.05f;

            int desiredClip;
            float desiredSpeed;
            float blendDuration;

            if (restState.ValueRO)
            {
                desiredClip = clipCount > SheepAnimationClipId.Eating
                    ? SheepAnimationClipId.Eating
                    : SheepAnimationClipId.Idle;
                desiredSpeed = 1f;
                blendDuration = 0.35f;
            }
            else if (followShepherdState.ValueRO)
            {
                if (isMoving)
                {
                    desiredClip = SheepAnimationClipId.Run;
                    desiredSpeed = 1.15f;
                    blendDuration = 0.2f;
                }
                else
                {
                    desiredClip = SheepAnimationClipId.Idle;
                    desiredSpeed = 1f;
                    blendDuration = 0.25f;
                }
            }
            else if (goToPenState.ValueRO && isMoving)
            {
                desiredClip = SheepAnimationClipId.Walk;
                desiredSpeed = 1.1f;
                blendDuration = 0.25f;
            }
            else
            {
                desiredClip = SheepAnimationClipId.Idle;
                desiredSpeed = 1f;
                blendDuration = 0.25f;
            }

            desiredClip = math.clamp(desiredClip, 0, clipCount - 1);
            animationState.Speed = desiredSpeed;

            var transitionInfo = new TransitionInfo
            {
                TargetClipID = desiredClip,
                TargetTime = 0f,
                Duration = blendDuration
            };

            AnimationUtilities.StartAnimationTransition(in transitionInfo, in animationState, ref transition);
        }
    }

    [BurstCompile]
    [UpdateAfter(typeof(SheepStateAnimationSystem))]
    public partial struct SheepAnimationPlayerSystem : ISystem
    {
        private EntityQuery _query;
        private float _previousDeltaTime;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _previousDeltaTime = 1f / 60f;
            _query = SystemAPI.QueryBuilder()
                .WithAll<
                    AnimationClipsHolder,
                    SheepAnimationState,
                    AnimationTransition,
                    LocalToWorld,
                    OptimizedSkeletonHierarchyBlobReference,
                    OptimizedSkeletonState,
                    OptimizedBoneTransform>()
                .WithAll<
                    OptimizedBoneInertialBlendState,
                    DependentSkinnedMesh>()
                .Build();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float dt = SystemAPI.Time.DeltaTime;
            float prevDt = math.max(_previousDeltaTime, 1e-4f);

            var job = new AnimationPlayerJob
            {
                DeltaTime = dt,
                PreviousDeltaTime = prevDt
            };
            state.Dependency = job.ScheduleParallel(_query, state.Dependency);

            if (dt > 1e-5f)
                _previousDeltaTime = dt;
        }
    }

    [BurstCompile]
    public partial struct AnimationPlayerJob : IJobEntity
    {
        public float DeltaTime;
        public float PreviousDeltaTime;

        [BurstCompile]
        public void Execute(
            in AnimationClipsHolder animationClips,
            ref SheepAnimationState animationState,
            ref AnimationTransition transition,
            in LocalToWorld localToWorld,
            RefRO<OptimizedSkeletonHierarchyBlobReference> hierarchy,
            RefRW<OptimizedSkeletonState> skeletonState,
            DynamicBuffer<OptimizedBoneTransform> boneTransforms,
            DynamicBuffer<OptimizedBoneInertialBlendState> inertialBlendStates,
            DynamicBuffer<DependentSkinnedMesh> dependentSkinnedMeshes)
        {
            if (!animationClips.AnimationsReference.IsCreated)
                return;

            ref var clipSet = ref animationClips.AnimationsReference.Value;
            int clipCount = clipSet.clips.Length;
            if (clipCount == 0)
                return;

            var skeleton = new OptimizedSkeletonAspect(
                in localToWorld,
                hierarchy,
                skeletonState,
                ref boneTransforms,
                ref inertialBlendStates,
                dependentSkinnedMeshes
            );

            int currentId = math.clamp(animationState.CurrentClipID, 0, clipCount - 1);
            float dt = math.max(DeltaTime, 0f);
            float speed = animationState.Speed > 0f ? animationState.Speed : 1f;

            if (transition.Active == 0 || (transition.NeedsStart == 1 && skeleton.needsHistorySync))
            {
                if (transition.Active == 1 && skeleton.needsHistorySync)
                {
                    currentId = math.clamp(transition.TargetClipID, 0, clipCount - 1);
                    animationState.CurrentClipID = currentId;
                    animationState.Time = transition.TargetTime;
                    transition.Active = 0;
                    transition.NeedsStart = 0;
                    transition.Elapsed = 0f;
                }

                ref var clip = ref clipSet.clips[currentId];
                animationState.Time += dt * speed;
                float clipTime = clip.LoopToClipTime(animationState.Time);
                clip.SamplePose(ref skeleton, clipTime, 1f);
                skeleton.EndSamplingAndSync();
                return;
            }

            int targetId = math.clamp(transition.TargetClipID, 0, clipCount - 1);
            transition.TargetTime += dt * speed;
            ref var targetClip = ref clipSet.clips[targetId];
            float targetClipTime = targetClip.LoopToClipTime(transition.TargetTime);
            targetClip.SamplePose(ref skeleton, targetClipTime, 1f);

            if (transition.NeedsStart == 1)
            {
                float blendDuration = math.max(transition.Duration, 0.001f);
                skeleton.StartNewInertialBlend(PreviousDeltaTime, blendDuration + dt);
                transition.NeedsStart = 0;
            }

            transition.Elapsed += dt;
            skeleton.InertialBlend(transition.Elapsed);
            skeleton.EndSamplingAndSync();

            if (transition.Elapsed >= transition.Duration || skeleton.IsFinishedWithInertialBlend(transition.Elapsed))
            {
                animationState.CurrentClipID = targetId;
                animationState.Time = transition.TargetTime;
                transition.Active = 0;
                transition.NeedsStart = 0;
                transition.Elapsed = 0f;
            }
        }
    }
}

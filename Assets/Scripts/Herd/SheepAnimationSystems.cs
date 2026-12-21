using Latios.Kinemation;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

namespace Esc.Herd
{
    // [ШАГ 5 — СИСТЕМЫ АНИМАЦИИ НА BURST И PARALLEL JOBS]
    // Вся логика воспроизведения и переходов работает полностью в unmanaged ECS на [BurstCompile] и IJobEntity (ScheduleParallel),
    // без managed-компонентов и без GameObject-анимации.

    // Система 1: связывает State Machine из 6-й практики с анимациями.
    // Запускается сразу после систем состояний (SheepRestStateSystem), смотрит активный тег состояния и скорость овцы,
    // и при смене поведения запускает плавный переход через AnimationUtilities.StartAnimationTransition.
    [BurstCompile]
    [UpdateAfter(typeof(SheepRestStateSystem))]
    public partial struct SheepStateAnimationSystem : ISystem
    {
        private EntityQuery _query;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            // WithPresent включает в выборку все 3 enableable-тега состояний независимо от того, какой из них сейчас активен.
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

            // Маппинг состояний FSM на 4 анимационных клипа + время плавного перехода:
            // Rest -> Eating (0.35 с), FollowShepherd в движении -> Run (0.20 с), GoToPen в движении -> Walk (0.25 с), стоит -> Idle (0.25 с).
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

            // Запускаем плавный переход (если этот клип ещё не играет и не является текущей целью перехода).
            var transitionInfo = new TransitionInfo
            {
                TargetClipID = desiredClip,
                TargetTime = 0f,
                Duration = blendDuration
            };

            AnimationUtilities.StartAnimationTransition(in transitionInfo, in animationState, ref transition);
        }
    }

    // Система 2: само воспроизведение поз на оптимизированном скелете и плавное инерционное смешивание (Inertial Blending).
    // Работает в SimulationSystemGroup до PresentationSystemGroup, где Kinemation отправляет матрицы костей в GPU-шейдер.
    [BurstCompile]
    [UpdateAfter(typeof(SheepStateAnimationSystem))]
    public partial struct SheepAnimationPlayerSystem : ISystem
    {
        private EntityQuery _query;
        // Запоминаем DeltaTime прошлого кадра — он нужен Latios для расчёта скоростей костей в StartNewInertialBlend.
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

        // Большое число параметров нужно, чтобы собрать структуру OptimizedSkeletonAspect —
        // через неё мы управляем всеми костями оптимизированного скелета прямо в DynamicBuffer (без Entity костей).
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

            // Ветка 1: обычный режим (перехода нет, либо первый кадр жизни скелета, пока не синхронизирована история костей).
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

                // Сдвигаем таймер, зацикливаем время клипа (LoopToClipTime), записываем позу (SamplePose)
                // и синхронизируем локальные и корневые матрицы всех костей (EndSamplingAndSync).
                ref var clip = ref clipSet.clips[currentId];
                animationState.Time += dt * speed;
                float clipTime = clip.LoopToClipTime(animationState.Time);
                clip.SamplePose(ref skeleton, clipTime, 1f);
                skeleton.EndSamplingAndSync();
                return;
            }

            // Ветка 2: активен плавный переход (Inertial Blending).
            // Сначала сэмплируем целевой (новый) клип на текущем тайминге.
            int targetId = math.clamp(transition.TargetClipID, 0, clipCount - 1);
            transition.TargetTime += dt * speed;
            ref var targetClip = ref clipSet.clips[targetId];
            float targetClipTime = targetClip.LoopToClipTime(transition.TargetTime);
            targetClip.SamplePose(ref skeleton, targetClipTime, 1f);

            // В первый кадр перехода (NeedsStart == 1) один раз вызываем StartNewInertialBlend:
            // он запоминает разницу поз и скорость движения костей из прошлых кадров старой анимации.
            if (transition.NeedsStart == 1)
            {
                float blendDuration = math.max(transition.Duration, 0.001f);
                skeleton.StartNewInertialBlend(PreviousDeltaTime, blendDuration + dt);
                transition.NeedsStart = 0;
            }

            // InertialBlend — не просто линейный Lerp, а затухающая инерционная коррекция:
            // она учитывает и положение, и скорость костей до перехода, поэтому смена выглядит естественно.
            transition.Elapsed += dt;
            skeleton.InertialBlend(transition.Elapsed);
            skeleton.EndSamplingAndSync();

            // Когда время перехода вышло (или все кости завершили сглаживание) — закрепляем новый клип как текущий.
            if (transition.Elapsed >= transition.Duration || skeleton.IsFinishedWithInertialBlend(transition.Elapsed))
            {
                animationState.CurrentClipID = targetId;
                animationState.Time = transition.TargetTime;
                transition.Active = 0;
                transition.NeedsStart = 0;
                transition.Elapsed = 0f;
            }
            // -> Дополнительно в FlockSpawnSystems.cs (DeadSheepDestroySystem) при удалении мёртвой овцы из подсцены
            // удаляются и её дочерние Child-сущности SkinnedMeshRenderer, чтобы в Kinemation не оставалось висячих ссылок.
            // -> В Play Mode показываем: овцы идут (Walk), зажимаем E -> плавно переходят в бег (Run),
            // устают -> плавно опускают голову и щиплют траву (Eating), а в Console 0 ошибок.
        }
    }
}

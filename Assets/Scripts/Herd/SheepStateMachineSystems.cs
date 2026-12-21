using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

namespace Esc.Herd
{
    // [ШАГ 6 — ЛОГИКА СОСТОЯНИЙ И ПЕРЕХОДЫ (ФИНАЛ)]
    // Здесь для каждого состояния сделана своя отдельная Burst-система и параллельная IJobEntity.
    // Фишка IEnableableComponent: каждая система в своём EntityQuery автоматически получает ТОЛЬКО тех овец,
    // у которых сейчас включён её тег состояния — никаких if/switch по всему стаду не нужно.
    // Здесь же соединяются обе части работы: состояния движения берут направление из FlowFieldUtility.SampleDirection.

    // СОСТОЯНИЕ 1: «Идти к загону» (SheepGoToPenState).
    // Переходы: стамина кончилась -> SheepRestState; зажата E -> SheepFollowShepherdState.
    [BurstCompile]
    [UpdateAfter(typeof(FlowFieldBuildSystem))]
    public partial struct SheepGoToPenStateSystem : ISystem
    {
        private EntityQuery _goToPenQuery;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<FlowFieldGrid>();
            state.RequireForUpdate<PhysicsWorldSingleton>();

            // В выборку попадают только живые овцы с ВКЛЮЧЁННЫМ тегом SheepGoToPenState.
            _goToPenQuery = SystemAPI.QueryBuilder()
                .WithAll<SheepGoToPenState, LocalTransform, PhysicsVelocity, PhysicsMass, MoveTarget, Stamina, SheepTag>()
                .WithDisabled<Dead>()
                .Build();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            Entity gridEntity = SystemAPI.GetSingletonEntity<FlowFieldGrid>();
            FlowFieldGrid grid = state.EntityManager.GetComponentData<FlowFieldGrid>(gridEntity);
            DynamicBuffer<FlowFieldCell> cells = state.EntityManager.GetBuffer<FlowFieldCell>(gridEntity, true);
            CollisionWorld collisionWorld = SystemAPI.GetSingleton<PhysicsWorldSingleton>().CollisionWorld;

            bool shepherdFollowHeld = SystemAPI.TryGetSingleton<ShepherdInput>(out ShepherdInput input) && input.FollowHeld;

            // Передаём ComponentLookup других состояний на запись (false), чтобы внутри джобы переключать их через SwitchState.
            var job = new SheepGoToPenStateJob
            {
                FollowStateLookup = SystemAPI.GetComponentLookup<SheepFollowShepherdState>(false),
                RestStateLookup = SystemAPI.GetComponentLookup<SheepRestState>(false),
                CollisionWorld = collisionWorld,
                Grid = grid,
                Cells = cells.AsNativeArray(),
                ShepherdFollowHeld = shepherdFollowHeld,
                DeltaTime = SystemAPI.Time.DeltaTime
            };
            state.Dependency = job.ScheduleParallel(_goToPenQuery, state.Dependency);
        }
    }

    [BurstCompile]
    public partial struct SheepGoToPenStateJob : IJobEntity
    {
        // [NativeDisableParallelForRestriction] разрешает каждому потоку включать тег состояния у СВОЕЙ entity в параллельной джобе.
        [NativeDisableParallelForRestriction] public ComponentLookup<SheepFollowShepherdState> FollowStateLookup;
        [NativeDisableParallelForRestriction] public ComponentLookup<SheepRestState> RestStateLookup;
        [ReadOnly] public CollisionWorld CollisionWorld;
        public FlowFieldGrid Grid;
        [ReadOnly] public NativeArray<FlowFieldCell> Cells;
        public bool ShepherdFollowHeld;
        public float DeltaTime;

        [BurstCompile]
        public void Execute(
            Entity entity,
            EnabledRefRW<SheepGoToPenState> goToPenState,
            ref LocalTransform transform,
            ref PhysicsVelocity physicsVelocity,
            ref PhysicsMass physicsMass,
            in MoveTarget move,
            ref Stamina stamina)
        {
            physicsMass.InverseInertia = new float3(0f, physicsMass.InverseInertia.y, 0f);

            // Переход 1: если стамина кончилась — останавливаемся и переключаемся в SheepRestState.
            if (stamina.Exhausted || stamina.Current <= 0f)
            {
                stamina.Exhausted = true;
                stamina.Current = math.max(0f, stamina.Current);
                physicsVelocity.Linear = new float3(0f, physicsVelocity.Linear.y, 0f);
                physicsVelocity.Angular = float3.zero;
                StateMachineUtility.SwitchState(goToPenState, RestStateLookup.GetEnabledRefRW<SheepRestState>(entity));
                return;
            }

            // Переход 2: если пастух зажал E — переключаемся в SheepFollowShepherdState.
            if (ShepherdFollowHeld)
            {
                StateMachineUtility.SwitchState(goToPenState, FollowStateLookup.GetEnabledRefRW<SheepFollowShepherdState>(entity));
                return;
            }

            float3 offset = move.Position - transform.Position;
            offset.y = 0f;

            float distance = math.length(offset);
            if (distance <= 0.1f)
            {
                physicsVelocity.Linear = new float3(0f, physicsVelocity.Linear.y, 0f);
                physicsVelocity.Angular = float3.zero;
                return;
            }

            // Берём направление обхода препятствий из Flow Field за O(1).
            float3 direction = FlowFieldUtility.SampleDirection(in Grid, in Cells, transform.Position, move.Position);

            // Вблизи загона (6 м) дополнительно уточняем направление лучом CastRay прямо к его стенке.
            CollisionFilter penFilter = new CollisionFilter
            {
                BelongsTo = 1u << 0,
                CollidesWith = 1u << 6,
                GroupIndex = 0
            };
            RaycastInput raycastInput = new RaycastInput
            {
                Start = transform.Position + new float3(0f, 0.5f, 0f),
                End = transform.Position + new float3(0f, 0.5f, 0f) + direction * 6f,
                Filter = penFilter
            };
            if (CollisionWorld.CastRay(raycastInput, out RaycastHit hit))
            {
                float3 toHit = hit.Position - transform.Position;
                toHit.y = 0f;
                if (math.lengthsq(toHit) > 0.0001f)
                    direction = math.normalizesafe(toHit);
            }

            physicsVelocity.Linear = new float3(direction.x * move.Speed, physicsVelocity.Linear.y, direction.z * move.Speed);
            physicsVelocity.Angular = float3.zero;
            if (math.lengthsq(direction) > 0.0001f)
                transform.Rotation = quaternion.LookRotationSafe(direction, math.up());

            // Тратим стамину на ходу; если опустилась до 0 — сразу переходим в SheepRestState.
            float left = stamina.Current - stamina.DrainPerSecond * DeltaTime;
            if (left <= 0f)
            {
                stamina.Current = 0f;
                stamina.Exhausted = true;
                physicsVelocity.Linear = new float3(0f, physicsVelocity.Linear.y, 0f);
                StateMachineUtility.SwitchState(goToPenState, RestStateLookup.GetEnabledRefRW<SheepRestState>(entity));
            }
            else
            {
                stamina.Current = left;
            }
        }
    }

    // СОСТОЯНИЕ 2: «Бежать за пастухом» (SheepFollowShepherdState, при удержании E).
    // Скорость увеличена в 1.25 раза, в радиусе 2 м от пастуха овца останавливается.
    // Переходы: стамина кончилась -> SheepRestState; отпустили E -> SheepGoToPenState.
    [BurstCompile]
    [UpdateAfter(typeof(SheepGoToPenStateSystem))]
    public partial struct SheepFollowShepherdStateSystem : ISystem
    {
        private EntityQuery _followQuery;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<FlowFieldGrid>();
            state.RequireForUpdate<ShepherdInput>();

            _followQuery = SystemAPI.QueryBuilder()
                .WithAll<SheepFollowShepherdState, LocalTransform, PhysicsVelocity, PhysicsMass, MoveTarget, Stamina, SheepTag>()
                .WithDisabled<Dead>()
                .Build();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            Entity gridEntity = SystemAPI.GetSingletonEntity<FlowFieldGrid>();
            FlowFieldGrid grid = state.EntityManager.GetComponentData<FlowFieldGrid>(gridEntity);
            DynamicBuffer<FlowFieldCell> cells = state.EntityManager.GetBuffer<FlowFieldCell>(gridEntity, true);
            ShepherdInput input = SystemAPI.GetSingleton<ShepherdInput>();

            var job = new SheepFollowShepherdStateJob
            {
                GoToPenStateLookup = SystemAPI.GetComponentLookup<SheepGoToPenState>(false),
                RestStateLookup = SystemAPI.GetComponentLookup<SheepRestState>(false),
                Grid = grid,
                Cells = cells.AsNativeArray(),
                ShepherdPosition = input.Position,
                ShepherdFollowHeld = input.FollowHeld,
                DeltaTime = SystemAPI.Time.DeltaTime
            };
            state.Dependency = job.ScheduleParallel(_followQuery, state.Dependency);
        }
    }

    [BurstCompile]
    public partial struct SheepFollowShepherdStateJob : IJobEntity
    {
        [NativeDisableParallelForRestriction] public ComponentLookup<SheepGoToPenState> GoToPenStateLookup;
        [NativeDisableParallelForRestriction] public ComponentLookup<SheepRestState> RestStateLookup;
        public FlowFieldGrid Grid;
        [ReadOnly] public NativeArray<FlowFieldCell> Cells;
        public float3 ShepherdPosition;
        public bool ShepherdFollowHeld;
        public float DeltaTime;

        [BurstCompile]
        public void Execute(
            Entity entity,
            EnabledRefRW<SheepFollowShepherdState> followState,
            ref LocalTransform transform,
            ref PhysicsVelocity physicsVelocity,
            ref PhysicsMass physicsMass,
            in MoveTarget move,
            ref Stamina stamina)
        {
            physicsMass.InverseInertia = new float3(0f, physicsMass.InverseInertia.y, 0f);

            // Переход 1: выдохлась -> SheepRestState.
            if (stamina.Exhausted || stamina.Current <= 0f)
            {
                stamina.Exhausted = true;
                stamina.Current = math.max(0f, stamina.Current);
                physicsVelocity.Linear = new float3(0f, physicsVelocity.Linear.y, 0f);
                physicsVelocity.Angular = float3.zero;
                StateMachineUtility.SwitchState(followState, RestStateLookup.GetEnabledRefRW<SheepRestState>(entity));
                return;
            }

            // Переход 2: пастух отпустил E -> возвращаемся в SheepGoToPenState.
            if (!ShepherdFollowHeld)
            {
                StateMachineUtility.SwitchState(followState, GoToPenStateLookup.GetEnabledRefRW<SheepGoToPenState>(entity));
                return;
            }

            float3 offset = ShepherdPosition - transform.Position;
            offset.y = 0f;

            // Если добежали ближе 2 м к пастуху — стоим и смотрим на него.
            float distance = math.length(offset);
            if (distance <= 2.0f)
            {
                physicsVelocity.Linear = new float3(0f, physicsVelocity.Linear.y, 0f);
                physicsVelocity.Angular = float3.zero;
                if (distance > 0.05f)
                    transform.Rotation = quaternion.LookRotationSafe(math.normalizesafe(offset), math.up());
                return;
            }

            // Идём к пастуху по Flow Field (поле уже пересчитано относительно клетки пастуха) со скоростью x1.25.
            float3 direction = FlowFieldUtility.SampleDirection(in Grid, in Cells, transform.Position, ShepherdPosition);
            float followSpeed = move.Speed * 1.25f;

            physicsVelocity.Linear = new float3(direction.x * followSpeed, physicsVelocity.Linear.y, direction.z * followSpeed);
            physicsVelocity.Angular = float3.zero;
            if (math.lengthsq(direction) > 0.0001f)
                transform.Rotation = quaternion.LookRotationSafe(direction, math.up());

            float left = stamina.Current - stamina.DrainPerSecond * DeltaTime;
            if (left <= 0f)
            {
                stamina.Current = 0f;
                stamina.Exhausted = true;
                physicsVelocity.Linear = new float3(0f, physicsVelocity.Linear.y, 0f);
                StateMachineUtility.SwitchState(followState, RestStateLookup.GetEnabledRefRW<SheepRestState>(entity));
            }
            else
            {
                stamina.Current = left;
            }
        }
    }

    // СОСТОЯНИЕ 3: «Отдых» (SheepRestState).
    // Овца стоит на месте (горизонтальная скорость 0), пока StaminaSystem не восстановит стамину минимум до 50%.
    // Переход: стамина >= 50% -> SheepFollowShepherdState (если зажата E) или SheepGoToPenState.
    [BurstCompile]
    [UpdateAfter(typeof(SheepFollowShepherdStateSystem))]
    public partial struct SheepRestStateSystem : ISystem
    {
        private EntityQuery _restQuery;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _restQuery = SystemAPI.QueryBuilder()
                .WithAll<SheepRestState, PhysicsVelocity, PhysicsMass, Stamina, SheepTag>()
                .WithDisabled<Dead>()
                .Build();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            bool shepherdFollowHeld = SystemAPI.TryGetSingleton<ShepherdInput>(out ShepherdInput input) && input.FollowHeld;

            var job = new SheepRestStateJob
            {
                GoToPenStateLookup = SystemAPI.GetComponentLookup<SheepGoToPenState>(false),
                FollowStateLookup = SystemAPI.GetComponentLookup<SheepFollowShepherdState>(false),
                ShepherdFollowHeld = shepherdFollowHeld
            };
            state.Dependency = job.ScheduleParallel(_restQuery, state.Dependency);
        }
    }

    [BurstCompile]
    public partial struct SheepRestStateJob : IJobEntity
    {
        [NativeDisableParallelForRestriction] public ComponentLookup<SheepGoToPenState> GoToPenStateLookup;
        [NativeDisableParallelForRestriction] public ComponentLookup<SheepFollowShepherdState> FollowStateLookup;
        public bool ShepherdFollowHeld;

        [BurstCompile]
        public void Execute(
            Entity entity,
            EnabledRefRW<SheepRestState> restState,
            ref PhysicsVelocity physicsVelocity,
            ref PhysicsMass physicsMass,
            in Stamina stamina)
        {
            physicsMass.InverseInertia = new float3(0f, physicsMass.InverseInertia.y, 0f);
            physicsVelocity.Linear = new float3(0f, physicsVelocity.Linear.y, 0f);
            physicsVelocity.Angular = float3.zero;

            // Как только овца отдохнула (стамина >= 50% и флаг Exhausted снят) — возвращаемся в нужное рабочее состояние.
            if (!stamina.Exhausted && stamina.Current >= stamina.Max * 0.5f)
            {
                if (ShepherdFollowHeld)
                {
                    StateMachineUtility.SwitchState(restState, FollowStateLookup.GetEnabledRefRW<SheepFollowShepherdState>(entity));
                }
                else
                {
                    StateMachineUtility.SwitchState(restState, GoToPenStateLookup.GetEnabledRefRW<SheepGoToPenState>(entity));
                }
            }
            // -> Итог: в Play Mode в HUD (HerdHudView) в реальном времени видно число овец в каждом из 3 состояний
            // и текущую цель Flow Field, а в Scene View (Gizmos) — стрелки поля и обход препятствий.
        }
    }
}

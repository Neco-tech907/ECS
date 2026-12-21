using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

namespace Esc.Herd
{
    // Раньше овца просто брала координаты одного загона из синглтона.
    // Теперь каждый моб сам «осматривается вокруг» в радиусе 60 метров через физический мир CollisionWorld
    // с помощью метода OverlapSphere — и всё это считается параллельно в IJobEntity.
    [BurstCompile]
    public partial struct HerdGoalSyncSystem : ISystem
    {
        private EntityQuery _sheepQuery;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _sheepQuery = SystemAPI.QueryBuilder()
                .WithAll<MoveTarget, LocalTransform, SheepTag>()
                .WithDisabled<Dead>()
                .Build();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            // Получаем физический мир CollisionWorld, задаём радиус поиска 60 м и запускаем джобу параллельно (ScheduleParallel).
            if (!SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out PhysicsWorldSingleton physicsWorld))
                return;

            CollisionWorld collisionWorld = physicsWorld.CollisionWorld;
            ComponentLookup<LocalTransform> transformLookup = SystemAPI.GetComponentLookup<LocalTransform>(true);

            var job = new HerdGoalSyncJob
            {
                CollisionWorld = collisionWorld,
                TransformLookup = transformLookup,
                SearchRadius = 60f
            };
            state.Dependency = job.ScheduleParallel(_sheepQuery, state.Dependency);
        }
    }

    // Параллельная джоба IJobEntity: поля с [ReadOnly], 
    // потому что потоки работают одновременно и только читают данные.
    [BurstCompile]
    public partial struct HerdGoalSyncJob : IJobEntity
    {
        [ReadOnly] public CollisionWorld CollisionWorld;
        [ReadOnly] public ComponentLookup<LocalTransform> TransformLookup;
        public float SearchRadius;

        [BurstCompile]
        public void Execute(ref MoveTarget move, in LocalTransform transform)
        {
            // Результаты попаданий складываются во временный список NativeList<DistanceHit>.
            NativeList<DistanceHit> hits = new NativeList<DistanceHit>(Allocator.TempJob);

            // Чтобы не собирать в список пол, камни и других мобов, стоит фильтр CollisionFilter:
            // овца лежит на слое 0 (BelongsTo), а ищет только слой 6 (CollidesWith), где стоит загон.
            
            CollisionFilter filter = new CollisionFilter
            {
                BelongsTo = 1u << 0,
                CollidesWith = 1u << 6,
                GroupIndex = 0
            };

            // Каждый моб «осматривается вокруг» в радиусе SearchRadius (60 м) через CollisionWorld.OverlapSphere.
            if (CollisionWorld.OverlapSphere(transform.Position, SearchRadius, ref hits, filter))
            {
                // Из всех попаданий выбирается самый близкий объект.
                float minDist = float.PositiveInfinity;
                Entity foundEntity = Entity.Null;

                foreach (var hit in hits)
                {
                    if (hit.Distance < minDist)
                    {
                        minDist = hit.Distance;
                        foundEntity = hit.Entity;
                    }
                }

                // Координаты ближайшего объекта берутся через TransformLookup и записываются как цель движения.
                if (foundEntity != Entity.Null && TransformLookup.TryGetComponent(foundEntity, out LocalTransform goalTransform))
                    move.Position = goalTransform.Position;
            }

            // В конце список обязательно очищается через Dispose(), потому что это неуправляемая память и без этого будет утечка.
            hits.Dispose();
        }
    }

    // ДВИЖЕНИЕ И ЛУЧ К ЦЕЛИ — MoveToTargetSystem / MoveToTargetJob
    // Раньше овца просто двигалась прибавлением к LocalTransform.Position.
    // С физикой так делать нельзя — объект начнёт телепортироваться сквозь стены и ломать столкновения.
    [BurstCompile]
    [UpdateAfter(typeof(HerdGoalSyncSystem))]
    public partial struct MoveToTargetSystem : ISystem
    {
        private EntityQuery _moveQuery;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _moveQuery = SystemAPI.QueryBuilder()
                .WithAll<LocalTransform, PhysicsVelocity, PhysicsMass, MoveTarget, Stamina, SheepTag>()
                .WithDisabled<Dead>()
                .Build();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            // Берём CollisionWorld и запускаем джобу движения параллельно (ScheduleParallel).
            if (!SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out PhysicsWorldSingleton physicsWorld))
                return;

            CollisionWorld collisionWorld = physicsWorld.CollisionWorld;

            var job = new MoveToTargetJob
            {
                CollisionWorld = collisionWorld,
                DeltaTime = SystemAPI.Time.DeltaTime
            };
            state.Dependency = job.ScheduleParallel(_moveQuery, state.Dependency);
        }
    }

    [BurstCompile]
    public partial struct MoveToTargetJob : IJobEntity
    {
        [ReadOnly] public CollisionWorld CollisionWorld;
        public float DeltaTime;

        [BurstCompile]
        public void Execute(
            ref LocalTransform transform,
            ref PhysicsVelocity physicsVelocity,
            ref PhysicsMass physicsMass,
            in MoveTarget move,
            ref Stamina stamina)
        {
            // Чтобы овца не падала на бок (как Freeze Rotation X/Z в обычном Rigidbody),
            // каждый кадр обнуляем X и Z в PhysicsMass.InverseInertia.
            // В ECS обычные Constraints не запекаются, поэтому фиксировать оси приходится именно так.
            physicsMass.InverseInertia = new float3(0f, physicsMass.InverseInertia.y, 0f);

            if (stamina.Exhausted || stamina.Current <= 0f)
            {
                stamina.Exhausted = true;
                stamina.Current = math.max(0f, stamina.Current);
                // При остановке обнуляем горизонтальную скорость и Angular, но Y оставляем физическому движку для гравитации.
                physicsVelocity.Linear = new float3(0f, physicsVelocity.Linear.y, 0f);
                physicsVelocity.Angular = float3.zero;
                return;
            }

            float3 offset = move.Position - transform.Position;
            offset.y = 0f;

            float distance = math.length(offset);
            if (distance <= 0.1f)
            {
                // У цели тоже останавливаемся по X/Z, сохраняя вертикальную ось Y и обнуляя угловую скорость.
                physicsVelocity.Linear = new float3(0f, physicsVelocity.Linear.y, 0f);
                physicsVelocity.Angular = float3.zero;
                return;
            }

            float3 direction = math.normalizesafe(offset);

            // Дополнительно внутри этой же параллельной джобы овца пускает перед собой луч CollisionWorld.CastRay
            // (с тем же фильтром CollisionFilter на 6-й слой загона), чтобы точнее направляться к ближайшей стенке загона.
            CollisionFilter filter = new CollisionFilter
            {
                BelongsTo = 1u << 0,
                CollidesWith = 1u << 6,
                GroupIndex = 0
            };
            RaycastInput raycastInput = new RaycastInput
            {
                Start = transform.Position + new float3(0f, 0.5f, 0f),
                End = transform.Position + new float3(0f, 0.5f, 0f) + direction * 50f,
                Filter = filter
            };
            if (CollisionWorld.CastRay(raycastInput, out RaycastHit hit))
            {
                float3 toHit = hit.Position - transform.Position;
                toHit.y = 0f;
                if (math.lengthsq(toHit) > 0.0001f)
                    direction = math.normalizesafe(toHit);
            }

            // Теперь овца двигается по-честному: задаём ей скорость через PhysicsVelocity.Linear.
            // Вертикальную ось Y не трогаем — оставляем её физическому движку, чтобы работала гравитация и овца не проваливалась под землю.
            // Угловую скорость Angular обнуляем, чтобы её не закручивало от ударов.
            physicsVelocity.Linear = new float3(direction.x * move.Speed, physicsVelocity.Linear.y, direction.z * move.Speed);
            physicsVelocity.Angular = float3.zero;
            transform.Rotation = quaternion.LookRotationSafe(direction, math.up());

            float left = stamina.Current - stamina.DrainPerSecond * DeltaTime;
            if (left <= 0f)
            {
                stamina.Current = 0f;
                stamina.Exhausted = true;
            }
            else
            {
                stamina.Current = left;
            }
        }
    }
}

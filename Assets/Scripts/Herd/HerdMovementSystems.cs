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
}

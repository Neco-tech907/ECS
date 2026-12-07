using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

namespace Esc.Herd
{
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

    [BurstCompile]
    public partial struct HerdGoalSyncJob : IJobEntity
    {
        [ReadOnly] public CollisionWorld CollisionWorld;
        [ReadOnly] public ComponentLookup<LocalTransform> TransformLookup;
        public float SearchRadius;

        [BurstCompile]
        public void Execute(ref MoveTarget move, in LocalTransform transform)
        {
            NativeList<DistanceHit> hits = new NativeList<DistanceHit>(Allocator.TempJob);
            CollisionFilter filter = new CollisionFilter
            {
                BelongsTo = 1u << 0,
                CollidesWith = 1u << 6,
                GroupIndex = 0
            };

            if (CollisionWorld.OverlapSphere(transform.Position, SearchRadius, ref hits, filter))
            {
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

                if (foundEntity != Entity.Null && TransformLookup.TryGetComponent(foundEntity, out LocalTransform goalTransform))
                    move.Position = goalTransform.Position;
            }

            hits.Dispose();
        }
    }
}

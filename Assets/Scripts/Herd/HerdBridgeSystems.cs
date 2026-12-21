using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Esc.Herd
{
    // СЦЕНАРИЙ 1 (сторона Entity): реакция овец на ввод пастуха (удержание клавиши E).
    // Стоит между HerdGoalSyncSystem и FlowFieldBuildSystem:
    // сначала овцы находят загон, но если зажата E — цель перезаписывается на позицию пастуха.
    // Система полностью на [BurstCompile] и ScheduleParallel, потому что читает только unmanaged-синглтон ShepherdInput.
    [BurstCompile]
    [UpdateAfter(typeof(HerdGoalSyncSystem))]
    [UpdateBefore(typeof(FlowFieldBuildSystem))]
    public partial struct ShepherdFollowSystem : ISystem
    {
        private EntityQuery _sheepQuery;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            // Система не запускается, пока в мире нет синглтона ShepherdInput (пока грузится подсцена).
            state.RequireForUpdate<ShepherdInput>();
            _sheepQuery = SystemAPI.QueryBuilder()
                .WithAll<MoveTarget, SheepTag>()
                .WithDisabled<Dead>()
                .Build();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            // Читаем синглтон, который записал ShepherdInputController из мира GameObject.
            ShepherdInput input = SystemAPI.GetSingleton<ShepherdInput>();
            if (!input.FollowHeld)
                return;

            // Если E зажата — параллельно меняем цель всех живых овец на позицию пастуха.
            var job = new ShepherdFollowJob
            {
                ShepherdPosition = input.Position
            };
            state.Dependency = job.ScheduleParallel(_sheepQuery, state.Dependency);
        }
    }

    [BurstCompile]
    public partial struct ShepherdFollowJob : IJobEntity
    {
        public float3 ShepherdPosition;

        [BurstCompile]
        public void Execute(ref MoveTarget move)
        {
            move.Position = ShepherdPosition;
        }
    }

    // СЦЕНАРИЙ 2 (сторона Entity): сбор статистики для HUD в Burst-системе.
    // Почему считаем здесь, а не в MonoBehaviour.Update: обходить тысячи овец и искать ближайшую
    // в managed-коде на главном потоке медленно. Поэтому все вычисления делаем в ECS под [BurstCompile],
    // а в GameObject отдаём уже готовый сжатый результат через синглтон HerdHudData.
    [BurstCompile]
    [UpdateAfter(typeof(SheepRestStateSystem))]
    public partial struct HerdHudGatherSystem : ISystem
    {
        private EntityQuery _goToPenQuery;
        private EntityQuery _followQuery;
        private EntityQuery _restQuery;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<HerdHudData>();
            state.RequireForUpdate<ShepherdInput>();

            _goToPenQuery = SystemAPI.QueryBuilder()
                .WithAll<SheepTag, SheepGoToPenState>()
                .WithDisabled<Dead>()
                .Build();
            _followQuery = SystemAPI.QueryBuilder()
                .WithAll<SheepTag, SheepFollowShepherdState>()
                .WithDisabled<Dead>()
                .Build();
            _restQuery = SystemAPI.QueryBuilder()
                .WithAll<SheepTag, SheepRestState>()
                .WithDisabled<Dead>()
                .Build();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            ShepherdInput input = SystemAPI.GetSingleton<ShepherdInput>();

            int alive = 0;
            float nearestDistSq = float.MaxValue;
            float nearestHealth = 0f;
            float nearestStamina = 0f;
            bool hasNearest = false;

            // Считаем живых овец и ищем ближайшую к пастуху по квадрату расстояния (distancesq быстрее, без лишнего корня).
            foreach (var (health, stamina, transform) in SystemAPI
                         .Query<RefRO<Health>, RefRO<Stamina>, RefRO<LocalTransform>>()
                         .WithAll<SheepTag>()
                         .WithDisabled<Dead>())
            {
                alive++;
                float distSq = math.distancesq(input.Position, transform.ValueRO.Position);
                if (distSq < nearestDistSq)
                {
                    nearestDistSq = distSq;
                    nearestHealth = health.ValueRO.CurrentHealth;
                    nearestStamina = stamina.ValueRO.Current;
                    hasNearest = true;
                }
            }

            int2 goalCell = new int2(-1, -1);
            bool targetIsShepherd = false;
            int blockedCells = 0;
            if (SystemAPI.TryGetSingleton<FlowFieldGrid>(out FlowFieldGrid grid))
            {
                goalCell = grid.LastGoalCell;
                targetIsShepherd = grid.TargetIsShepherd;
                blockedCells = grid.BlockedCells;
            }

            // Записываем готовые данные в синглтон HerdHudData — HerdHudView просто прочитает их в OnGUI.
            SystemAPI.SetSingleton(new HerdHudData
            {
                AliveCount = alive,
                GoToPenCount = _goToPenQuery.CalculateEntityCount(),
                FollowShepherdCount = _followQuery.CalculateEntityCount(),
                RestCount = _restQuery.CalculateEntityCount(),
                FlowFieldGoalCell = goalCell,
                FlowFieldTargetIsShepherd = targetIsShepherd,
                FlowFieldBlockedCells = blockedCells,
                NearestHealth = nearestHealth,
                NearestStamina = nearestStamina,
                NearestDistance = hasNearest ? math.sqrt(nearestDistSq) : 0f,
                HasNearest = hasNearest
            });
        }
    }
}

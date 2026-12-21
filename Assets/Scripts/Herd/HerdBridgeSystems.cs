using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Esc.Herd
{
    // СЦЕНАРИЙ 1 (сторона Entity): реакция овец на ввод пастуха (удержание клавиши E).
    // Стоит между HerdGoalSyncSystem и MoveToTargetSystem:
    // сначала овцы находят загон, но если зажата E — цель перезаписывается на позицию пастуха.
    // Система полностью на [BurstCompile] и ScheduleParallel, потому что читает только unmanaged-синглтон ShepherdInput.
    [BurstCompile]
    [UpdateAfter(typeof(HerdGoalSyncSystem))]
    [UpdateBefore(typeof(MoveToTargetSystem))]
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
    [UpdateAfter(typeof(MoveToTargetSystem))]
    public partial struct HerdHudGatherSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<HerdHudData>();
            state.RequireForUpdate<ShepherdInput>();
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

            // Записываем готовые данные в синглтон HerdHudData — HerdHudView просто прочитает их в OnGUI.
            SystemAPI.SetSingleton(new HerdHudData
            {
                AliveCount = alive,
                NearestHealth = nearestHealth,
                NearestStamina = nearestStamina,
                NearestDistance = hasNearest ? math.sqrt(nearestDistSq) : 0f,
                HasNearest = hasNearest
            });
        }
    }

    // СЦЕНАРИЙ 3 (Entity -> GameObject через managed-событие Action).
    // Обратите внимание: здесь НЕТ [BurstCompile], потому что мы обращаемся к managed-памяти (HerdEvents.OnFlockCleared).
    // Почему такой подход здесь оправдан:
    // 1) Событие логически рождается именно в мире Entity (курсор волн + счётчик живых).
    // 2) Оно случается максимум 1 раз за сессию, поэтому накладные расходы перехода unmanaged -> managed ничтожны.
    // (Если бы событие происходило часто — каждый кадр — выгоднее было бы читать компонент из MonoBehaviour.)
    [UpdateAfter(typeof(HerdHudGatherSystem))]
    public partial struct FlockClearedSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<HerdHudData>();
            state.RequireForUpdate<FlockCleared>();
            state.RequireForUpdate<WaveCursor>();
        }

        public void OnUpdate(ref SystemState state)
        {
            RefRW<FlockCleared> flag = SystemAPI.GetSingletonRW<FlockCleared>();
            if (flag.ValueRO.Fired)
            {
                state.Enabled = false;
                return;
            }

            // Ждём, пока все волны закончатся (cursor.Finished) и не останется ни одной живой овцы (AliveCount == 0).
            HerdHudData hud = SystemAPI.GetSingleton<HerdHudData>();
            WaveCursor cursor = SystemAPI.GetSingleton<WaveCursor>();
            if (!cursor.Finished || hud.AliveCount > 0)
                return;

            // Вызываем C#-событие для мира GameObject (на него подписан HerdHudView) и сразу выключаем систему.
            HerdEvents.OnFlockCleared?.Invoke();
            flag.ValueRW.Fired = true;
            state.Enabled = false;
        }
    }
}

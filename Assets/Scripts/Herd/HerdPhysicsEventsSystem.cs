using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Physics;
using Unity.Physics.Systems;

namespace Esc.Herd
{
    // СОБЫТИЯ СТОЛКНОВЕНИЙ — ECS-замена обычному OnCollisionEnter / OnCollisionStay из MonoBehaviour.
    // Система висит в PhysicsSystemGroup строго после PhysicsSimulationGroup,
    // чтобы читать события сразу после того, как физика просчитала столкновения за текущий шаг.
    [UpdateInGroup(typeof(PhysicsSystemGroup))]
    [UpdateAfter(typeof(PhysicsSimulationGroup))]
    [BurstCompile]
    public partial struct HerdPhysicsEventsSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            // Для работы ICollisionEventsJob (и ITriggerEventsJob) нужен синглтон SimulationSingleton.
            if (!SystemAPI.TryGetSingleton<SimulationSingleton>(out SimulationSingleton simulation))
                return;

            // Передаём ComponentLookup, чтобы внутри джобы отсеивать нужные столкновения от лишних (пол, камни и т.д.).
            // true = только чтение (ReadOnly), false = можно менять данные (Health у овцы).
            var job = new HerdCollisionEventJob
            {
                GoalLookup = SystemAPI.GetComponentLookup<HerdGoal>(true),
                SheepLookup = SystemAPI.GetComponentLookup<SheepTag>(true),
                HealthLookup = SystemAPI.GetComponentLookup<Health>(false)
            };

            // ICollisionEventsJob — однопоточная джоба, поэтому запускается через Schedule (а не ScheduleParallel).
            state.Dependency = job.Schedule(simulation, state.Dependency);
        }
    }

    // Сюда прилетают все столкновения коллайдеров, у которых в инспекторе включена галочка Provides Contacts
    // (достаточно включить хотя бы на одном из двух сталкивающихся объектов).
    // Разделения на Enter / Stay / Exit в Unity Physics нет — событие приходит каждый шаг физики, пока тела касаются.
    [BurstCompile]
    public partial struct HerdCollisionEventJob : ICollisionEventsJob
    {
        [ReadOnly] public ComponentLookup<HerdGoal> GoalLookup;
        [ReadOnly] public ComponentLookup<SheepTag> SheepLookup;
        // Так как ICollisionEventsJob однопоточная, гонки данных нет — HealthLookup можно спокойно использовать на запись.
        public ComponentLookup<Health> HealthLookup;

        [BurstCompile]
        public void Execute(CollisionEvent collisionEvent)
        {
            // В CollisionEvent приходят две столкнувшиеся сущности — EntityA и EntityB.
            // Заранее неизвестно, кто из них загон, а кто овца, поэтому проверяем пару в обе стороны.
            Entity entityA = collisionEvent.EntityA;
            Entity entityB = collisionEvent.EntityB;

            // Вариант 1: EntityA — загон (HerdGoal), EntityB — овца (SheepTag).
            if (GoalLookup.TryGetComponent(entityA, out _) && SheepLookup.TryGetComponent(entityB, out _))
            {
                // Через TryGetRefRW получаем прямую ссылку на Health овцы и снимаем 25 здоровья за тик контакта.
                // Когда здоровье падает до <= 0, срабатывает HealthSystem -> включает Dead -> DeadSheepDestroySystem удаляет овцу.
                if (HealthLookup.TryGetRefRW(entityB, out RefRW<Health> sheepHealth))
                {
                    sheepHealth.ValueRW.CurrentHealth -= 25f;
                }
            }

            // Вариант 2: EntityB — загон (HerdGoal), EntityA — овца (SheepTag).
            if (GoalLookup.TryGetComponent(entityB, out _) && SheepLookup.TryGetComponent(entityA, out _))
            {
                if (HealthLookup.TryGetRefRW(entityA, out RefRW<Health> sheepHealth))
                {
                    sheepHealth.ValueRW.CurrentHealth -= 25f;
                }
            }
        }
    }
}

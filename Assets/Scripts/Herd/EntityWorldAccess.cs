using Unity.Entities;

namespace Esc.Herd
{
    // Хелпер для обращения ИЗ мира GameObject (MonoBehaviour) В мир Entity через EntityManager.
    // Вместо того чтобы ломать Burst в системах, MonoBehaviour сам ходит в DefaultGameObjectInjectionWorld.EntityManager.
    public static class EntityWorldAccess
    {
        // Безопасно достаём основной мир ECS (проверяем, что он создан и не уничтожен).
        public static bool TryGetSimulationWorld(out World world)
        {
            world = World.DefaultGameObjectInjectionWorld;
            return world != null && world.IsCreated;
        }

        // Чтение синглтон-компонента из мира Entity (использует HUD для HerdHudData).
        public static bool TryGetSingleton<T>(out T value) where T : unmanaged, IComponentData
        {
            value = default;
            if (!TryGetSimulationWorld(out World world))
                return false;

            // Создаём EntityQuery и проверяем, что синглтон ровно один (пока подсцена грузится, его может не быть).
            // using автоматически освобождает query, чтобы не было утечек.
            using EntityQuery query = world.EntityManager.CreateEntityQuery(ComponentType.ReadWrite<T>());
            if (query.CalculateEntityCount() != 1)
                return false;

            value = query.GetSingleton<T>();
            return true;
        }

        // Запись синглтон-компонента в мир Entity (использует пастух для ShepherdInput).
        public static bool TrySetSingleton<T>(T value) where T : unmanaged, IComponentData
        {
            if (!TryGetSimulationWorld(out World world))
                return false;

            EntityManager entityManager = world.EntityManager;
            using EntityQuery query = entityManager.CreateEntityQuery(ComponentType.ReadWrite<T>());
            if (query.CalculateEntityCount() != 1)
                return false;

            // Через EntityManager.SetComponentData обновляем данные синглтона на нужной Entity.
            entityManager.SetComponentData(query.GetSingletonEntity(), value);
            return true;
        }
    }
}

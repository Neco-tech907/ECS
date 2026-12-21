using Unity.Entities;
using Unity.Mathematics;

namespace Esc.Herd
{
    // КОМПОНЕНТЫ МОСТА между миром GameObject и миром Entity.
    // Все три — неуправляемые структуры (unmanaged IComponentData), которые запекаются как синглтон на PrefabHolder.

    // Сценарий 1 (GameObject -> Entity): ввод пастуха.
    // ShepherdInputController (MonoBehaviour) каждый кадр записывает сюда чистые данные,
    // а Burst-система ShepherdFollowSystem читает их без обращения к managed-памяти.
    public struct ShepherdInput : IComponentData
    {
        public float3 Position;
        public bool FollowHeld;
    }

    // Сценарий 2 (Entity -> GameObject, готовые данные): сводка для HUD.
    // Всю тяжёлую работу (обход всех овец и поиск ближайшей) делает Burst-система HerdHudGatherSystem,
    // а UI (HerdHudView) просто забирает отсюда уже посчитанные числа.
    public struct HerdHudData : IComponentData
    {
        public int AliveCount;
        public float NearestHealth;
        public float NearestStamina;
        public float NearestDistance;
        public bool HasNearest;
    }

    // Сценарий 3 (Entity -> GameObject, редкое событие Action): флаг, чтобы событие «стадо рассеяно» сработало строго 1 раз.
    public struct FlockCleared : IComponentData
    {
        public bool Fired;
    }
}

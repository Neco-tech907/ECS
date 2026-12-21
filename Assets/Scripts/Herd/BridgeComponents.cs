using Unity.Entities;
using Unity.Mathematics;

namespace Esc.Herd
{
    // КОМПОНЕНТЫ МОСТА между миром GameObject и миром Entity.
    // Оба — неуправляемые структуры (unmanaged IComponentData), которые запекаются как синглтон на PrefabHolder.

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
        public int GoToPenCount;
        public int FollowShepherdCount;
        public int RestCount;
        public int2 FlowFieldGoalCell;
        public bool FlowFieldTargetIsShepherd;
        public int FlowFieldBlockedCells;
        public float NearestHealth;
        public float NearestStamina;
        public float NearestDistance;
        public bool HasNearest;
    }
}

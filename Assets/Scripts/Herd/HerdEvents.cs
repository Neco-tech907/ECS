using System;

namespace Esc.Herd
{
    // Сценарий 3 (Entity -> GameObject через managed-делегат Action).
    // Событие «волны закончились и живых овец 0» случается максимум 1 раз за уровень,
    // поэтому переход из unmanaged-мира в managed-код (вызов Action) почти ничего не стоит,
    // а архитектурно чище вызывать событие там, где условие реально сработало — в ECS.
    public static class HerdEvents
    {
        public static Action OnFlockCleared;
    }
}

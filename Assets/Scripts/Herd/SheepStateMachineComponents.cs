using Unity.Burst;
using Unity.Entities;

namespace Esc.Herd
{
    // [ШАГ 4 / ЧАСТЬ 2 — STATE MACHINE НА ENABLEABLE-ТЕГАХ]
    // Переходим ко второму пункту задания — машине состояний.
    // В DOTS нельзя сделать привычную ООП State Machine с классами и наследованием.
    // Вместо switch/case и вместо AddComponent/RemoveComponent (которые дорого перекладывают Entity между чанками)
    // каждому состоянию заводим свой IEnableableComponent-тег: переключение меняет всего 1 бит прямо в параллельной джобе.
    // В каждый момент времени у овцы включён ровно ОДИН тег — это и есть её текущее состояние (CurrentState).
    // Плюс такие теги удобно переиспользовать на разных мобах, разделяя их по тегу типа моба (например, SheepTag).

    // Маркерный интерфейс для тегов состояний (защита от случайной передачи обычного компонента в SwitchState).
    public interface IStateTag
    {
    }

    // Состояние 1: овца идёт к загону по Flow Field.
    public struct SheepGoToPenState : IComponentData, IEnableableComponent, IStateTag
    {
    }

    // Состояние 2: овца бежит за пастухом по Flow Field (когда зажата E).
    public struct SheepFollowShepherdState : IComponentData, IEnableableComponent, IStateTag
    {
    }

    // Состояние 3: овца выдохлась, стоит на месте и восстанавливает стамину до 50%.
    public struct SheepRestState : IComponentData, IEnableableComponent, IStateTag
    {
    }

    // Burst-утилита для атомарного переключения состояния: выключает старый тег, включает новый.
    [BurstCompile]
    public static class StateMachineUtility
    {
        [BurstCompile]
        public static void SwitchState<TFrom, TTo>(EnabledRefRW<TFrom> fromTag, EnabledRefRW<TTo> toTag)
            where TFrom : unmanaged, IComponentData, IEnableableComponent, IStateTag
            where TTo : unmanaged, IComponentData, IEnableableComponent, IStateTag
        {
            fromTag.ValueRW = false;
            toTag.ValueRW = true;
            // -> Дальше открываем SheepStateMachineAuthoring.cs: как эти 3 тега вешаются на овцу.
        }
    }
}

using Unity.Burst;
using Unity.Entities;

namespace Esc.Herd
{
    public interface IStateTag
    {
    }

    public struct SheepGoToPenState : IComponentData, IEnableableComponent, IStateTag
    {
    }

    public struct SheepFollowShepherdState : IComponentData, IEnableableComponent, IStateTag
    {
    }

    public struct SheepRestState : IComponentData, IEnableableComponent, IStateTag
    {
    }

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
        }
    }
}

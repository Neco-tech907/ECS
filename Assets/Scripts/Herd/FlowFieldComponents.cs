using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Esc.Herd
{
    public struct FlowFieldGrid : IComponentData
    {
        public float2 Origin;
        public float CellSize;
        public int Width;
        public int Height;
        public uint ObstacleLayerMask;
        public int2 LastGoalCell;
        public bool GridBaked;
        public bool TargetIsShepherd;
        public int BlockedCells;
    }

    [InternalBufferCapacity(0)]
    public struct FlowFieldCell : IBufferElementData
    {
        public byte Walkable;
        public byte NeighborMask;
        public int Cost;
        public float2 Direction;
    }

    [BurstCompile]
    public static class FlowFieldUtility
    {
        public const int StraightCost = 10;
        public const int DiagonalCost = 14;

        public static int2 WorldToCell(in FlowFieldGrid grid, float3 worldPos)
        {
            int x = (int)math.floor((worldPos.x - grid.Origin.x) / grid.CellSize);
            int z = (int)math.floor((worldPos.z - grid.Origin.y) / grid.CellSize);
            x = math.clamp(x, 0, grid.Width - 1);
            z = math.clamp(z, 0, grid.Height - 1);
            return new int2(x, z);
        }

        public static int CellToIndex(in FlowFieldGrid grid, int2 cell)
        {
            return cell.y * grid.Width + cell.x;
        }

        public static int2 IndexToCell(in FlowFieldGrid grid, int index)
        {
            int z = index / grid.Width;
            int x = index - z * grid.Width;
            return new int2(x, z);
        }

        public static float2 CellCenterXZ(in FlowFieldGrid grid, int2 cell)
        {
            return new float2(
                grid.Origin.x + (cell.x + 0.5f) * grid.CellSize,
                grid.Origin.y + (cell.y + 0.5f) * grid.CellSize
            );
        }

        public static bool IsInside(in FlowFieldGrid grid, int2 cell)
        {
            return cell.x >= 0 && cell.x < grid.Width && cell.y >= 0 && cell.y < grid.Height;
        }

        public static int2 GetDirectionOffset(int dirIndex)
        {
            switch (dirIndex)
            {
                case 0: return new int2(1, 0);
                case 1: return new int2(-1, 0);
                case 2: return new int2(0, 1);
                case 3: return new int2(0, -1);
                case 4: return new int2(1, 1);
                case 5: return new int2(1, -1);
                case 6: return new int2(-1, 1);
                case 7: return new int2(-1, -1);
                default: return int2.zero;
            }
        }

        public static int GetOppositeDirectionIndex(int dirIndex)
        {
            switch (dirIndex)
            {
                case 0: return 1;
                case 1: return 0;
                case 2: return 3;
                case 3: return 2;
                case 4: return 7;
                case 5: return 6;
                case 6: return 5;
                case 7: return 4;
                default: return 0;
            }
        }

        public static int GetStepCost(int dirIndex)
        {
            return dirIndex < 4 ? StraightCost : DiagonalCost;
        }

        public static float3 SampleDirection(
            in FlowFieldGrid grid,
            in NativeArray<FlowFieldCell> cells,
            float3 currentPosition,
            float3 targetPosition)
        {
            int total = grid.Width * grid.Height;
            if (!grid.GridBaked || cells.Length != total)
            {
                float3 direct = targetPosition - currentPosition;
                direct.y = 0f;
                return math.normalizesafe(direct);
            }

            int2 cell = WorldToCell(in grid, currentPosition);
            if (cell.Equals(grid.LastGoalCell))
            {
                float3 toTarget = targetPosition - currentPosition;
                toTarget.y = 0f;
                return math.normalizesafe(toTarget);
            }

            FlowFieldCell cellData = cells[CellToIndex(in grid, cell)];
            if (cellData.Walkable != 0 && math.lengthsq(cellData.Direction) > 0.0001f)
            {
                return new float3(cellData.Direction.x, 0f, cellData.Direction.y);
            }

            int bestCost = int.MaxValue;
            float2 bestCenter = float2.zero;
            bool found = false;

            for (int d = 0; d < 8; d++)
            {
                int2 nb = cell + GetDirectionOffset(d);
                if (!IsInside(in grid, nb))
                    continue;

                FlowFieldCell nbCell = cells[CellToIndex(in grid, nb)];
                if (nbCell.Walkable != 0 && nbCell.Cost < bestCost)
                {
                    bestCost = nbCell.Cost;
                    bestCenter = CellCenterXZ(in grid, nb);
                    found = true;
                }
            }

            if (found)
            {
                float3 toBest = new float3(bestCenter.x - currentPosition.x, 0f, bestCenter.y - currentPosition.z);
                return math.normalizesafe(toBest);
            }

            float3 fallback = targetPosition - currentPosition;
            fallback.y = 0f;
            return math.normalizesafe(fallback);
        }
    }
}

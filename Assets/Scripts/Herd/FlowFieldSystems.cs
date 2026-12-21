using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

namespace Esc.Herd
{
    // [ШАГ 3 — ПОСТРОЕНИЕ СЕТКИ И РАСЧЁТ FLOW FIELD]
    // Здесь живёт вся логика поиска пути (система полностью под [BurstCompile]).
    // Она запускается сразу после ShepherdFollowSystem и строго ДО систем движения овец,
    // чтобы к моменту их обновления поле направлений уже было актуальным.
    [BurstCompile]
    [UpdateAfter(typeof(ShepherdFollowSystem))]
    [UpdateBefore(typeof(SheepGoToPenStateSystem))]
    public partial struct FlowFieldBuildSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<FlowFieldGrid>();
            state.RequireForUpdate<PhysicsWorldSingleton>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            Entity gridEntity = SystemAPI.GetSingletonEntity<FlowFieldGrid>();
            FlowFieldGrid grid = state.EntityManager.GetComponentData<FlowFieldGrid>(gridEntity);
            DynamicBuffer<FlowFieldCell> cells = state.EntityManager.GetBuffer<FlowFieldCell>(gridEntity);

            int totalCells = grid.Width * grid.Height;
            if (cells.Length != totalCells)
                return;

            // Шаг 1 (один раз при старте): строим навигационную сетку через CollisionWorld (CheckBox + BoxCast).
            if (!grid.GridBaked)
            {
                CollisionWorld collisionWorld = SystemAPI.GetSingleton<PhysicsWorldSingleton>().CollisionWorld;
                BuildNavigationGrid(ref grid, ref cells, in collisionWorld);
                grid.GridBaked = true;
                grid.LastGoalCell = new int2(-1, -1);
                state.EntityManager.SetComponentData(gridEntity, grid);
            }

            // Определяем текущую общую цель стада: пастух (если зажата E) или загон Pen.
            if (!TryResolveGoalPosition(ref state, out float3 goalPosition, out bool targetIsShepherd))
                return;

            int2 goalCell = FlowFieldUtility.WorldToCell(in grid, goalPosition);
            goalCell = FindNearestWalkableCell(in grid, in cells, goalCell);

            // Оптимизация: если целевая клетка не поменялась — поле направлений не пересчитываем!
            if (goalCell.Equals(grid.LastGoalCell) && grid.TargetIsShepherd == targetIsShepherd)
                return;

            // Шаг 2: пересчитываем поле направлений от новой целевой клетки (алгоритм Дейкстры / Flow Field).
            ComputeFlowField(in grid, ref cells, goalCell);
            grid.LastGoalCell = goalCell;
            grid.TargetIsShepherd = targetIsShepherd;
            state.EntityManager.SetComponentData(gridEntity, grid);
        }

        // Построение навигационной сетки по шпаргалке темы 6:
        // 1) CheckBox из центра каждой клетки — проверяем, не стоит ли в клетке препятствие (Walkable = 0/1).
        // 2) BoxCast к 8 соседям — проверяем, нет ли тонкой стены между двумя проходимыми клетками (NeighborMask).
        private static void BuildNavigationGrid(
            ref FlowFieldGrid grid,
            ref DynamicBuffer<FlowFieldCell> cells,
            in CollisionWorld collisionWorld)
        {
            CollisionFilter obstacleFilter = new CollisionFilter
            {
                BelongsTo = 1u << 0,
                CollidesWith = grid.ObstacleLayerMask,
                GroupIndex = 0
            };

            float3 checkHalfExtents = new float3(grid.CellSize * 0.48f, 0.5f, grid.CellSize * 0.48f);
            float3 castHalfExtents = new float3(0.35f, 0.4f, 0.35f);
            int blockedCount = 0;

            // Этап 1: проверка проходимости каждой клетки через collisionWorld.CheckBox.
            for (int z = 0; z < grid.Height; z++)
            {
                for (int x = 0; x < grid.Width; x++)
                {
                    int2 cell = new int2(x, z);
                    float2 centerXZ = FlowFieldUtility.CellCenterXZ(in grid, cell);
                    float3 center3D = new float3(centerXZ.x, 0.75f, centerXZ.y);

                    bool blocked = collisionWorld.CheckBox(center3D, quaternion.identity, checkHalfExtents, obstacleFilter);
                    if (blocked)
                        blockedCount++;

                    cells[FlowFieldUtility.CellToIndex(in grid, cell)] = new FlowFieldCell
                    {
                        Walkable = blocked ? (byte)0 : (byte)1,
                        NeighborMask = 0,
                        Cost = int.MaxValue,
                        Direction = float2.zero
                    };
                }
            }

            // Этап 2: проверка переходов между соседними клетками через collisionWorld.BoxCast.
            for (int z = 0; z < grid.Height; z++)
            {
                for (int x = 0; x < grid.Width; x++)
                {
                    int2 cell = new int2(x, z);
                    int idx = FlowFieldUtility.CellToIndex(in grid, cell);
                    FlowFieldCell cellData = cells[idx];
                    if (cellData.Walkable == 0)
                        continue;

                    float2 fromXZ = FlowFieldUtility.CellCenterXZ(in grid, cell);
                    float3 from3D = new float3(fromXZ.x, 0.75f, fromXZ.y);
                    byte mask = 0;

                    for (int d = 0; d < 8; d++)
                    {
                        int2 offset = FlowFieldUtility.GetDirectionOffset(d);
                        int2 neighbor = cell + offset;
                        if (!FlowFieldUtility.IsInside(in grid, neighbor))
                            continue;

                        if (cells[FlowFieldUtility.CellToIndex(in grid, neighbor)].Walkable == 0)
                            continue;

                        // Запрещаем срезать угол препятствия по диагонали, если одна из прилегающих прямых клеток заблокирована.
                        if (d >= 4)
                        {
                            int2 sideA = new int2(cell.x + offset.x, cell.y);
                            int2 sideB = new int2(cell.x, cell.y + offset.y);
                            if (cells[FlowFieldUtility.CellToIndex(in grid, sideA)].Walkable == 0 ||
                                cells[FlowFieldUtility.CellToIndex(in grid, sideB)].Walkable == 0)
                            {
                                continue;
                            }
                        }

                        float2 toXZ = FlowFieldUtility.CellCenterXZ(in grid, neighbor);
                        float3 delta = new float3(toXZ.x - fromXZ.x, 0f, toXZ.y - fromXZ.y);
                        float distance = math.length(delta);
                        float3 dir = delta / distance;

                        // Если BoxCast не задел препятствие — выставляем бит направления d в маске NeighborMask.
                        if (!collisionWorld.BoxCast(from3D, quaternion.identity, castHalfExtents, dir, distance, obstacleFilter))
                        {
                            mask |= (byte)(1 << d);
                        }
                    }

                    cellData.NeighborMask = mask;
                    cells[idx] = cellData;
                }
            }

            grid.BlockedCells = blockedCount;
        }

        private bool TryResolveGoalPosition(ref SystemState state, out float3 goalPosition, out bool targetIsShepherd)
        {
            if (SystemAPI.TryGetSingleton<ShepherdInput>(out ShepherdInput input) && input.FollowHeld)
            {
                goalPosition = input.Position;
                targetIsShepherd = true;
                return true;
            }

            if (SystemAPI.TryGetSingletonEntity<HerdGoal>(out Entity goalEntity) &&
                state.EntityManager.HasComponent<LocalTransform>(goalEntity))
            {
                goalPosition = state.EntityManager.GetComponentData<LocalTransform>(goalEntity).Position;
                targetIsShepherd = false;
                return true;
            }

            goalPosition = float3.zero;
            targetIsShepherd = false;
            return false;
        }

        private static int2 FindNearestWalkableCell(
            in FlowFieldGrid grid,
            in DynamicBuffer<FlowFieldCell> cells,
            int2 startCell)
        {
            if (cells[FlowFieldUtility.CellToIndex(in grid, startCell)].Walkable != 0)
                return startCell;

            int bestDistSq = int.MaxValue;
            int2 bestCell = startCell;

            for (int z = 0; z < grid.Height; z++)
            {
                for (int x = 0; x < grid.Width; x++)
                {
                    int2 candidate = new int2(x, z);
                    if (cells[FlowFieldUtility.CellToIndex(in grid, candidate)].Walkable == 0)
                        continue;

                    int dx = x - startCell.x;
                    int dz = z - startCell.y;
                    int distSq = dx * dx + dz * dz;
                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        bestCell = candidate;
                    }
                }
            }

            return bestCell;
        }

        // Расчёт Flow Field (ровно по шагам 1–7 из шпаргалки темы 6):
        // 1. Всем клеткам ставим Cost = int.MaxValue, целевой клетке — Cost = 0.
        // 2. Кладём целевую клетку в приоритетную очередь (мин-куча openHeap).
        // 3. Пока очередь не пуста: достаём клетку с минимальной ценой, смотрим 8 соседей.
        // 4. Если путь к соседу через текущую клетку дешевле (currentCost + 10 или + 14) —
        //    обновляем его Cost, записываем вектор Direction в сторону текущей клетки и кладём соседа в очередь.
        private static void ComputeFlowField(
            in FlowFieldGrid grid,
            ref DynamicBuffer<FlowFieldCell> cells,
            int2 goalCell)
        {
            int totalCells = grid.Width * grid.Height;
            for (int i = 0; i < totalCells; i++)
            {
                FlowFieldCell c = cells[i];
                c.Cost = int.MaxValue;
                c.Direction = float2.zero;
                cells[i] = c;
            }

            // Целевой клетке ставим стоимость 0 и кладём в приоритетную очередь.
            int goalIndex = FlowFieldUtility.CellToIndex(in grid, goalCell);
            FlowFieldCell goalData = cells[goalIndex];
            goalData.Cost = 0;
            cells[goalIndex] = goalData;

            NativeList<int2> openHeap = new NativeList<int2>(totalCells, Allocator.Temp);
            HeapPush(ref openHeap, new int2(0, goalIndex));

            while (openHeap.Length > 0)
            {
                // Извлекаем из очереди клетку с наименьшей стоимостью пути до цели.
                int2 currentEntry = HeapPop(ref openHeap);
                int currentCost = currentEntry.x;
                int currentIndex = currentEntry.y;

                if (currentCost > cells[currentIndex].Cost)
                    continue;

                int2 currentCell = FlowFieldUtility.IndexToCell(in grid, currentIndex);
                float2 currentCenter = FlowFieldUtility.CellCenterXZ(in grid, currentCell);

                for (int d = 0; d < 8; d++)
                {
                    int2 neighborCell = currentCell + FlowFieldUtility.GetDirectionOffset(d);
                    if (!FlowFieldUtility.IsInside(in grid, neighborCell))
                        continue;

                    int neighborIndex = FlowFieldUtility.CellToIndex(in grid, neighborCell);
                    FlowFieldCell neighborData = cells[neighborIndex];
                    if (neighborData.Walkable == 0)
                        continue;

                    // Проверяем, разрешён ли переход ОТ соседа К текущей клетке (по битовой маске NeighborMask).
                    int oppositeDir = FlowFieldUtility.GetOppositeDirectionIndex(d);
                    if ((neighborData.NeighborMask & (1 << oppositeDir)) == 0)
                        continue;

                    // Прибавляем цену шага (10 прямо, 14 диагональ); если вышло дешевле — обновляем соседа и его направление.
                    int stepCost = FlowFieldUtility.GetStepCost(d);
                    int newCost = currentCost + stepCost;
                    if (newCost < neighborData.Cost)
                    {
                        float2 neighborCenter = FlowFieldUtility.CellCenterXZ(in grid, neighborCell);
                        neighborData.Cost = newCost;
                        neighborData.Direction = math.normalizesafe(currentCenter - neighborCenter);
                        cells[neighborIndex] = neighborData;
                        HeapPush(ref openHeap, new int2(newCost, neighborIndex));
                    }
                }
            }

            // Обязательно освобождаем временный NativeList (неуправляемая память).
            openHeap.Dispose();
            // -> На этом поиск пути готов. Визуально стрелки поля рисует FlowFieldDebugDrawer.cs (в Scene View),
            // а теперь переходим ко второй части работы — State Machine (открываем SheepStateMachineComponents.cs).
        }

        // Бинарная мин-куча (приоритетная очередь) на NativeList<int2> (x = стоимость, y = индекс клетки) для работы под Burst.
        private static void HeapPush(ref NativeList<int2> heap, int2 item)
        {
            heap.Add(item);
            int idx = heap.Length - 1;
            while (idx > 0)
            {
                int parent = (idx - 1) >> 1;
                if (heap[parent].x <= heap[idx].x)
                    break;

                int2 tmp = heap[parent];
                heap[parent] = heap[idx];
                heap[idx] = tmp;
                idx = parent;
            }
        }

        private static int2 HeapPop(ref NativeList<int2> heap)
        {
            int2 top = heap[0];
            int lastIdx = heap.Length - 1;
            heap[0] = heap[lastIdx];
            heap.RemoveAt(lastIdx);

            int idx = 0;
            int count = heap.Length;
            while (true)
            {
                int left = (idx << 1) + 1;
                int right = left + 1;
                int smallest = idx;

                if (left < count && heap[left].x < heap[smallest].x)
                    smallest = left;
                if (right < count && heap[right].x < heap[smallest].x)
                    smallest = right;

                if (smallest == idx)
                    break;

                int2 tmp = heap[idx];
                heap[idx] = heap[smallest];
                heap[smallest] = tmp;
                idx = smallest;
            }

            return top;
        }
    }
}

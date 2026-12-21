using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Esc.Herd
{
    // [ДОПОЛНИТЕЛЬНО — ВИЗУАЛИЗАЦИЯ ПОЛЯ В SCENE VIEW]
    // Небольшой MonoBehaviour-помощник: через OnDrawGizmos в Play Mode читает наш FlowField через EntityManager
    // и рисует красные клетки препятствий, голубую целевую клетку и зелёные/жёлтые стрелки направлений.
    public class FlowFieldDebugDrawer : MonoBehaviour
    {
        public bool DrawInSceneView = true;
        public float DrawHeight = 0.25f;

        private void OnDrawGizmos()
        {
            if (!DrawInSceneView || !Application.isPlaying)
                return;

            if (!EntityWorldAccess.TryGetSimulationWorld(out World world))
                return;

            EntityManager em = world.EntityManager;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<FlowFieldGrid>(), ComponentType.ReadOnly<FlowFieldCell>());
            if (query.CalculateEntityCount() != 1)
                return;

            Entity gridEntity = query.GetSingletonEntity();
            FlowFieldGrid grid = em.GetComponentData<FlowFieldGrid>(gridEntity);
            if (!grid.GridBaked)
                return;

            DynamicBuffer<FlowFieldCell> cells = em.GetBuffer<FlowFieldCell>(gridEntity, true);
            int total = grid.Width * grid.Height;
            if (cells.Length != total)
                return;

            float arrowLen = grid.CellSize * 0.35f;

            for (int z = 0; z < grid.Height; z++)
            {
                for (int x = 0; x < grid.Width; x++)
                {
                    int2 cellCoord = new int2(x, z);
                    FlowFieldCell cell = cells[FlowFieldUtility.CellToIndex(in grid, cellCoord)];
                    float2 centerXZ = FlowFieldUtility.CellCenterXZ(in grid, cellCoord);
                    Vector3 center = new Vector3(centerXZ.x, DrawHeight, centerXZ.y);

                    if (cell.Walkable == 0)
                    {
                        Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.45f);
                        Gizmos.DrawCube(center, new Vector3(grid.CellSize * 0.9f, 0.2f, grid.CellSize * 0.9f));
                        continue;
                    }

                    if (cellCoord.Equals(grid.LastGoalCell))
                    {
                        Gizmos.color = new Color(0.1f, 0.85f, 1f, 0.65f);
                        Gizmos.DrawCube(center, new Vector3(grid.CellSize * 0.9f, 0.25f, grid.CellSize * 0.9f));
                        continue;
                    }

                    if (math.lengthsq(cell.Direction) > 0.0001f)
                    {
                        Gizmos.color = grid.TargetIsShepherd
                            ? new Color(1f, 0.85f, 0.15f, 0.8f)
                            : new Color(0.2f, 0.95f, 0.35f, 0.8f);
                        Vector3 dir = new Vector3(cell.Direction.x, 0f, cell.Direction.y);
                        Vector3 tip = center + dir * arrowLen;
                        Gizmos.DrawLine(center - dir * (arrowLen * 0.35f), tip);
                        Gizmos.DrawSphere(tip, 0.08f);
                    }
                }
            }
        }
    }
}

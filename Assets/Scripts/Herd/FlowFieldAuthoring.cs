using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Esc.Herd
{
    public class FlowFieldAuthoring : MonoBehaviour
    {
        public Vector2 Origin = new Vector2(-20f, -20f);
        public float CellSize = 2f;
        public int Width = 20;
        public int Height = 20;
        public int ObstacleLayer = 7;

        class FlowFieldBaker : Baker<FlowFieldAuthoring>
        {
            public override void Bake(FlowFieldAuthoring authoring)
            {
                int width = math.max(2, authoring.Width);
                int height = math.max(2, authoring.Height);
                int layer = math.clamp(authoring.ObstacleLayer, 0, 31);

                Entity entity = GetEntity(TransformUsageFlags.None);
                AddComponent(entity, new FlowFieldGrid
                {
                    Origin = new float2(authoring.Origin.x, authoring.Origin.y),
                    CellSize = math.max(0.5f, authoring.CellSize),
                    Width = width,
                    Height = height,
                    ObstacleLayerMask = 1u << layer,
                    LastGoalCell = new int2(-1, -1),
                    GridBaked = false,
                    TargetIsShepherd = false,
                    BlockedCells = 0
                });

                DynamicBuffer<FlowFieldCell> cells = AddBuffer<FlowFieldCell>(entity);
                cells.ResizeUninitialized(width * height);
                for (int i = 0; i < width * height; i++)
                {
                    cells[i] = new FlowFieldCell
                    {
                        Walkable = 1,
                        NeighborMask = 0,
                        Cost = int.MaxValue,
                        Direction = float2.zero
                    };
                }
            }
        }
    }
}

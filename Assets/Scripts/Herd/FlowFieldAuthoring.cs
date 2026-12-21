using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Esc.Herd
{
    // [ШАГ 2 — ЗАПЕКАНИЕ СЕТКИ]
    // Этот скрипт висит в подсцене HerdSubScene на синглтоне PrefabHolder.
    // При запекании он создаёт синглтон FlowFieldGrid (20x20, шаг 2 м, слой препятствий 7)
    // и сразу выделяет буфер DynamicBuffer<FlowFieldCell> на все 400 клеток.
    public class FlowFieldAuthoring : MonoBehaviour
    {
        public Vector2 Origin = new Vector2(-20f, -20f);
        public float CellSize = 2f;
        public int Width = 20;
        public int Height = 20;
        // Слой препятствий (камни/стены на 7-м слое), которые будет обходить Flow Field.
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
                    // Битовая маска слоя препятствий (1u << 7) для CheckBox и BoxCast.
                    ObstacleLayerMask = 1u << layer,
                    LastGoalCell = new int2(-1, -1),
                    GridBaked = false,
                    TargetIsShepherd = false,
                    BlockedCells = 0
                });

                // Создаём массив клеток в DynamicBuffer и задаём начальную цену пути int.MaxValue.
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
                // -> Дальше открываем FlowFieldSystems.cs: там сетка заполняется через физику и считается само поле направлений.
            }
        }
    }
}

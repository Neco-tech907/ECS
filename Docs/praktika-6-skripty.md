# Практика 6. Поиск пути (Flow Field) и State Machine на enableable-тегах

Изменения шестой практической работы в проекте (`Assets/Scripts/Herd`, пространство имён `Esc.Herd`, ветка `pr6`):

- реализован поиск пути методом **Flow Field** на навигационной сетке `20 × 20` клеток (`40 × 40` м, шаг `2` м) с проверкой проходимости через **`CollisionWorld.CheckBox`** и связей между 8 соседями через **`CollisionWorld.BoxCast`** (цены `10` прямо / `14` диагональ);
- реализована **State Machine** с 3 состояниями (`SheepGoToPenState`, `SheepFollowShepherdState`, `SheepRestState`) на базе `IEnableableComponent` + маркерного интерфейса `IStateTag` и `StateMachineUtility.SwitchState`;
- добавлены 7 новых скриптов: `FlowFieldComponents.cs`, `FlowFieldAuthoring.cs`, `FlowFieldSystems.cs`, `FlowFieldDebugDrawer.cs`, `SheepStateMachineComponents.cs`, `SheepStateMachineAuthoring.cs`, `SheepStateMachineSystems.cs`;
- обновлены `HerdMovementSystems.cs`, `HerdVitalsSystems.cs`, `BridgeComponents.cs`, `HerdBridgeSystems.cs`, `HerdHudView.cs`, `TagManager.asset`, `HerdSubScene.unity`, `SampleScene.unity`, `Sheep.prefab`.

## Обоснование выбора алгоритма Flow Field

Все овцы стада движутся к **одной общей цели** — к загону `Pen` или к пастуху (при удержании `E`). В такой задаче Flow Field значительно эффективнее A\*: поле направлений рассчитывается один раз для всей сетки относительно текущей целевой клетки, а каждая овца в параллельной `IJobEntity` считывает вектор направления за $O(1)$. При смене целевой клетки поле пересчитывается один раз.

## Состояния State Machine

1. **`SheepGoToPenState`** (начальное `true`) — овца идёт к загону по Flow Field + `CollisionWorld.CastRay` вблизи загона. Переходы: `Stamina <= 0` → `SheepRestState`; нажата `E` → `SheepFollowShepherdState`.
2. **`SheepFollowShepherdState`** (начальное `false`) — овца бежит к пастуху по Flow Field со скоростью `× 1.25` (останавливается в радиусе 2 м). Переходы: `Stamina <= 0` → `SheepRestState`; отпущена `E` → `SheepGoToPenState`.
3. **`SheepRestState`** (начальное `false`) — овца стоит и восстанавливает стамину. Переход: `Stamina >= 50%` → `SheepFollowShepherdState` (если нажата `E`) или `SheepGoToPenState`.

# Практика 7. Система анимации Entity (Latios Framework / Kinemation + Mecanim V2)

Изменения седьмой практической работы в проекте (`Assets/Scripts/Herd`, пространство имён `Esc.Herd`, ветка `pr7`):

- установлены пакеты **Latios Framework** (`com.latios.latiosframework` 0.16.8) и **Latios Framework Addons** (`com.latios.latiosframework.addons` 0.9.2);
- в `ProjectSettings` добавлены Scripting Define Symbols: `UNITY_BURST_EXPERIMENTAL_ATOMIC_INTRINSICS`, `LATIOS_TRANSFORMS_UNITY`, `LATIOS_ADDON_MECANIM_V2`, `ENTITY_STORE_V1`;
- создан бутстрап `Assets/Scripts/Herd/LatiosBootstrap.cs` (вариант *Unity Transforms – Injection Workflow*) с подключением аддона Mecanim V2 (`MecanimBakingBootstrap.InstallMecanimAddon` и `MecanimBootstrap.InstallMecanimAddon`);
- настроены параметры импорта модели `SK_Goat_Sheep.fbx`: включён `Optimize Game Objects`, отключено сжатие `Anim. Compression = Off` (у клипов `GoatSheep_Idle`, `GoatSheep_Walk_Forward`, `GoatSheep_Run_Forward`, `GoatSheep_Eating` сжатие также `Off`);
- создан URP Lit Shader Graph `Assets/Shaders/LatiosSheepSkinning.shadergraph` с узлом **`Latios Vertex Skinning`** (`Algorithm = Matrix`, `Source = Current`) и текстурой `AnimalFarmTexture.png`, а на его основе — материал `Assets/Materials/SheepLatiosSkinned.mat`;
- реализована полностью Burst/Jobs-совместимая ECS-система воспроизведения клипов и плавных инерционных переходов без managed-компонентов и без `GameObject`-анимации:
  - `Assets/Scripts/Herd/SheepAnimationComponents.cs` — `AnimationClipsHolder` (`BlobAssetReference<SkeletonClipSetBlob>`), `SheepAnimationState`, `AnimationTransition`, `TransitionInfo`, `AnimationUtilities.StartAnimationTransition`;
  - `Assets/Scripts/Herd/AnimationClipsAuthoring.cs` — запекание списка `AnimationClip` в `SkeletonClipSetBlob` через `SmartBaker` и `SmartBlobber`;
  - `Assets/Scripts/Herd/AnimationStateAuthoring.cs` и `Assets/Scripts/Herd/AnimationTransitionAuthoring.cs` — бейкеры стартового состояния и компонента переходов;
  - `Assets/Scripts/Herd/SheepAnimationSystems.cs` — `SheepStateAnimationSystem` (`SheepStateAnimationJob : IJobEntity`) и `SheepAnimationPlayerSystem` (`AnimationPlayerJob : IJobEntity`);
- обновлён префаб `Assets/Prefabs/Sheep.prefab` (скелетный риг `SK_Goat_Sheep` с 24 `SkinnedMeshRenderer` частями `SheepWhite1..24`, `Animator` без `RuntimeAnimatorController`, 4 клипа анимации и материал `SheepLatiosSkinned.mat`) и все стартовые овцы `Sheep_0..Sheep_6` в `Assets/Scenes/HerdSubScene.unity`;
- доработана `DeadSheepDestroySystem` в `Assets/Scripts/Herd/FlockSpawnSystems.cs`, чтобы при удалении мёртвой овцы из подсцены корректно удалялись и её дочерние `SkinnedMeshRenderer`-сущности (`Child`), не оставляя висячих ссылок в Kinemation.

## Как устроены клипы и плавные переходы

В `AnimationClipsAuthoring` на префабе `Sheep.prefab` запечены 4 клипа в единый `SkeletonClipSetBlob`:

| ID | Константа | Клип | Когда включается | Длительность перехода |
|---:|---|---|---|---|
| `0` | `SheepAnimationClipId.Idle` | `GoatSheep_idle` | Овца стоит рядом с пастухом или у цели | `0.25` с |
| `1` | `SheepAnimationClipId.Walk` | `GoatSheep_walk_forward` | Состояние `SheepGoToPenState` в движении | `0.25` с |
| `2` | `SheepAnimationClipId.Run` | `GoatSheep_run_forward` | Состояние `SheepFollowShepherdState` в движении (удержание `E`) | `0.20` с |
| `3` | `SheepAnimationClipId.Eating` | `GoatSheep_eating` | Состояние `SheepRestState` (восстановление стамины) | `0.35` с |

### Механика плавного перехода (Inertial Blending)

1. `SheepStateAnimationSystem` (`[BurstCompile]`, `ScheduleParallel`) читает активный тег State Machine (`SheepGoToPenState`, `SheepFollowShepherdState`, `SheepRestState`) и скорость `PhysicsVelocity`, после чего вызывает `AnimationUtilities.StartAnimationTransition(...)`.
2. `SheepAnimationPlayerSystem` (`[BurstCompile]`, `ScheduleParallel`) работает с `OptimizedSkeletonAspect`:
   - при `transition.Active == 0` сэмплирует текущий клип (`clip.SamplePose`) и вызывает `skeleton.EndSamplingAndSync()`;
   - при активном переходе сэмплирует целевой клип (`targetClip.SamplePose`), при `NeedsStart == 1` запускает инерционное смешивание (`skeleton.StartNewInertialBlend(PreviousDeltaTime, blendDuration + dt)`), каждый кадр применяет `skeleton.InertialBlend(transition.Elapsed)` и синхронизирует скелет `skeleton.EndSamplingAndSync()`.
3. Инерционное смешивание учитывает положение и скорость костей за предыдущие кадры, поэтому смена «ходьба → бег → отдых (щипание травы) → ходьба» происходит плавно, без рывков.

## Проверка

- Сборка и вход в Play Mode: 0 ошибок в Console.
- В Play Mode проверены все 18+ анимированных сущностей (`AnimationClipsHolder.IsCreated == true`, `clips.Length == 4`, `OptimizedBoneTransform` обновляется каждый кадр, 24 `DependentSkinnedMesh` на овцу).
- Сделаны проверочные скриншоты:
  - `Assets/Screenshots/pr7-sheep-closeup.png` — стадо в движении (`Walk`);
  - `Assets/Screenshots/pr7-sheep-eating-blend.png` — плавный переход в состояние отдыха (`Eating`).

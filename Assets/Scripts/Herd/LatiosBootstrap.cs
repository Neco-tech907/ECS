using System;
using System.Collections.Generic;
using Latios;
using Latios.Authoring;
using Unity.Entities;

// [ШАГ 1 — ПОДКЛЮЧЕНИЕ LATIOS FRAMEWORK И БУТСТРАП]
// Стандартные Animator, AnimationClip и SkinnedMeshRenderer — это managed-классы, в DOTS с Burst и Jobs они не работают.
// Поэтому для анимации Entity подключён Latios Framework (Kinemation) + аддон Mecanim V2 (2 пакета с GitHub)
// и прописаны 4 Scripting Define Symbols: UNITY_BURST_EXPERIMENTAL_ATOMIC_INTRINSICS, LATIOS_TRANSFORMS_UNITY,
// LATIOS_ADDON_MECANIM_V2 и ENTITY_STORE_V1.
// Вариант бутстрапа: «Unity Transforms – Injection Workflow» — он не ломает остальной проект (оставляет стандартные
// LocalTransform/LocalToWorld), а добавлять его в сцену не нужно — Unity подхватывает ICustomBootstrap сам.

#if !LATIOS_TRANSFORMS_UNITY
#error The currently active Latios Framework Bootstrap requires LATIOS_TRANSFORMS_UNITY to be defined for correct operation.
#endif

[UnityEngine.Scripting.Preserve]
public class LatiosBakingBootstrap : ICustomBakingBootstrap
{
    public void InitializeBakingForAllWorlds(ref CustomBakingBootstrapContext context)
    {
        //Latios.Authoring.CoreBakingBootstrap.ForceRemoveLinkedEntityGroupsOfLength1(ref context);
        //Latios.Psyshock.Authoring.PsyshockBakingBootstrap.InstallUnityColliderBakers(ref context);
        // Подключаем бейкеры Kinemation (оптимизированный скелет + скиннинг) и аддон Mecanim V2 (добавленная строка 1).
        Latios.Kinemation.Authoring.KinemationBakingBootstrap.InstallKinemation(ref context);
        Latios.Mecanim.Authoring.MecanimBakingBootstrap.InstallMecanimAddon(ref context);
        Latios.Unika.Authoring.UnikaBakingBootstrap.InstallUnikaEntitySerialization(ref context);
    }
}

[UnityEngine.Scripting.Preserve]
public class LatiosEditorBootstrap : ICustomEditorBootstrap
{
    public World Initialize(string defaultEditorWorldName)
    {
        var world = new LatiosWorld(defaultEditorWorldName, WorldFlags.Editor);

        var systems = DefaultWorldInitialization.GetAllSystemTypeIndices(WorldSystemFilterFlags.Default, true);
        BootstrapTools.InjectUnitySystems(systems, world, world.simulationSystemGroup);

        Latios.Kinemation.KinemationBootstrap.InstallKinemation(world);
        Latios.Calligraphics.CalligraphicsBootstrap.InstallCalligraphics(world);

        BootstrapTools.InjectUserSystems(systems, world, world.simulationSystemGroup);

        return world;
    }
}

[UnityEngine.Scripting.Preserve]
public class LatiosBootstrap : ICustomBootstrap
{
    public bool Initialize(string defaultWorldName)
    {
        var world                             = new LatiosWorld(defaultWorldName);
        World.DefaultGameObjectInjectionWorld = world;

        var systems = DefaultWorldInitialization.GetAllSystemTypeIndices(WorldSystemFilterFlags.Default);
        BootstrapTools.InjectUnitySystems(systems, world, world.simulationSystemGroup);

        //Latios.Transforms.TransformsBootstrap.InstallGameObjectEntitySynchronization(world);
        // В рантайм-мир ставим Kinemation и аддон Mecanim V2 (добавленная строка 2), плюс все наши обычные ECS-системы.
        Latios.Myri.MyriBootstrap.InstallMyri(world);
        Latios.Kinemation.KinemationBootstrap.InstallKinemation(world);
        Latios.Mecanim.MecanimBootstrap.InstallMecanimAddon(world);
        Latios.Calligraphics.CalligraphicsBootstrap.InstallCalligraphics(world);
        Latios.Unika.UnikaBootstrap.InstallUnikaEntitySerialization(world);
        Latios.LifeFX.LifeFXBootstrap.InstallLifeFX(world);

        BootstrapTools.InjectUserSystems(systems, world, world.simulationSystemGroup);

        world.initializationSystemGroup.SortSystems();
        world.simulationSystemGroup.SortSystems();
        world.presentationSystemGroup.SortSystems();

        ScriptBehaviourUpdateOrder.AppendWorldToCurrentPlayerLoop(world);
        return true;
        // -> Также на модели SK_Goat_Sheep.fbx включён «Optimize Game Objects» (кости хранятся в DynamicBuffer,
        // а не отдельными Entity) и отключён «Anim. Compression», а вместо SkinnedMeshRenderer сделан
        // URP Shader Graph (LatiosSheepSkinning.shadergraph) с узлом «Latios Vertex Skinning» и материал SheepLatiosSkinned.mat.
        // -> Дальше открываем SheepAnimationComponents.cs: посмотрим ECS-компоненты для клипов, состояния и плавных переходов.
    }
}

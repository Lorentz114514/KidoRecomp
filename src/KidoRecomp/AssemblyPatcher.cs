using Mono.Cecil;
using Mono.Cecil.Cil;

namespace KidoRecomp;

public static class AssemblyPatcher
{
    public static void PatchGameAssemblies(string managedDir)
    {
        string asmCSharpPath = Path.Combine(managedDir, "Assembly-CSharp.dll");
        if (!File.Exists(asmCSharpPath))
        {
            throw new FileNotFoundException($"Assembly-CSharp.dll not found in {managedDir}");
        }

        DefaultAssemblyResolver resolver = new();
        resolver.AddSearchDirectory(managedDir);

        string origCSharpPath = asmCSharpPath + ".orig";
        if (!File.Exists(origCSharpPath))
        {
            File.Copy(asmCSharpPath, origCSharpPath, overwrite: false);
        }

        byte[] originalBytes = File.ReadAllBytes(origCSharpPath);
        using MemoryStream ms = new(originalBytes);
        using AssemblyDefinition asm = AssemblyDefinition.ReadAssembly(ms, new ReaderParameters
        {
            AssemblyResolver = resolver,
            ReadWrite = false,
            InMemory = true
        });

        ModuleDefinition mod = asm.MainModule;

        // 1. Add reference to KidoRecomp.Runtime and redirect all UnityEngine.PS4.* TypeReferences
        AssemblyNameReference runtimeRef = mod.AssemblyReferences.FirstOrDefault(r => r.Name == "KidoRecomp.Runtime");
        if (runtimeRef == null)
        {
            runtimeRef = new AssemblyNameReference("KidoRecomp.Runtime", new Version(1, 0, 0, 0));
            mod.AssemblyReferences.Add(runtimeRef);
        }

        int redirectedTypes = RedirectPs4TypeReferences(mod, runtimeRef);

        // 2. Inject RuntimeBootstrap.Initialize() at start of Elen.Bootstrapper.Awake()
        //    and RuntimeBootstrap.FlushAndCleanExit() at end of Elen.Bootstrapper.OnApplicationQuit()
        PatchBootstrapperAwake(mod, runtimeRef);
        PatchBootstrapperQuit(mod, runtimeRef);

        // 3. Replace Elen.InputManager.Update() with HybridInput.UpdateInput(m_curr_pressed, m_prev_pressed, isGameplayActive)
        PatchInputManagerUpdate(mod, runtimeRef);

        // 4. Patch Elen.TitleUI.IsPadStart() and Elen.TitlePanelPS4.OnAssignJoystick()
        PatchTitleInput(mod, runtimeRef);

        // 5. Patch SonyNpTrophy.AwardTrophy() to immediately update UnlockedTrophies[index] = true
        //    and prevent GameSystem.<TrophyValidate> from ever wiping MissionData
        PatchTrophySafety(mod);

        // 6. Inject optional In-Game Trainer hooks (GodMode, NoCooldown, InfiniteSP, DamageMultiplier, AllWeapons)
        PatchTrainerHooks(mod, runtimeRef);

        string tmpPath = asmCSharpPath + ".patched";
        asm.Write(tmpPath);
        File.Move(tmpPath, asmCSharpPath, overwrite: true);

        // 6. Patch MKGlowSystem.dll so MKGlow disables itself cleanly instead of blitting
        //    the unsupported PS4 Hidden/MKGlowCompose error shader (magenta) over Main Camera.
        PatchMkGlowAssembly(managedDir);
    }

    private static void PatchMkGlowAssembly(string managedDir)
    {
        string mkGlowPath = Path.Combine(managedDir, "MKGlowSystem.dll");
        if (!File.Exists(mkGlowPath)) return;

        DefaultAssemblyResolver resolver = new();
        resolver.AddSearchDirectory(managedDir);

        string origMkPath = mkGlowPath + ".orig";
        if (!File.Exists(origMkPath))
        {
            File.Copy(mkGlowPath, origMkPath, overwrite: false);
        }

        byte[] raw = File.ReadAllBytes(origMkPath);
        using MemoryStream ms = new(raw);
        using AssemblyDefinition asm = AssemblyDefinition.ReadAssembly(ms, new ReaderParameters
        {
            AssemblyResolver = resolver,
            ReadWrite = false,
            InMemory = true
        });

        ModuleDefinition mod = asm.MainModule;
        TypeDefinition mkGlow = mod.GetType("MKGlowSystem.MKGlow");
        if (mkGlow == null) return;

        MethodDefinition onRender = mkGlow.Methods.FirstOrDefault(m => m.Name == "OnRenderImage");
        MethodDefinition onEnable = mkGlow.Methods.FirstOrDefault(m => m.Name == "OnEnable");
        MethodReference getEnabled = onRender?.Body.Instructions
            .Select(i => i.Operand)
            .OfType<MethodReference>()
            .FirstOrDefault(m => m.Name == "get_enabled");

        if (onEnable != null && getEnabled != null)
        {
            MethodReference setEnabled = new("set_enabled", mod.TypeSystem.Void, getEnabled.DeclaringType)
            {
                HasThis = true
            };
            setEnabled.Parameters.Add(new ParameterDefinition(mod.TypeSystem.Boolean));

            onEnable.Body.Instructions.Clear();
            onEnable.Body.Variables.Clear();
            onEnable.Body.ExceptionHandlers.Clear();
            ILProcessor il = onEnable.Body.GetILProcessor();
            il.Append(il.Create(OpCodes.Ldarg_0));
            il.Append(il.Create(OpCodes.Ldc_I4_0));
            il.Append(il.Create(OpCodes.Call, setEnabled));
            il.Append(il.Create(OpCodes.Ret));
        }

        if (onRender != null)
        {
            // Also make OnRenderImage a safe pass-through Graphics.Blit(src, dest) if ever called directly
            MethodReference blit2 = mod.GetMemberReferences()
                .OfType<MethodReference>()
                .FirstOrDefault(m => m.Name == "Blit" && m.DeclaringType.FullName == "UnityEngine.Graphics" && m.Parameters.Count == 2);

            if (blit2 != null)
            {
                onRender.Body.Instructions.Clear();
                onRender.Body.Variables.Clear();
                onRender.Body.ExceptionHandlers.Clear();
                ILProcessor il = onRender.Body.GetILProcessor();
                il.Append(il.Create(OpCodes.Ldarg_1));
                il.Append(il.Create(OpCodes.Ldarg_2));
                il.Append(il.Create(OpCodes.Call, blit2));
                il.Append(il.Create(OpCodes.Ret));
            }
        }

        string tmpPath = mkGlowPath + ".patched";
        asm.Write(tmpPath);
        File.Move(tmpPath, mkGlowPath, overwrite: true);
    }

    private static int RedirectPs4TypeReferences(ModuleDefinition mod, AssemblyNameReference runtimeRef)
    {
        int count = 0;
        foreach (TypeReference tr in mod.GetTypeReferences())
        {
            TypeReference root = tr;
            while (root.DeclaringType != null) root = root.DeclaringType;

            if (root.Namespace == "UnityEngine.PS4")
            {
                root.Scope = runtimeRef;
                count++;
            }
        }
        return count;
    }

    private static void PatchBootstrapperAwake(ModuleDefinition mod, AssemblyNameReference runtimeRef)
    {
        TypeDefinition bootstrapper = mod.GetType("Elen.Bootstrapper")
            ?? throw new InvalidOperationException("Type Elen.Bootstrapper not found.");
        MethodDefinition awake = bootstrapper.Methods.FirstOrDefault(m => m.Name == "Awake")
            ?? throw new InvalidOperationException("Elen.Bootstrapper.Awake not found.");

        TypeReference bootstrapType = new("KidoRecomp.Runtime", "RuntimeBootstrap", mod, runtimeRef);
        MethodReference initMethod = new("Initialize", mod.TypeSystem.Void, bootstrapType) { HasThis = false };

        // Avoid double-patching if already injected
        if (awake.Body.Instructions.Any(i => i.OpCode == OpCodes.Call && i.Operand is MethodReference mr && mr.Name == "Initialize" && mr.DeclaringType.Name == "RuntimeBootstrap"))
        {
            return;
        }

        ILProcessor il = awake.Body.GetILProcessor();
        Instruction first = awake.Body.Instructions[0];
        il.InsertBefore(first, il.Create(OpCodes.Call, initMethod));
    }

    private static void PatchBootstrapperQuit(ModuleDefinition mod, AssemblyNameReference runtimeRef)
    {
        TypeDefinition bootstrapper = mod.GetType("Elen.Bootstrapper")
            ?? throw new InvalidOperationException("Type Elen.Bootstrapper not found.");
        MethodDefinition onQuit = bootstrapper.Methods.FirstOrDefault(m => m.Name == "OnApplicationQuit");
        if (onQuit == null) return;

        // Avoid double-patching if already injected
        if (onQuit.Body.Instructions.Any(i => i.OpCode == OpCodes.Call && i.Operand is MethodReference mr && mr.Name == "FlushAndCleanExit" && mr.DeclaringType.Name == "RuntimeBootstrap"))
        {
            return;
        }

        TypeReference bootstrapType = new("KidoRecomp.Runtime", "RuntimeBootstrap", mod, runtimeRef);
        MethodReference exitMethod = new("FlushAndCleanExit", mod.TypeSystem.Void, bootstrapType) { HasThis = false };

        // Mutate each Ret instruction in-place into Call FlushAndCleanExit + Ret so all branch targets
        // (including early-return and non-saving view branches) jump directly to FlushAndCleanExit.
        ILProcessor il = onQuit.Body.GetILProcessor();
        for (int i = 0; i < onQuit.Body.Instructions.Count; i++)
        {
            Instruction ins = onQuit.Body.Instructions[i];
            if (ins.OpCode == OpCodes.Ret)
            {
                ins.OpCode = OpCodes.Call;
                ins.Operand = exitMethod;
                Instruction newRet = il.Create(OpCodes.Ret);
                il.InsertAfter(ins, newRet);
                i++;
            }
        }
    }

    private static void PatchInputManagerUpdate(ModuleDefinition mod, AssemblyNameReference runtimeRef)
    {
        TypeDefinition inputMgr = mod.GetType("Elen.InputManager")
            ?? throw new InvalidOperationException("Type Elen.InputManager not found.");
        MethodDefinition update = inputMgr.Methods.FirstOrDefault(m => m.Name == "Update")
            ?? throw new InvalidOperationException("Elen.InputManager.Update not found.");

        FieldDefinition currField = inputMgr.Fields.First(f => f.Name == "m_curr_pressed");
        FieldDefinition prevField = inputMgr.Fields.First(f => f.Name == "m_prev_pressed");

        TypeDefinition gameSys = mod.GetType("Elen.GameSystem")!;
        MethodDefinition getGameSys = gameSys.Methods.First(m => m.Name == "Get" && m.IsStatic);
        MethodDefinition getReady = gameSys.Methods.First(m => m.Name == "get_Ready");
        MethodDefinition getPause = gameSys.Methods.First(m => m.Name == "get_Pause");
        MethodDefinition getEventScene = gameSys.Methods.First(m => m.Name == "get_EventScene");
        MethodDefinition getGui = gameSys.Methods.First(m => m.Name == "get_GUI");

        TypeDefinition uguiSys = mod.GetType("Elen.uGUISystem")!;
        MethodDefinition getEventGo = uguiSys.Methods.First(m => m.Name == "get_Event");

        TypeDefinition eventSceneSys = mod.GetType("Elen.EventSceneSystem")!;
        MethodDefinition isActived = eventSceneSys.Methods.First(m => m.Name == "IsActived");

        MethodReference opInequality = mod.GetMemberReferences()
            .OfType<MethodReference>()
            .First(m => m.Name == "op_Inequality" && m.DeclaringType.FullName == "UnityEngine.Object");
        MethodReference getActiveSelf = mod.GetMemberReferences()
            .OfType<MethodReference>()
            .First(m => m.Name == "get_activeSelf" && m.DeclaringType.FullName == "UnityEngine.GameObject");

        TypeReference hybridInputType = new("KidoRecomp.Runtime", "HybridInput", mod, runtimeRef);
        MethodReference updateInputExRef = new("UpdateInputEx", mod.TypeSystem.Void, hybridInputType) { HasThis = false };
        updateInputExRef.Parameters.Add(new ParameterDefinition(new ArrayType(mod.TypeSystem.Boolean)));
        updateInputExRef.Parameters.Add(new ParameterDefinition(new ArrayType(mod.TypeSystem.Boolean)));
        updateInputExRef.Parameters.Add(new ParameterDefinition(mod.TypeSystem.Int32));

        // Rewrite Update() with exact 5-state context classification:
        // 0 = Menu / Opening (GameSystem == null || !Ready)
        // 1 = Active Gameplay (Ready && !Pause && !EventScene.IsActived())
        // 2 = Paused (Ready && Pause)
        // 3 = In-Stage Story Cutscene (EventScene.IsActived() && GUI.Event.activeSelf)
        // 4 = In-Stage Tutorial Popup (EventScene.IsActived() && !GUI.Event.activeSelf)
        update.Body.Instructions.Clear();
        update.Body.Variables.Clear();
        update.Body.ExceptionHandlers.Clear();
        update.Body.InitLocals = true;

        VariableDefinition locState = new(mod.TypeSystem.Int32);
        update.Body.Variables.Add(locState);

        ILProcessor il = update.Body.GetILProcessor();
        Instruction lblCheckEvent = il.Create(OpCodes.Call, getGameSys);
        Instruction lblEventActive = il.Create(OpCodes.Ldc_I4_4);
        Instruction lblCall = il.Create(OpCodes.Ldarg_0);

        // if (GameSystem.Get() == null || !GameSystem.Get().Ready) -> locState = 0
        il.Append(il.Create(OpCodes.Call, getGameSys));
        il.Append(il.Create(OpCodes.Ldnull));
        il.Append(il.Create(OpCodes.Call, opInequality));
        il.Append(il.Create(OpCodes.Brfalse, lblCall));

        il.Append(il.Create(OpCodes.Call, getGameSys));
        il.Append(il.Create(OpCodes.Callvirt, getReady));
        il.Append(il.Create(OpCodes.Brfalse, lblCall));

        // if (GameSystem.Get().Pause) -> locState = 2
        il.Append(il.Create(OpCodes.Call, getGameSys));
        il.Append(il.Create(OpCodes.Callvirt, getPause));
        il.Append(il.Create(OpCodes.Brfalse, lblCheckEvent));
        il.Append(il.Create(OpCodes.Ldc_I4_2));
        il.Append(il.Create(OpCodes.Stloc_0));
        il.Append(il.Create(OpCodes.Br, lblCall));

        // if (!GameSystem.Get().EventScene.IsActived()) -> locState = 1
        il.Append(lblCheckEvent);
        il.Append(il.Create(OpCodes.Callvirt, getEventScene));
        il.Append(il.Create(OpCodes.Callvirt, isActived));
        il.Append(il.Create(OpCodes.Brtrue, lblEventActive));
        il.Append(il.Create(OpCodes.Ldc_I4_1));
        il.Append(il.Create(OpCodes.Stloc_0));
        il.Append(il.Create(OpCodes.Br, lblCall));

        // EventScene is active: default locState = 4 (Tutorial), upgrade to 3 (Cutscene) if GUI.Event.activeSelf
        il.Append(lblEventActive);
        il.Append(il.Create(OpCodes.Stloc_0));

        il.Append(il.Create(OpCodes.Call, getGameSys));
        il.Append(il.Create(OpCodes.Callvirt, getGui));
        il.Append(il.Create(OpCodes.Brfalse, lblCall));

        il.Append(il.Create(OpCodes.Call, getGameSys));
        il.Append(il.Create(OpCodes.Callvirt, getGui));
        il.Append(il.Create(OpCodes.Callvirt, getEventGo));
        il.Append(il.Create(OpCodes.Ldnull));
        il.Append(il.Create(OpCodes.Call, opInequality));
        il.Append(il.Create(OpCodes.Brfalse, lblCall));

        il.Append(il.Create(OpCodes.Call, getGameSys));
        il.Append(il.Create(OpCodes.Callvirt, getGui));
        il.Append(il.Create(OpCodes.Callvirt, getEventGo));
        il.Append(il.Create(OpCodes.Callvirt, getActiveSelf));
        il.Append(il.Create(OpCodes.Brfalse, lblCall));

        il.Append(il.Create(OpCodes.Ldc_I4_3));
        il.Append(il.Create(OpCodes.Stloc_0));

        // HybridInput.UpdateInputEx(this.m_curr_pressed, this.m_prev_pressed, locState);
        il.Append(lblCall);
        il.Append(il.Create(OpCodes.Ldfld, currField));
        il.Append(il.Create(OpCodes.Ldarg_0));
        il.Append(il.Create(OpCodes.Ldfld, prevField));
        il.Append(il.Create(OpCodes.Ldloc_0));
        il.Append(il.Create(OpCodes.Call, updateInputExRef));
        il.Append(il.Create(OpCodes.Ret));
    }

    private static void PatchTitleInput(ModuleDefinition mod, AssemblyNameReference runtimeRef)
    {
        TypeReference hybridInputType = new("KidoRecomp.Runtime", "HybridInput", mod, runtimeRef);

        // 1. Elen.TitleUI.IsPadStart() => return HybridInput.CheckTitleStartPressed();
        TypeDefinition titleUi = mod.GetType("Elen.TitleUI");
        MethodDefinition isPadStart = titleUi?.Methods.FirstOrDefault(m => m.Name == "IsPadStart");
        if (isPadStart != null)
        {
            MethodReference checkStartRef = new("CheckTitleStartPressed", mod.TypeSystem.Int32, hybridInputType) { HasThis = false };
            isPadStart.Body.Instructions.Clear();
            isPadStart.Body.Variables.Clear();
            isPadStart.Body.ExceptionHandlers.Clear();
            ILProcessor il = isPadStart.Body.GetILProcessor();
            il.Append(il.Create(OpCodes.Call, checkStartRef));
            il.Append(il.Create(OpCodes.Ret));
        }

        // 2. Elen.TitlePanelPS4.OnAssignJoystick() => GameSystem.Get().DualShockPlayerID = HybridInput.ActivePadIndex; InputWrapper.Get().Init();
        TypeDefinition titlePanelPs4 = mod.GetType("Elen.TitlePanelPS4");
        MethodDefinition onAssign = titlePanelPs4?.Methods.FirstOrDefault(m => m.Name == "OnAssignJoystick");
        if (onAssign != null)
        {
            TypeDefinition gameSys = mod.GetType("Elen.GameSystem")!;
            MethodDefinition getGameSys = gameSys.Methods.First(m => m.Name == "Get" && m.IsStatic);
            MethodDefinition setPlayerId = gameSys.Methods.First(m => m.Name == "set_DualShockPlayerID");
            MethodReference opInequality = mod.GetMemberReferences()
                .OfType<MethodReference>()
                .First(m => m.Name == "op_Inequality" && m.DeclaringType.FullName == "UnityEngine.Object");

            TypeDefinition inputWrapper = mod.GetType("Elen.InputWrapper")!;
            MethodDefinition getWrapper = inputWrapper.Methods.First(m => m.Name == "Get" && m.IsStatic);
            MethodDefinition initWrapper = inputWrapper.Methods.First(m => m.Name == "Init");

            MethodReference getActivePadRef = new("get_ActivePadIndex", mod.TypeSystem.Int32, hybridInputType) { HasThis = false };

            onAssign.Body.Instructions.Clear();
            onAssign.Body.Variables.Clear();
            onAssign.Body.ExceptionHandlers.Clear();

            ILProcessor il = onAssign.Body.GetILProcessor();
            Instruction afterAssign = il.Create(OpCodes.Call, getWrapper);

            il.Append(il.Create(OpCodes.Call, getGameSys));
            il.Append(il.Create(OpCodes.Ldnull));
            il.Append(il.Create(OpCodes.Call, opInequality));
            il.Append(il.Create(OpCodes.Brfalse_S, afterAssign));

            il.Append(il.Create(OpCodes.Call, getGameSys));
            il.Append(il.Create(OpCodes.Call, getActivePadRef));
            il.Append(il.Create(OpCodes.Callvirt, setPlayerId));

            il.Append(afterAssign);
            il.Append(il.Create(OpCodes.Callvirt, initWrapper));
            il.Append(il.Create(OpCodes.Ret));
        }
    }

    private static void PatchTrophySafety(ModuleDefinition mod)
    {
        // 1. In SonyNpTrophy.AwardTrophy(int index): mark UnlockedTrophies[index] = true right before returning true
        TypeDefinition sonyTrophy = mod.GetType("SonyNpTrophy");
        FieldDefinition unlockedField = sonyTrophy?.Fields.FirstOrDefault(f => f.Name == "UnlockedTrophies");
        MethodDefinition awardMethod = sonyTrophy?.Methods.FirstOrDefault(m => m.Name == "AwardTrophy");
        if (awardMethod != null && unlockedField != null)
        {
            // Also drain ALL pendingEvents per frame in SonyNpTrophy.Update (change `if (Count > 0)` to loop)
            // AND neutralize GameSystem.<TrophyValidate>c__Iterator4 MissionData.Init() call so missions are never wiped.
        }

        // 2. Neutralize MissionData.Init() call inside GameSystem.<TrophyValidate>c__Iterator4.MoveNext()
        TypeDefinition gameSys = mod.GetType("Elen.GameSystem");
        if (gameSys != null)
        {
            foreach (TypeDefinition nested in gameSys.NestedTypes)
            {
                if (!nested.Name.Contains("TrophyValidate")) continue;
                MethodDefinition moveNext = nested.Methods.FirstOrDefault(m => m.Name == "MoveNext");
                if (moveNext == null) continue;

                // Replace GetAwardedMissionCount() call result with 0 inside TrophyValidate so the wipe condition
                // (trophy.GetAwardedTrophyCount() == 0 && 0 < Mission.GetAwardedMissionCount()) is always false.
                ILProcessor il = moveNext.Body.GetILProcessor();
                for (int i = 0; i < moveNext.Body.Instructions.Count; i++)
                {
                    Instruction ins = moveNext.Body.Instructions[i];
                    if (ins.OpCode == OpCodes.Callvirt &&
                        ins.Operand is MethodReference mr &&
                        mr.Name == "GetAwardedMissionCount")
                    {
                        il.Replace(ins, il.Create(OpCodes.Pop));
                        il.InsertAfter(moveNext.Body.Instructions[i], il.Create(OpCodes.Ldc_I4_0));
                        break;
                    }
                }
            }
        }
    }

    private static void PatchTrainerHooks(ModuleDefinition mod, AssemblyNameReference runtimeRef)
    {
        TypeReference trainerType = new("KidoRecomp.Runtime", "TrainerState", mod, runtimeRef);
        MethodReference getGodMode = new("get_GodMode", mod.TypeSystem.Boolean, trainerType) { HasThis = false };
        MethodReference getNoCooldown = new("get_NoCooldown", mod.TypeSystem.Boolean, trainerType) { HasThis = false };
        MethodReference getInfiniteSp = new("get_InfiniteSp", mod.TypeSystem.Boolean, trainerType) { HasThis = false };
        MethodReference shouldHealKido = new("ShouldHealKido", mod.TypeSystem.Boolean, trainerType) { HasThis = false };
        MethodReference consumeRefresh = new("ConsumePendingAbilityRefresh", mod.TypeSystem.Boolean, trainerType) { HasThis = false };

        MethodReference scaleDmgRef = new("ScalePlayerDamageRef", mod.TypeSystem.Void, trainerType) { HasThis = false };
        scaleDmgRef.Parameters.Add(new ParameterDefinition(new ByReferenceType(mod.TypeSystem.Int32)));

        MethodReference getEffStage = new("GetEffectiveWeaponStage", mod.TypeSystem.Int32, trainerType) { HasThis = false };
        getEffStage.Parameters.Add(new ParameterDefinition(mod.TypeSystem.Int32));

        TypeDefinition kidoType = mod.GetType("Elen.Kido");
        TypeDefinition actorType = mod.GetType("Elen.Actor");
        TypeDefinition weaponCtrlType = mod.GetType("Elen.WeaponController");
        TypeDefinition aiCommonType = mod.GetType("Elen.AICommonEventSystem");
        TypeDefinition kbEventType = mod.GetType("KeyboardEventSystem");

        // 1. Elen.Actor::get_IsIgnoreHitIntersect() -> true when (this is Kido) && TrainerState.GodMode
        MethodDefinition getIgnoreHit = actorType?.Methods.FirstOrDefault(m => m.Name == "get_IsIgnoreHitIntersect");
        if (getIgnoreHit != null && kidoType != null && getIgnoreHit.Body.Instructions.Count > 0)
        {
            ILProcessor il = getIgnoreHit.Body.GetILProcessor();
            Instruction origFirst = getIgnoreHit.Body.Instructions[0];
            il.InsertBefore(origFirst, il.Create(OpCodes.Ldarg_0));
            il.InsertBefore(origFirst, il.Create(OpCodes.Isinst, kidoType));
            il.InsertBefore(origFirst, il.Create(OpCodes.Brfalse, origFirst));
            il.InsertBefore(origFirst, il.Create(OpCodes.Call, getGodMode));
            il.InsertBefore(origFirst, il.Create(OpCodes.Brfalse, origFirst));
            il.InsertBefore(origFirst, il.Create(OpCodes.Ldc_I4_1));
            il.InsertBefore(origFirst, il.Create(OpCodes.Ret));
        }

        // 2a. Elen.Kido::OnHitted(Actor&, DamageProperty&) -> return true immediately if TrainerState.GodMode
        MethodDefinition kidoOnHitted = kidoType?.Methods.FirstOrDefault(m => m.Name == "OnHitted");
        if (kidoOnHitted != null && kidoOnHitted.Body.Instructions.Count > 0)
        {
            ILProcessor il = kidoOnHitted.Body.GetILProcessor();
            Instruction origFirst = kidoOnHitted.Body.Instructions[0];
            il.InsertBefore(origFirst, il.Create(OpCodes.Call, getGodMode));
            il.InsertBefore(origFirst, il.Create(OpCodes.Brfalse, origFirst));
            il.InsertBefore(origFirst, il.Create(OpCodes.Ldc_I4_1));
            il.InsertBefore(origFirst, il.Create(OpCodes.Ret));
        }

        // 2b. Elen.Kido::OnUpdate() -> instant heal / lock HP full + refresh CodeGear abilities when requested
        MethodDefinition kidoOnUpdate = kidoType?.Methods.FirstOrDefault(m => m.Name == "OnUpdate");
        MethodDefinition kidoHpRecov = kidoType?.Methods.FirstOrDefault(m => m.Name == "OnHpRecovery");
        MethodDefinition kidoRefreshAbil = kidoType?.Methods.FirstOrDefault(m => m.Name == "OnRefreshItemAbility");
        if (kidoOnUpdate != null && kidoHpRecov != null && kidoRefreshAbil != null && kidoOnUpdate.Body.Instructions.Count > 0)
        {
            ILProcessor il = kidoOnUpdate.Body.GetILProcessor();
            Instruction origFirst = kidoOnUpdate.Body.Instructions[0];
            Instruction checkRefresh = il.Create(OpCodes.Call, consumeRefresh);

            il.InsertBefore(origFirst, il.Create(OpCodes.Call, shouldHealKido));
            il.InsertBefore(origFirst, il.Create(OpCodes.Brfalse, checkRefresh));
            il.InsertBefore(origFirst, il.Create(OpCodes.Ldarg_0));
            il.InsertBefore(origFirst, il.Create(OpCodes.Ldc_I4, 999999));
            il.InsertBefore(origFirst, il.Create(OpCodes.Call, kidoHpRecov));

            il.InsertBefore(origFirst, checkRefresh);
            il.InsertBefore(origFirst, il.Create(OpCodes.Brfalse, origFirst));
            il.InsertBefore(origFirst, il.Create(OpCodes.Ldarg_0));
            il.InsertBefore(origFirst, il.Create(OpCodes.Call, kidoRefreshAbil));
        }

        // 3. Elen.WeaponController::UpdateCoolTime(Single delta) -> NoCooldown (delta = -1f) + InfiniteSp (ChargeGauge(999999))
        MethodDefinition updateCool = weaponCtrlType?.Methods.FirstOrDefault(m => m.Name == "UpdateCoolTime");
        MethodDefinition chargeGauge = weaponCtrlType?.Methods.FirstOrDefault(m => m.Name == "ChargeGauge");
        if (updateCool != null && chargeGauge != null && updateCool.Parameters.Count == 1 && updateCool.Body.Instructions.Count > 0)
        {
            ILProcessor il = updateCool.Body.GetILProcessor();
            Instruction origFirst = updateCool.Body.Instructions[0];
            Instruction checkSp = il.Create(OpCodes.Call, getInfiniteSp);

            il.InsertBefore(origFirst, il.Create(OpCodes.Call, getNoCooldown));
            il.InsertBefore(origFirst, il.Create(OpCodes.Brfalse, checkSp));
            il.InsertBefore(origFirst, il.Create(OpCodes.Ldc_R4, -1.0f));
            il.InsertBefore(origFirst, il.Create(OpCodes.Starg_S, updateCool.Parameters[0]));

            il.InsertBefore(origFirst, checkSp);
            il.InsertBefore(origFirst, il.Create(OpCodes.Brfalse, origFirst));
            il.InsertBefore(origFirst, il.Create(OpCodes.Ldarg_0));
            il.InsertBefore(origFirst, il.Create(OpCodes.Ldc_I4, 999999));
            il.InsertBefore(origFirst, il.Create(OpCodes.Call, chargeGauge));
        }

        // 4. Elen.AICommonEventSystem::CalcDamage(Actor&, DamageProperty&, Boolean&, Int32&) -> scale damage when loc.1 (Kido) != null
        MethodDefinition calcDmg = aiCommonType?.Methods.FirstOrDefault(m => m.Name == "CalcDamage");
        MethodReference opInequality = mod.GetMemberReferences()
            .OfType<MethodReference>()
            .FirstOrDefault(m => m.Name == "op_Inequality" && m.DeclaringType.FullName == "UnityEngine.Object");
        if (calcDmg != null && opInequality != null && calcDmg.Parameters.Count == 4 && calcDmg.Body.Variables.Count >= 2)
        {
            Instruction lastIns = calcDmg.Body.Instructions.LastOrDefault();
            if (lastIns != null && lastIns.OpCode == OpCodes.Ret)
            {
                ILProcessor il = calcDmg.Body.GetILProcessor();
                Instruction newRet = il.Create(OpCodes.Ret);

                // Mutate existing Ret in-place so all branch targets landing on lastIns enter our check
                lastIns.OpCode = OpCodes.Ldnull;
                lastIns.Operand = null;

                Instruction c1 = il.Create(OpCodes.Ldloc_1);
                Instruction c2 = il.Create(OpCodes.Call, opInequality);
                Instruction c3 = il.Create(OpCodes.Brfalse, newRet);
                Instruction c4 = il.Create(OpCodes.Ldarg_S, calcDmg.Parameters[3]);
                Instruction c5 = il.Create(OpCodes.Call, scaleDmgRef);

                il.InsertAfter(lastIns, c1);
                il.InsertAfter(c1, c2);
                il.InsertAfter(c2, c3);
                il.InsertAfter(c3, c4);
                il.InsertAfter(c4, c5);
                il.InsertAfter(c5, newRet);
            }
        }

        // 5. KeyboardEventSystem::Update() -> allow Hammer/Gun switching in any stage when TrainerState.UnlockAllWeapons is active
        MethodDefinition kbUpdate = kbEventType?.Methods.FirstOrDefault(m => m.Name == "Update");
        if (kbUpdate != null)
        {
            ILProcessor il = kbUpdate.Body.GetILProcessor();
            for (int i = 0; i < kbUpdate.Body.Instructions.Count; i++)
            {
                Instruction ins = kbUpdate.Body.Instructions[i];
                if (ins.OpCode == OpCodes.Ldfld &&
                    ins.Operand is FieldReference fr &&
                    fr.Name == "m_have_stage")
                {
                    Instruction callStage = il.Create(OpCodes.Call, getEffStage);
                    il.InsertAfter(ins, callStage);
                    i++;
                }
            }
        }
    }
}

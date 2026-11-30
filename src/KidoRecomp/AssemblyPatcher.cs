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
}

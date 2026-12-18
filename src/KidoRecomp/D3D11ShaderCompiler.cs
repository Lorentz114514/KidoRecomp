using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace KidoRecomp;

[SupportedOSPlatform("windows")]
public static class D3D11ShaderCompiler
{
    private const int ShaderSubProgramVersion2017 = 201708220; // 0x0C05D2BC (Unity 2017.1 - 2017.4)
    private const sbyte GpuProgramDx11VertexSm40 = 15;
    private const sbyte GpuProgramDx11PixelSm40 = 17;
    private const uint ShaderPlatformD3D11 = 4u;

    private delegate byte[] Lz4EncodeHcDelegate(byte[] input, int inputOffset, int inputLength);
    private static readonly Lz4EncodeHcDelegate Lz4Encode64Hc = ResolveLz4Encoder();

    [DllImport("d3dcompiler_47.dll", CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    private static extern int D3DCompile(
        [MarshalAs(UnmanagedType.LPStr)] string srcData,
        nuint srcDataSize,
        [MarshalAs(UnmanagedType.LPStr)] string sourceName,
        IntPtr defines,
        IntPtr include,
        [MarshalAs(UnmanagedType.LPStr)] string entryPoint,
        [MarshalAs(UnmanagedType.LPStr)] string target,
        uint flags1,
        uint flags2,
        out IntPtr codeBlob,
        out IntPtr errorMsgs);

    [ComImport, Guid("8BA5FB08-5195-40e2-AC58-0D989C3A0102"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ID3DBlob
    {
        [PreserveSig] IntPtr GetBufferPointer();
        [PreserveSig] nuint GetBufferSize();
    }

    public enum ShaderArchetype
    {
        KeepFallbackOnly,
        DisableUnsupported,
        ZeroDistortion,
        UiDefault,
        SpriteDefault,
        SpriteAdditive,
        SpriteMask,
        GuiTextureClip,
        GuiTexture,
        BlitCopy,
        CubeCopy,
        CharacterToon,
        LitDiffuse,
        LitCutout,
        LitTransparent,
        ParticleAdditive,
        ParticleAlphaBlended,
        ParticleMultiply,
        Skybox6Sided,
        SkyboxProcedural,
        UnlitTexture,
        UnlitTransparent,
        UnlitColor
    }

    private sealed record CompiledVariant(
        string[] Keywords,
        DxbcProgram Vertex,
        DxbcProgram Fragment);

    private sealed record CompiledShaderPayload(
        ShaderArchetype Archetype,
        List<CompiledVariant> Variants,
        byte[] CompressedBlob,
        uint DecompressedLength);

    private sealed class DxbcProgram
    {
        public sbyte GpuProgramType;
        public byte[] ProgramCodeWithHeader = [];
        public int SourceMap;
        public List<(int Source, int Target)> Channels = new();
        public List<RdefConstantBuffer> ConstantBuffers = new();
        public List<(string Name, int BindPoint)> CbBindings = new();
        public List<(string Name, int TexBind, int SamplerBind, int Dim)> TexBindings = new();
    }

    private sealed class RdefConstantBuffer
    {
        public string Name = "";
        public int ByteSize;
        public List<RdefParam> Params = new();
    }

    private sealed record RdefParam(
        string Name,
        int Offset,
        int Rows,
        int Cols,
        bool IsMatrix,
        int ArraySize,
        int ParamType); // 0 = float, 1 = int

    private static readonly Dictionary<ShaderArchetype, CompiledShaderPayload> ArchetypeCache = new();

    private static Lz4EncodeHcDelegate ResolveLz4Encoder()
    {
        Type lz4Type = typeof(AssetsFile).Assembly.GetType("LZ4ps.LZ4Codec")
            ?? throw new InvalidOperationException("LZ4ps.LZ4Codec not found in AssetsTools.NET.");
        MethodInfo mi = lz4Type.GetMethod("Encode64HC", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, [typeof(byte[]), typeof(int), typeof(int)])
            ?? throw new InvalidOperationException("LZ4Codec.Encode64HC method not found.");
        return (Lz4EncodeHcDelegate)Delegate.CreateDelegate(typeof(Lz4EncodeHcDelegate), mi);
    }

    public static ShaderArchetype ClassifyShader(string shaderName, AssetTypeValueField shaderBaseField)
    {
        var subShaders = shaderBaseField["m_ParsedForm"]["m_SubShaders"]["Array"].Children;
        if (subShaders.Count == 0)
        {
            return ShaderArchetype.KeepFallbackOnly;
        }

        // 1. Multi-pass camera OnRenderImage post-FX & unused deferred/shadow internal passes -> cleanly disable
        if (shaderName.StartsWith("Hidden/Amplify Color/", StringComparison.OrdinalIgnoreCase) ||
            shaderName.StartsWith("Hidden/MKGlow", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/SSAO Pro V2", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/FastBlur", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/BrightPassFilter2", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/ChromaticAberration", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/LensFlareCreate", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/Vignetting", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/BlendForBloom", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/BlurAndFlares", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/SeparableBlur", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/Glow Downsample", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/RenderMask", StringComparison.OrdinalIgnoreCase) ||
            shaderName.StartsWith("MADFINGER/FX/Glow", StringComparison.OrdinalIgnoreCase) ||
            shaderName.StartsWith("Hidden/Internal-Deferred", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/Internal-PrePassLighting", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/Internal-ScreenSpaceShadows", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/Internal-DepthNormalsTexture", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/Internal-CombineDepthNormals", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/Internal-MotionVectors", StringComparison.OrdinalIgnoreCase) ||
            shaderName.StartsWith("Hidden/BlitToDepth", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/BlitCopyDepth", StringComparison.OrdinalIgnoreCase))
        {
            return ShaderArchetype.DisableUnsupported;
        }

        // 2. GrabPass screen-space distortion shaders -> render zero-alpha pass so no opaque boxes appear
        if (shaderName.StartsWith("Custom/GrabPass Distortion", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("FORGE3D/Warp Tunnel Distortion", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Effects/Distortion/CullOff", StringComparison.OrdinalIgnoreCase))
        {
            return ShaderArchetype.ZeroDistortion;
        }

        // 3. UI & IMGUI & Sprites & Blit
        if (shaderName.Equals("UI/Default", StringComparison.OrdinalIgnoreCase))
            return ShaderArchetype.UiDefault;
        if (shaderName.Equals("Sprites/Default", StringComparison.OrdinalIgnoreCase))
            return ShaderArchetype.SpriteDefault;
        if (shaderName.Equals("Sprites/Additive", StringComparison.OrdinalIgnoreCase))
            return ShaderArchetype.SpriteAdditive;
        if (shaderName.Equals("Sprites/Mask", StringComparison.OrdinalIgnoreCase))
            return ShaderArchetype.SpriteMask;
        if (shaderName.Equals("Hidden/Internal-GUITextureClip", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/Internal-GUITextureClipText", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/Internal-GUIRoundedRect", StringComparison.OrdinalIgnoreCase))
            return ShaderArchetype.GuiTextureClip;
        if (shaderName.Equals("Hidden/Internal-GUITexture", StringComparison.OrdinalIgnoreCase))
            return ShaderArchetype.GuiTexture;
        if (shaderName.Equals("Hidden/Internal-GUITextureBlit", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/BlitCopy", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/BlitCopyWithDepth", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/ConvertTexture", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/VideoDecode", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/Compositing", StringComparison.OrdinalIgnoreCase))
            return ShaderArchetype.BlitCopy;
        if (shaderName.Equals("Hidden/CubeCopy", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/CubeBlur", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/CubeBlend", StringComparison.OrdinalIgnoreCase))
            return ShaderArchetype.CubeCopy;
        if (shaderName.Equals("Hidden/Internal-StencilWrite", StringComparison.OrdinalIgnoreCase))
            return ShaderArchetype.UnlitColor;
        if (shaderName.Equals("Hidden/Internal-Flare", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Hidden/Internal-Halo", StringComparison.OrdinalIgnoreCase))
            return ShaderArchetype.ParticleAdditive;

        // 4. Character Toon + RimLight + Combat Hit-Flash (_OverlayColor / _OverlayDensity)
        if (shaderName.Equals("Custom/KK_CH_Shader", StringComparison.OrdinalIgnoreCase) ||
            shaderName.StartsWith("UnityChan/Modify", StringComparison.OrdinalIgnoreCase))
            return ShaderArchetype.CharacterToon;

        // 5. Skyboxes
        if (shaderName.Equals("Skybox/6 Sided", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Mobile/Skybox", StringComparison.OrdinalIgnoreCase))
            return ShaderArchetype.Skybox6Sided;
        if (shaderName.Equals("Skybox/Procedural", StringComparison.OrdinalIgnoreCase))
            return ShaderArchetype.SkyboxProcedural;
        if (shaderName.StartsWith("MADFINGER/Environment/Skybox - opaque", StringComparison.OrdinalIgnoreCase))
            return ShaderArchetype.UnlitTexture;
        if (shaderName.StartsWith("MADFINGER/Environment/Skybox - transparent", StringComparison.OrdinalIgnoreCase))
            return ShaderArchetype.UnlitTransparent;

        // 6. Unlit
        if (shaderName.Equals("Unlit/Color", StringComparison.OrdinalIgnoreCase))
            return ShaderArchetype.UnlitColor;
        if (shaderName.Equals("Unlit/Transparent", StringComparison.OrdinalIgnoreCase))
            return ShaderArchetype.UnlitTransparent;

        // 7. Particles & Additive / AlphaBlended FX
        if (shaderName.Equals("Particles/Multiply", StringComparison.OrdinalIgnoreCase))
            return ShaderArchetype.ParticleMultiply;
        if (shaderName.Contains("Particles/Alpha Blended", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("MADFINGER/FX/Blood FX - alpha blended", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("MADFINGER/FX/Blood FX blended", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("MADFINGER/Environment/Scroll 2 Layers Sine AlphaBlended", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("MADFINGER/Transparent/Blinking GodRays Billboarded AlphaBlended", StringComparison.OrdinalIgnoreCase) ||
            shaderName.StartsWith("MADFINGER/FX/Water", StringComparison.OrdinalIgnoreCase))
            return ShaderArchetype.ParticleAlphaBlended;

        if (shaderName.Contains("Particles/Additive", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Contains("GodRays", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("MADFINGER/FX/Bullet trail", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("MADFINGER/FX/Anim texture", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("MADFINGER/Environment/Emissive", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("MADFINGER/Environment/Blinking emissive", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("MADFINGER/Environment/Scroll 2 Layers Multiplicative No Lightmap Sine)", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("MADFINGER/Environment/Scroll 2 Layers Aditive - additive blend", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("MADFINGER/Environment/Scroll 2 Layers Multiplicative - additive blend", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("MADFINGER/Environment/Scroll 2 Layers Multiplicative - Skybox", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("FORGE3D/Warp Tunnel", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("Effects/Distortion/Free/CullBack", StringComparison.OrdinalIgnoreCase))
            return ShaderArchetype.ParticleAdditive;

        if (shaderName.Equals("MADFINGER/FX/Blood FX nonblended", StringComparison.OrdinalIgnoreCase))
            return ShaderArchetype.UnlitColor;

        // 8. Cutout & Transparent Surface Shaders
        if (shaderName.Contains("Cutout", StringComparison.OrdinalIgnoreCase))
            return ShaderArchetype.LitCutout;
        if (shaderName.Contains("Transparent", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("MADFINGER/Environment/Lightmap + Wind", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("MADFINGER/Environment/Virtual Gloss Per-Vertex Additive AlphaKeyed (Supports Lightmap)", StringComparison.OrdinalIgnoreCase) ||
            shaderName.Equals("MADFINGER/Environment/weapon FX", StringComparison.OrdinalIgnoreCase))
            return ShaderArchetype.LitTransparent;

        // 9. All remaining opaque scene / prop / environment shaders (Standard, Legacy Shaders/Diffuse, Bumped Specular, MADFINGER/Environment/*, MKGlow/Emission/Diffuse)
        return ShaderArchetype.LitDiffuse;
    }

    public static void PatchShaderAsset(AssetTypeValueField shaderField)
    {
        string shaderName = shaderField["m_ParsedForm"]["m_Name"].AsString;
        ShaderArchetype arch = ClassifyShader(shaderName, shaderField);

        if (arch == ShaderArchetype.KeepFallbackOnly)
        {
            ClearCompiledPlatforms(shaderField);
            return;
        }

        if (arch == ShaderArchetype.DisableUnsupported)
        {
            shaderField["m_ParsedForm"]["m_SubShaders"]["Array"].Children.Clear();
            shaderField["m_ParsedForm"]["m_FallbackName"].AsString = string.Empty;
            ClearCompiledPlatforms(shaderField);
            return;
        }

        CompiledShaderPayload payload = GetOrCompileArchetype(arch);
        ApplyPayloadToShaderField(shaderField, payload);
    }

    private static void ClearCompiledPlatforms(AssetTypeValueField shaderField)
    {
        shaderField["platforms"]["Array"].Children.Clear();
        shaderField["offsets"]["Array"].Children.Clear();
        shaderField["compressedLengths"]["Array"].Children.Clear();
        shaderField["decompressedLengths"]["Array"].Children.Clear();
        shaderField["compressedBlob"]["Array"].AsByteArray = [];
    }

    private static CompiledShaderPayload GetOrCompileArchetype(ShaderArchetype arch)
    {
        if (ArchetypeCache.TryGetValue(arch, out var cached))
            return cached;

        List<(string[] Keywords, string Hlsl)> variantSources = GetArchetypeSources(arch);
        List<CompiledVariant> variants = new(variantSources.Count);
        List<byte[]> subProgramBlobs = new(variantSources.Count * 2);

        foreach (var (keywords, hlsl) in variantSources)
        {
            byte[] vsDxbc = CompileHlsl(hlsl, "vert", "vs_4_0", arch.ToString() + "_VS");
            byte[] psDxbc = CompileHlsl(hlsl, "frag", "ps_4_0", arch.ToString() + "_PS");

            DxbcProgram vsProg = ParseDxbc(vsDxbc, GpuProgramDx11VertexSm40);
            DxbcProgram psProg = ParseDxbc(psDxbc, GpuProgramDx11PixelSm40);

            variants.Add(new CompiledVariant(keywords, vsProg, psProg));
        }

        // Order blob entries: all Vertex variants [0..V-1], then all Fragment variants [V..2V-1]
        foreach (var v in variants)
            subProgramBlobs.Add(BuildSubProgramBlobEntry(v.Vertex, v.Keywords));
        foreach (var v in variants)
            subProgramBlobs.Add(BuildSubProgramBlobEntry(v.Fragment, v.Keywords));

        byte[] rawBlob = PackShaderBlob(subProgramBlobs);
        byte[] compressed = Lz4Encode64Hc(rawBlob, 0, rawBlob.Length);

        var payload = new CompiledShaderPayload(arch, variants, compressed, (uint)rawBlob.Length);
        ArchetypeCache[arch] = payload;
        return payload;
    }

    private static void ApplyPayloadToShaderField(AssetTypeValueField shaderField, CompiledShaderPayload payload)
    {
        var subShadersArr = shaderField["m_ParsedForm"]["m_SubShaders"]["Array"];
        AssetTypeValueField subShader = subShadersArr.Children[0];
        // Keep only SubShader[0] so Unity selects our compiled D3D11 SubShader deterministically
        subShadersArr.Children = new List<AssetTypeValueField> { subShader };

        var passesArr = subShader["m_Passes"]["Array"];
        AssetTypeValueField selectedPass = SelectPrimaryPass(passesArr.Children, payload.Archetype);
        passesArr.Children = new List<AssetTypeValueField> { selectedPass };

        ConfigurePassStateOverrides(selectedPass, payload.Archetype);

        // Build unified m_NameIndices dictionary for this pass
        Dictionary<string, int> nameToIdx = new(StringComparer.Ordinal);
        int GetNameIndex(string name)
        {
            if (!nameToIdx.TryGetValue(name, out int idx))
            {
                idx = nameToIdx.Count;
                nameToIdx[name] = idx;
            }
            return idx;
        }

        // Pre-register all names used across all variants
        for (int vIdx = 0; vIdx < payload.Variants.Count; vIdx++)
        {
            var v = payload.Variants[vIdx];
            foreach (string kw in v.Keywords) GetNameIndex(kw);
            RegisterProgramNames(v.Vertex, GetNameIndex);
            RegisterProgramNames(v.Fragment, GetNameIndex);
        }

        // Populate Pass.m_NameIndices
        var nameIndicesArr = selectedPass["m_NameIndices"]["Array"];
        nameIndicesArr.Children.Clear();
        foreach (var kv in nameToIdx.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            AssetTypeValueField pair = ValueBuilder.DefaultValueFieldFromArrayTemplate(nameIndicesArr);
            pair.Children[0].AsString = kv.Key;
            pair.Children[1].AsInt = kv.Value;
            nameIndicesArr.Children.Add(pair);
        }

        selectedPass["m_ProgramMask"].AsUInt = 6u; // (1 << kShaderVertex=1) | (1 << kShaderFragment=2) = 2 | 4 = 6
        selectedPass["m_HasInstancingVariant"].AsBool = false;

        // Clear Geometry / Hull / Domain subprograms
        selectedPass["progGeometry"]["m_SubPrograms"]["Array"].Children.Clear();
        selectedPass["progHull"]["m_SubPrograms"]["Array"].Children.Clear();
        selectedPass["progDomain"]["m_SubPrograms"]["Array"].Children.Clear();

        var vsSubProgsArr = selectedPass["progVertex"]["m_SubPrograms"]["Array"];
        var psSubProgsArr = selectedPass["progFragment"]["m_SubPrograms"]["Array"];
        vsSubProgsArr.Children.Clear();
        psSubProgsArr.Children.Clear();

        int vCount = payload.Variants.Count;
        for (int i = 0; i < vCount; i++)
        {
            var v = payload.Variants[i];
            vsSubProgsArr.Children.Add(BuildSerializedSubProgram(vsSubProgsArr, v.Vertex, v.Keywords, (uint)i, GetNameIndex));
            psSubProgsArr.Children.Add(BuildSerializedSubProgram(psSubProgsArr, v.Fragment, v.Keywords, (uint)(vCount + i), GetNameIndex));
        }

        // Set top-level compiled D3D11 platform (4) + LZ4 blob
        var platformsArr = shaderField["platforms"]["Array"];
        platformsArr.Children.Clear();
        var pElem = ValueBuilder.DefaultValueFieldFromArrayTemplate(platformsArr);
        pElem.AsUInt = ShaderPlatformD3D11;
        platformsArr.Children.Add(pElem);

        var offsetsArr = shaderField["offsets"]["Array"];
        offsetsArr.Children.Clear();
        var oElem = ValueBuilder.DefaultValueFieldFromArrayTemplate(offsetsArr);
        SetScalarOrNestedUInt(oElem, 0u);
        offsetsArr.Children.Add(oElem);

        var compLensArr = shaderField["compressedLengths"]["Array"];
        compLensArr.Children.Clear();
        var cElem = ValueBuilder.DefaultValueFieldFromArrayTemplate(compLensArr);
        SetScalarOrNestedUInt(cElem, (uint)payload.CompressedBlob.Length);
        compLensArr.Children.Add(cElem);

        var decompLensArr = shaderField["decompressedLengths"]["Array"];
        decompLensArr.Children.Clear();
        var dElem = ValueBuilder.DefaultValueFieldFromArrayTemplate(decompLensArr);
        SetScalarOrNestedUInt(dElem, payload.DecompressedLength);
        decompLensArr.Children.Add(dElem);

        shaderField["compressedBlob"]["Array"].AsByteArray = payload.CompressedBlob;
        shaderField["m_ShaderIsBaked"].AsBool = true;
    }

    private static void SetScalarOrNestedUInt(AssetTypeValueField elem, uint val)
    {
        if (elem.Children.Count > 0 && elem.Children[0].FieldName == "Array")
        {
            var inner = elem.Children[0];
            inner.Children.Clear();
            var item = ValueBuilder.DefaultValueFieldFromArrayTemplate(inner);
            item.AsUInt = val;
            inner.Children.Add(item);
        }
        else
        {
            elem.AsUInt = val;
        }
    }

    private static AssetTypeValueField SelectPrimaryPass(List<AssetTypeValueField> passes, ShaderArchetype arch)
    {
        if (passes.Count == 1) return passes[0];

        // Prefer FORWARDBASE pass with normal Back/Off culling (skips front-culled toon outline pre-passes)
        foreach (var p in passes)
        {
            bool isForwardBase = false;
            foreach (var tagPair in p["m_Tags"]["tags"]["Array"].Children)
            {
                string k = tagPair.Children[0].AsString;
                string v = tagPair.Children[1].AsString;
                if (k.Equals("LIGHTMODE", StringComparison.OrdinalIgnoreCase) &&
                    v.Equals("FORWARDBASE", StringComparison.OrdinalIgnoreCase))
                {
                    isForwardBase = true;
                    break;
                }
            }
            int cull = (int)p["m_State"]["culling"]["val"].AsFloat;
            if (isForwardBase && cull != 1)
            {
                return p;
            }
        }

        // For 2-pass GrabPass distortion where Pass[0] was GrabPass (m_Type != 0), pick the regular Pass (m_Type == 0)
        foreach (var p in passes)
        {
            if (p["m_Type"].AsInt == 0) return p;
        }

        return passes[^1];
    }

    private static void ConfigurePassStateOverrides(AssetTypeValueField pass, ShaderArchetype arch)
    {
        pass["m_Type"].AsInt = 0; // Regular Pass (never GrabPass/UsePass)
        var state = pass["m_State"];

        if (arch == ShaderArchetype.ZeroDistortion)
        {
            // Render fully transparent zero-op so GrabPass distortion meshes don't draw opaque artifacts
            state["rtBlend0"]["srcBlend"]["val"].AsFloat = 5f;  // SrcAlpha
            state["rtBlend0"]["destBlend"]["val"].AsFloat = 10f; // OneMinusSrcAlpha
            state["zWrite"]["val"].AsFloat = 0f;
            state["culling"]["val"].AsFloat = 0f;
        }
        else if (arch == ShaderArchetype.CharacterToon || arch == ShaderArchetype.LitDiffuse || arch == ShaderArchetype.LitCutout)
        {
            // Ensure ForwardBase tag is present so Unity feeds _WorldSpaceLightPos0 & _LightColor0 & SH ambient
            EnsurePassTag(pass, "LIGHTMODE", "FORWARDBASE");
            state["rtBlend0"]["srcBlend"]["val"].AsFloat = 1f;  // One
            state["rtBlend0"]["destBlend"]["val"].AsFloat = 0f; // Zero
            state["zWrite"]["val"].AsFloat = 1f;
        }
    }

    private static void EnsurePassTag(AssetTypeValueField pass, string key, string value)
    {
        var tagsArr = pass["m_Tags"]["tags"]["Array"];
        foreach (var pair in tagsArr.Children)
        {
            if (pair.Children[0].AsString.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                pair.Children[1].AsString = value;
                return;
            }
        }
        var newPair = ValueBuilder.DefaultValueFieldFromArrayTemplate(tagsArr);
        newPair.Children[0].AsString = key;
        newPair.Children[1].AsString = value;
        tagsArr.Children.Add(newPair);
    }

    private static void RegisterProgramNames(DxbcProgram prog, Func<string, int> getNameIdx)
    {
        foreach (var cb in prog.ConstantBuffers)
        {
            getNameIdx(cb.Name);
            foreach (var p in cb.Params) getNameIdx(p.Name);
        }
        foreach (var cbb in prog.CbBindings) getNameIdx(cbb.Name);
        foreach (var tb in prog.TexBindings) getNameIdx(tb.Name);
    }

    private static AssetTypeValueField BuildSerializedSubProgram(
        AssetTypeValueField subProgsArr,
        DxbcProgram prog,
        string[] keywords,
        uint blobIndex,
        Func<string, int> getNameIdx)
    {
        AssetTypeValueField sp = ValueBuilder.DefaultValueFieldFromArrayTemplate(subProgsArr);
        sp["m_BlobIndex"].AsUInt = blobIndex;
        sp["m_ShaderHardwareTier"].AsSByte = 3; // 3 = All Hardware Tiers in Unity 2017.4
        sp["m_GpuProgramType"].AsSByte = prog.GpuProgramType;
        sp["m_ShaderRequirements"].AsInt = 33;

        // Channels
        sp["m_Channels"]["m_SourceMap"].AsInt = prog.SourceMap;
        var chArr = sp["m_Channels"]["m_Channels"]["Array"];
        chArr.Children.Clear();
        foreach (var (src, dst) in prog.Channels)
        {
            var ch = ValueBuilder.DefaultValueFieldFromArrayTemplate(chArr);
            ch["source"].AsSByte = (sbyte)src;
            ch["target"].AsSByte = (sbyte)dst;
            chArr.Children.Add(ch);
        }

        // Keywords
        var kwArr = sp["m_KeywordIndices"]["Array"];
        kwArr.Children.Clear();
        foreach (string kw in keywords)
        {
            var kwElem = ValueBuilder.DefaultValueFieldFromArrayTemplate(kwArr);
            kwElem.AsUShort = (ushort)getNameIdx(kw);
            kwArr.Children.Add(kwElem);
        }

        sp["m_VectorParams"]["Array"].Children.Clear();
        sp["m_MatrixParams"]["Array"].Children.Clear();
        sp["m_BufferParams"]["Array"].Children.Clear();
        sp["m_UAVParams"]["Array"].Children.Clear();
        sp["m_Samplers"]["Array"].Children.Clear();

        // Textures
        var texArr = sp["m_TextureParams"]["Array"];
        texArr.Children.Clear();
        foreach (var tb in prog.TexBindings)
        {
            var tp = ValueBuilder.DefaultValueFieldFromArrayTemplate(texArr);
            tp["m_NameIndex"].AsInt = getNameIdx(tb.Name);
            tp["m_Index"].AsInt = tb.TexBind;
            tp["m_SamplerIndex"].AsInt = tb.SamplerBind;
            tp["m_MultiSampled"].AsBool = false;
            tp["m_Dim"].AsSByte = (sbyte)tb.Dim;
            texArr.Children.Add(tp);
        }

        // ConstantBuffers
        var cbArr = sp["m_ConstantBuffers"]["Array"];
        cbArr.Children.Clear();
        foreach (var cb in prog.ConstantBuffers)
        {
            var cbField = ValueBuilder.DefaultValueFieldFromArrayTemplate(cbArr);
            cbField["m_NameIndex"].AsInt = getNameIdx(cb.Name);
            cbField["m_Size"].AsInt = cb.ByteSize;
            var matArr = cbField["m_MatrixParams"]["Array"];
            var vecArr = cbField["m_VectorParams"]["Array"];
            cbField["m_StructParams"]["Array"].Children.Clear();
            matArr.Children.Clear();
            vecArr.Children.Clear();

            foreach (var p in cb.Params)
            {
                if (p.IsMatrix)
                {
                    var mp = ValueBuilder.DefaultValueFieldFromArrayTemplate(matArr);
                    mp["m_NameIndex"].AsInt = getNameIdx(p.Name);
                    mp["m_Index"].AsInt = p.Offset;
                    mp["m_ArraySize"].AsInt = p.ArraySize;
                    mp["m_Type"].AsSByte = (sbyte)p.ParamType;
                    mp["m_RowCount"].AsSByte = (sbyte)p.Rows;
                    matArr.Children.Add(mp);
                }
                else
                {
                    var vp = ValueBuilder.DefaultValueFieldFromArrayTemplate(vecArr);
                    vp["m_NameIndex"].AsInt = getNameIdx(p.Name);
                    vp["m_Index"].AsInt = p.Offset;
                    vp["m_ArraySize"].AsInt = p.ArraySize;
                    vp["m_Type"].AsSByte = (sbyte)p.ParamType;
                    vp["m_Dim"].AsSByte = (sbyte)p.Cols;
                    vecArr.Children.Add(vp);
                }
            }
            cbArr.Children.Add(cbField);
        }

        // ConstantBufferBindings
        var cbbArr = sp["m_ConstantBufferBindings"]["Array"];
        cbbArr.Children.Clear();
        foreach (var cbb in prog.CbBindings)
        {
            var bField = ValueBuilder.DefaultValueFieldFromArrayTemplate(cbbArr);
            bField["m_NameIndex"].AsInt = getNameIdx(cbb.Name);
            bField["m_Index"].AsInt = cbb.BindPoint;
            cbbArr.Children.Add(bField);
        }

        return sp;
    }

    private static byte[] BuildSubProgramBlobEntry(DxbcProgram prog, string[] keywords)
    {
        using MemoryStream ms = new();
        using BinaryWriter bw = new(ms, Encoding.ASCII, leaveOpen: true);

        bw.Write(ShaderSubProgramVersion2017);
        bw.Write((int)prog.GpuProgramType);
        bw.Write(12); // statsALU
        bw.Write(prog.TexBindings.Count); // statsTEX
        bw.Write(0);  // statsFlow
        bw.Write(4);  // statsTempRegister

        bw.Write(keywords.Length);
        foreach (string kw in keywords)
        {
            WriteAlignedString(bw, kw);
        }

        bw.Write(prog.ProgramCodeWithHeader.Length);
        bw.Write(prog.ProgramCodeWithHeader);
        Align4(bw);

        // ParserBindChannels
        bw.Write(prog.SourceMap);
        bw.Write(prog.Channels.Count);
        foreach (var (src, dst) in prog.Channels)
        {
            bw.Write(src);
            bw.Write(dst);
        }

        // ConstantBuffers (always includes [0] default empty "" CB + real CBs, matching Unity 201708220 layout)
        bw.Write(1 + prog.ConstantBuffers.Count);
        // [0] Default empty CB
        WriteAlignedString(bw, "");
        bw.Write(0); // size
        bw.Write(0); // paramCount
        bw.Write(0); // structCount

        foreach (var cb in prog.ConstantBuffers)
        {
            WriteAlignedString(bw, cb.Name);
            bw.Write(cb.ByteSize);
            bw.Write(cb.Params.Count);
            foreach (var p in cb.Params)
            {
                WriteAlignedString(bw, p.Name);
                bw.Write(p.ParamType);
                bw.Write(p.Rows);
                bw.Write(p.Cols);
                bw.Write(p.IsMatrix ? 1 : 0);
                bw.Write(p.ArraySize);
                bw.Write(p.Offset);
            }
            bw.Write(0); // structCount
        }

        // Resource Bindings (Texture bindType=0, ConstantBuffer bindType=1)
        bw.Write(prog.TexBindings.Count + prog.CbBindings.Count);
        foreach (var tb in prog.TexBindings)
        {
            WriteAlignedString(bw, tb.Name);
            bw.Write(0); // bindType = 0 (Texture)
            bw.Write(tb.TexBind);
            int samplerAndDim = ((tb.SamplerBind & 0xFFFF) << 16) | (tb.Dim & 0xFF);
            bw.Write(samplerAndDim);
            bw.Write(0); // multiSampled = false
        }
        foreach (var cbb in prog.CbBindings)
        {
            WriteAlignedString(bw, cbb.Name);
            bw.Write(1); // bindType = 1 (ConstantBuffer)
            bw.Write(cbb.BindPoint);
            bw.Write(0); // arraySize = 0
        }

        bw.Flush();
        return ms.ToArray();
    }

    private static byte[] PackShaderBlob(List<byte[]> entries)
    {
        int headerSize = 4 + entries.Count * 8;
        int totalSize = headerSize + entries.Sum(e => (e.Length + 3) & ~3);

        using MemoryStream ms = new(totalSize);
        using BinaryWriter bw = new(ms);

        bw.Write((uint)entries.Count);
        int currentOffset = headerSize;
        foreach (byte[] entry in entries)
        {
            bw.Write((uint)currentOffset);
            bw.Write((uint)entry.Length);
            currentOffset += (entry.Length + 3) & ~3;
        }

        foreach (byte[] entry in entries)
        {
            bw.Write(entry);
            Align4(bw);
        }

        bw.Flush();
        return ms.ToArray();
    }

    private static void WriteAlignedString(BinaryWriter bw, string s)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(s);
        bw.Write(bytes.Length);
        if (bytes.Length > 0) bw.Write(bytes);
        Align4(bw);
    }

    private static void Align4(BinaryWriter bw)
    {
        while ((bw.BaseStream.Position & 3) != 0)
        {
            bw.Write((byte)0);
        }
    }

    private static byte[] CompileHlsl(string hlsl, string entryPoint, string profile, string debugName)
    {
        const uint D3DCOMPILE_OPTIMIZATION_LEVEL3 = (1u << 15);
        byte[] utf8 = Encoding.ASCII.GetBytes(hlsl);
        int hr = D3DCompile(hlsl, (nuint)utf8.Length, debugName, IntPtr.Zero, IntPtr.Zero, entryPoint, profile, D3DCOMPILE_OPTIMIZATION_LEVEL3, 0u, out IntPtr codePtr, out IntPtr errPtr);

        try
        {
            if (hr < 0 || codePtr == IntPtr.Zero)
            {
                string errText = ReadBlobString(errPtr);
                throw new InvalidOperationException($"D3DCompile failed for {debugName} ({entryPoint}/{profile}, hr=0x{hr:X8}): {errText}");
            }

            ID3DBlob blob = (ID3DBlob)Marshal.GetObjectForIUnknown(codePtr);
            int size = checked((int)blob.GetBufferSize());
            byte[] dxbc = new byte[size];
            Marshal.Copy(blob.GetBufferPointer(), dxbc, 0, size);
            return dxbc;
        }
        finally
        {
            if (codePtr != IntPtr.Zero) Marshal.Release(codePtr);
            if (errPtr != IntPtr.Zero) Marshal.Release(errPtr);
        }
    }

    private static string ReadBlobString(IntPtr blobPtr)
    {
        if (blobPtr == IntPtr.Zero) return "(no error message)";
        ID3DBlob blob = (ID3DBlob)Marshal.GetObjectForIUnknown(blobPtr);
        int len = checked((int)blob.GetBufferSize());
        if (len <= 0) return "";
        byte[] buf = new byte[len];
        Marshal.Copy(blob.GetBufferPointer(), buf, 0, len);
        return Encoding.ASCII.GetString(buf).TrimEnd('\0', '\r', '\n');
    }

    private static DxbcProgram ParseDxbc(byte[] dxbc, sbyte gpuProgramType)
    {
        DxbcProgram prog = new() { GpuProgramType = gpuProgramType };
        using MemoryStream ms = new(dxbc);
        using BinaryReader br = new(ms);

        uint magic = br.ReadUInt32();
        if (magic != 0x43425844u) // "DXBC"
            throw new InvalidDataException("Invalid DXBC header.");

        ms.Position = 28;
        uint chunkCount = br.ReadUInt32();
        uint[] chunkOffsets = new uint[chunkCount];
        for (int i = 0; i < chunkCount; i++) chunkOffsets[i] = br.ReadUInt32();

        Dictionary<string, int> samplerByName = new(StringComparer.OrdinalIgnoreCase);
        List<(string Name, int BindPoint, int ViewDim)> rawTextures = new();
        HashSet<string> boundCbNames = new(StringComparer.Ordinal);

        foreach (uint chunkOff in chunkOffsets)
        {
            ms.Position = chunkOff;
            string fourCc = Encoding.ASCII.GetString(br.ReadBytes(4));
            uint chunkLen = br.ReadUInt32();
            long basePos = ms.Position;

            if (fourCc == "ISGN" && gpuProgramType == GpuProgramDx11VertexSm40)
            {
                uint elemCount = br.ReadUInt32();
                br.ReadUInt32(); // unk
                for (int i = 0; i < elemCount; i++)
                {
                    ms.Position = basePos + 8 + i * 24;
                    uint semNameOff = br.ReadUInt32();
                    uint semIdx = br.ReadUInt32();
                    br.ReadUInt32(); // sysValue
                    br.ReadUInt32(); // compType
                    uint reg = br.ReadUInt32();

                    string semName = ReadNullTermAscii(br, basePos + semNameOff);
                    (int srcChan, int dstComp) = MapVertexInputSemantic(semName, (int)semIdx, (int)reg);
                    if (srcChan >= 0)
                    {
                        prog.SourceMap |= (1 << srcChan);
                        prog.Channels.Add((srcChan, dstComp));
                    }
                }
            }
            else if (fourCc == "RDEF")
            {
                uint cbCount = br.ReadUInt32();
                uint cbOffset = br.ReadUInt32();
                uint resCount = br.ReadUInt32();
                uint resOffset = br.ReadUInt32();

                // 1. Read Bound Resources first
                for (int i = 0; i < resCount; i++)
                {
                    ms.Position = basePos + resOffset + i * 32;
                    uint nameOff = br.ReadUInt32();
                    uint inputType = br.ReadUInt32(); // 0=CBUFFER, 2=TEXTURE, 3=SAMPLER
                    br.ReadUInt32(); // returnType
                    uint viewDim = br.ReadUInt32();   // 4=2D, 9=CUBE
                    br.ReadUInt32(); // numSamples
                    uint bindPoint = br.ReadUInt32();

                    string rName = ReadNullTermAscii(br, basePos + nameOff);
                    if (inputType == 0) // CBUFFER
                    {
                        prog.CbBindings.Add((rName, (int)bindPoint));
                        boundCbNames.Add(rName);
                    }
                    else if (inputType == 2) // TEXTURE
                    {
                        int unityDim = viewDim == 9 ? 4 : 2; // 4 = Cube, 2 = Tex2D
                        rawTextures.Add((rName, (int)bindPoint, unityDim));
                    }
                    else if (inputType == 3) // SAMPLER
                    {
                        samplerByName[rName] = (int)bindPoint;
                    }
                }

                // 2. Read Constant Buffers
                for (int i = 0; i < cbCount; i++)
                {
                    ms.Position = basePos + cbOffset + i * 24;
                    uint cbNameOff = br.ReadUInt32();
                    uint varCount = br.ReadUInt32();
                    uint varOff = br.ReadUInt32();
                    uint cbSize = br.ReadUInt32();

                    string cbName = ReadNullTermAscii(br, basePos + cbNameOff);
                    if (!boundCbNames.Contains(cbName)) continue;

                    RdefConstantBuffer cb = new()
                    {
                        Name = cbName,
                        ByteSize = (int)cbSize
                    };

                    for (int v = 0; v < varCount; v++)
                    {
                        ms.Position = basePos + varOff + v * 24;
                        uint vNameOff = br.ReadUInt32();
                        uint startOff = br.ReadUInt32();
                        uint vSize = br.ReadUInt32();
                        uint vFlags = br.ReadUInt32();
                        uint typeOff = br.ReadUInt32();

                        if ((vFlags & 2u) == 0) continue; // Only D3D_SVF_USED variables

                        string vName = ReadNullTermAscii(br, basePos + vNameOff);
                        ms.Position = basePos + typeOff;
                        ushort varClass = br.ReadUInt16(); // 0=Scalar, 1=Vector, 2=MatrixRows, 3=MatrixCols
                        ushort varType = br.ReadUInt16();  // 2=Int, 3=Float
                        ushort rows = br.ReadUInt16();
                        ushort cols = br.ReadUInt16();
                        ushort elements = br.ReadUInt16();

                        bool isMat = varClass is 2 or 3;
                        int pType = varType == 2 ? 1 : 0;
                        cb.Params.Add(new RdefParam(vName, (int)startOff, rows, cols, isMat, elements, pType));
                    }

                    prog.ConstantBuffers.Add(cb);
                }
            }
        }

        // Match textures to samplers (sampler_TexName or fallback s0)
        foreach (var (tName, tBind, uDim) in rawTextures)
        {
            int sBind = 0;
            if (!samplerByName.TryGetValue("sampler" + tName, out sBind) &&
                !samplerByName.TryGetValue("sampler_" + tName, out sBind))
            {
                sBind = samplerByName.Values.FirstOrDefault(0);
            }
            prog.TexBindings.Add((tName, tBind, sBind, uDim));
        }

        // Build 6-byte Unity D3D11 DXBC prefix: [1, numTextures, numCBs, numSamplers, numUAVs=0, gsTopology=0]
        int numTex = prog.TexBindings.Count > 0 ? prog.TexBindings.Max(t => t.TexBind) + 1 : 0;
        int numCb = prog.CbBindings.Count > 0 ? prog.CbBindings.Max(c => c.BindPoint) + 1 : 0;
        int numSamp = samplerByName.Count > 0 ? samplerByName.Values.Max() + 1 : 0;

        byte[] codeWithHdr = new byte[6 + dxbc.Length];
        codeWithHdr[0] = 1;
        codeWithHdr[1] = (byte)numTex;
        codeWithHdr[2] = (byte)numCb;
        codeWithHdr[3] = (byte)numSamp;
        codeWithHdr[4] = 0;
        codeWithHdr[5] = 0;
        Buffer.BlockCopy(dxbc, 0, codeWithHdr, 6, dxbc.Length);
        prog.ProgramCodeWithHeader = codeWithHdr;

        return prog;
    }

    private static (int SourceChannel, int TargetComponent) MapVertexInputSemantic(string semName, int semIndex, int reg)
    {
        // Unity 2017.4 ShaderChannel -> VertexComponent mapping:
        // Source: 0=Vertex, 1=Normal, 2=Color, 3=UV0, 4=UV1, 5=UV2, 6=UV3, 7=Tangent
        // Target: 0=Vertex, 1=Color, 2=Normal, 4=TexCoord0, 5=TexCoord1, 6=TexCoord2, 7=TexCoord3
        if (semName.Equals("POSITION", StringComparison.OrdinalIgnoreCase)) return (0, 0);
        if (semName.Equals("NORMAL", StringComparison.OrdinalIgnoreCase)) return (1, 2);
        if (semName.Equals("COLOR", StringComparison.OrdinalIgnoreCase)) return (2, 1);
        if (semName.Equals("TEXCOORD", StringComparison.OrdinalIgnoreCase))
        {
            return (3 + semIndex, 4 + semIndex);
        }
        return (-1, reg);
    }

    private static string ReadNullTermAscii(BinaryReader br, long pos)
    {
        long saved = br.BaseStream.Position;
        br.BaseStream.Position = pos;
        List<byte> bytes = new(32);
        byte b;
        while ((b = br.ReadByte()) != 0) bytes.Add(b);
        br.BaseStream.Position = saved;
        return Encoding.ASCII.GetString(bytes.ToArray());
    }

    private const string CommonUnityCbHlsl = """
        cbuffer UnityPerDraw : register(b1)
        {
            float4x4 unity_ObjectToWorld;
            float4x4 unity_WorldToObject;
            float4 unity_LODFade;
            float4 unity_WorldTransformParams;
        };

        cbuffer UnityPerFrame : register(b2)
        {
            float4x4 glstate_matrix_projection;
            float4x4 unity_MatrixV;
            float4x4 unity_MatrixInvV;
            float4x4 unity_MatrixVP;
        };

        float4 ObjectToClipPos(float3 pos)
        {
            return mul(unity_MatrixVP, mul(unity_ObjectToWorld, float4(pos, 1.0)));
        }
        """;

    private static List<(string[] Keywords, string Hlsl)> GetArchetypeSources(ShaderArchetype arch)
    {
        return arch switch
        {
            ShaderArchetype.UiDefault =>
            [
                ([], BuildUiHlsl(clipRect: false, alphaClip: false)),
                (["UNITY_UI_CLIP_RECT"], BuildUiHlsl(clipRect: true, alphaClip: false)),
                (["UNITY_UI_ALPHACLIP"], BuildUiHlsl(clipRect: false, alphaClip: true)),
                (["UNITY_UI_CLIP_RECT", "UNITY_UI_ALPHACLIP"], BuildUiHlsl(clipRect: true, alphaClip: true))
            ],
            ShaderArchetype.SpriteDefault => [([], BuildSpriteHlsl(premultiply: true, mask: false))],
            ShaderArchetype.SpriteAdditive => [([], BuildSpriteHlsl(premultiply: true, mask: false))],
            ShaderArchetype.SpriteMask => [([], BuildSpriteHlsl(premultiply: false, mask: true))],
            ShaderArchetype.GuiTextureClip => [([], BuildGuiTextureHlsl(useClipTex: true))],
            ShaderArchetype.GuiTexture => [([], BuildGuiTextureHlsl(useClipTex: false))],
            ShaderArchetype.BlitCopy => [([], BuildBlitCopyHlsl())],
            ShaderArchetype.CubeCopy => [([], BuildCubeCopyHlsl())],
            ShaderArchetype.ZeroDistortion => [([], BuildZeroDistortionHlsl())],
            ShaderArchetype.CharacterToon => [([], BuildCharacterToonHlsl())],
            ShaderArchetype.LitDiffuse =>
            [
                ([], BuildLitSurfaceHlsl(lightmapped: false, cutout: false, transparent: false)),
                (["LIGHTMAP_ON"], BuildLitSurfaceHlsl(lightmapped: true, cutout: false, transparent: false))
            ],
            ShaderArchetype.LitCutout =>
            [
                ([], BuildLitSurfaceHlsl(lightmapped: false, cutout: true, transparent: false)),
                (["LIGHTMAP_ON"], BuildLitSurfaceHlsl(lightmapped: true, cutout: true, transparent: false))
            ],
            ShaderArchetype.LitTransparent =>
            [
                ([], BuildLitSurfaceHlsl(lightmapped: false, cutout: false, transparent: true)),
                (["LIGHTMAP_ON"], BuildLitSurfaceHlsl(lightmapped: true, cutout: false, transparent: true))
            ],
            ShaderArchetype.ParticleAdditive => [([], BuildParticleHlsl(mode: 0))],
            ShaderArchetype.ParticleAlphaBlended => [([], BuildParticleHlsl(mode: 1))],
            ShaderArchetype.ParticleMultiply => [([], BuildParticleHlsl(mode: 2))],
            ShaderArchetype.Skybox6Sided => [([], BuildUnlitTexHlsl())],
            ShaderArchetype.SkyboxProcedural => [([], BuildProceduralSkyHlsl())],
            ShaderArchetype.UnlitTexture => [([], BuildUnlitTexHlsl())],
            ShaderArchetype.UnlitTransparent => [([], BuildUnlitTexHlsl())],
            ShaderArchetype.UnlitColor => [([], BuildUnlitColorHlsl())],
            _ => [([], BuildUnlitTexHlsl())]
        };
    }

    private static string BuildUiHlsl(bool clipRect, bool alphaClip) => CommonUnityCbHlsl + $$"""
        float4 _Color;
        float4 _TextureSampleAdd;
        float4 _ClipRect;
        float4 _MainTex_ST;

        Texture2D _MainTex : register(t0);
        SamplerState sampler_MainTex : register(s0);

        struct appdata
        {
            float4 vertex : POSITION;
            float4 color  : COLOR;
            float2 uv     : TEXCOORD0;
        };

        struct v2f
        {
            float4 pos      : SV_POSITION;
            float4 color    : COLOR;
            float2 uv       : TEXCOORD0;
            float4 worldPos : TEXCOORD1;
        };

        v2f vert(appdata v)
        {
            v2f o;
            o.worldPos = v.vertex;
            o.pos = ObjectToClipPos(v.vertex.xyz);
            float2 st = (abs(_MainTex_ST.x) + abs(_MainTex_ST.y) < 0.0001) ? float2(1.0, 1.0) : _MainTex_ST.xy;
            o.uv = v.uv * st + _MainTex_ST.zw;
            o.color = v.color * _Color;
            return o;
        }

        float4 frag(v2f i) : SV_Target
        {
            float4 c = (_MainTex.Sample(sampler_MainTex, i.uv) + _TextureSampleAdd) * i.color;
            {{(clipRect ? "float2 inside = step(_ClipRect.xy, i.worldPos.xy) * step(i.worldPos.xy, _ClipRect.zw); c.a *= inside.x * inside.y;" : "c.a += (_ClipRect.x * 0.0);")}}
            {{(alphaClip ? "clip(c.a - 0.001);" : "")}}
            return c;
        }
        """;

    private static string BuildSpriteHlsl(bool premultiply, bool mask) => CommonUnityCbHlsl + $$"""
        float4 _Color;
        float4 _RendererColor;
        float4 _Flip;
        float _AlphaCutoff;

        Texture2D _MainTex : register(t0);
        SamplerState sampler_MainTex : register(s0);

        struct appdata
        {
            float4 vertex : POSITION;
            float4 color  : COLOR;
            float2 uv     : TEXCOORD0;
        };

        struct v2f
        {
            float4 pos   : SV_POSITION;
            float4 color : COLOR;
            float2 uv    : TEXCOORD0;
        };

        v2f vert(appdata v)
        {
            v2f o;
            float2 flip = (abs(_Flip.x) + abs(_Flip.y) < 0.0001) ? float2(1.0, 1.0) : _Flip.xy;
            float4 rCol = (_RendererColor.a == 0.0 && _RendererColor.r == 0.0 && _RendererColor.g == 0.0 && _RendererColor.b == 0.0)
                ? float4(1.0, 1.0, 1.0, 1.0) : _RendererColor;
            o.pos = ObjectToClipPos(float3(v.vertex.xy * flip, v.vertex.z));
            o.uv = v.uv;
            o.color = v.color * _Color * rCol;
            return o;
        }

        float4 frag(v2f i) : SV_Target
        {
            float4 c = _MainTex.Sample(sampler_MainTex, i.uv) * i.color;
            {{(mask ? "clip(c.a - _AlphaCutoff);" : "")}}
            {{(premultiply ? "c.rgb *= c.a;" : "")}}
            return c;
        }
        """;

    private static string BuildGuiTextureHlsl(bool useClipTex) => CommonUnityCbHlsl + $$"""
        float4 _MainTex_ST;
        float4 _Color;
        float4x4 unity_GUIClipTextureMatrix;

        Texture2D _MainTex : register(t0);
        SamplerState sampler_MainTex : register(s0);
        {{(useClipTex ? "Texture2D _GUIClipTexture : register(t1); SamplerState sampler_GUIClipTexture : register(s1);" : "")}}

        struct appdata
        {
            float4 vertex : POSITION;
            float4 color  : COLOR;
            float2 uv     : TEXCOORD0;
        };

        struct v2f
        {
            float4 pos    : SV_POSITION;
            float4 color  : COLOR;
            float2 uv     : TEXCOORD0;
            float2 clipUv : TEXCOORD1;
        };

        v2f vert(appdata v)
        {
            v2f o;
            o.pos = ObjectToClipPos(v.vertex.xyz);
            float3 eyePos = mul(unity_MatrixV, mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0))).xyz;
            o.clipUv = mul(unity_GUIClipTextureMatrix, float4(eyePos.xy, 0.0, 1.0)).xy;
            o.color = v.color;
            float2 st = (abs(_MainTex_ST.x) + abs(_MainTex_ST.y) < 0.0001) ? float2(1.0, 1.0) : _MainTex_ST.xy;
            o.uv = v.uv * st + _MainTex_ST.zw;
            return o;
        }

        float4 frag(v2f i) : SV_Target
        {
            {{(useClipTex
                ? "float4 c = _MainTex.Sample(sampler_MainTex, i.uv) * i.color; c.a *= _GUIClipTexture.Sample(sampler_GUIClipTexture, i.clipUv).a; return c;"
                : "return 2.0 * _MainTex.Sample(sampler_MainTex, i.uv) * i.color + (_Color * 0.0) + float4(i.clipUv * 0.0, 0.0, 0.0);")}}
        }
        """;

    private static string BuildBlitCopyHlsl() => CommonUnityCbHlsl + """
        float4 _MainTex_ST;
        float4 _Color;

        Texture2D _MainTex : register(t0);
        SamplerState sampler_MainTex : register(s0);

        struct appdata
        {
            float4 vertex : POSITION;
            float2 uv     : TEXCOORD0;
        };

        struct v2f
        {
            float4 pos : SV_POSITION;
            float2 uv  : TEXCOORD0;
        };

        v2f vert(appdata v)
        {
            v2f o;
            o.pos = ObjectToClipPos(v.vertex.xyz);
            float2 st = (abs(_MainTex_ST.x) + abs(_MainTex_ST.y) < 0.0001) ? float2(1.0, 1.0) : _MainTex_ST.xy;
            o.uv = v.uv * st + _MainTex_ST.zw;
            return o;
        }

        float4 frag(v2f i) : SV_Target
        {
            return _MainTex.Sample(sampler_MainTex, i.uv) + (_Color * 0.0);
        }
        """;

    private static string BuildCubeCopyHlsl() => CommonUnityCbHlsl + """
        TextureCube _MainTex : register(t0);
        SamplerState sampler_MainTex : register(s0);

        struct appdata
        {
            float4 vertex   : POSITION;
            float3 texcoord : TEXCOORD0;
        };

        struct v2f
        {
            float4 pos      : SV_POSITION;
            float3 texcoord : TEXCOORD0;
        };

        v2f vert(appdata v)
        {
            v2f o;
            o.pos = ObjectToClipPos(v.vertex.xyz);
            o.texcoord = v.texcoord;
            return o;
        }

        float4 frag(v2f i) : SV_Target
        {
            return _MainTex.SampleLevel(sampler_MainTex, i.texcoord, 0.0);
        }
        """;

    private static string BuildZeroDistortionHlsl() => CommonUnityCbHlsl + """
        struct appdata { float4 vertex : POSITION; };
        struct v2f { float4 pos : SV_POSITION; };
        v2f vert(appdata v) { v2f o; o.pos = ObjectToClipPos(v.vertex.xyz); return o; }
        float4 frag(v2f i) : SV_Target { return float4(0.0, 0.0, 0.0, 0.0); }
        """;

    private static string BuildCharacterToonHlsl() => CommonUnityCbHlsl + """
        float4 _MainTex_ST;
        float4 _Color;
        float4 _SColor;
        float4 _RimColor;
        float _RimMin;
        float _RimMax;
        float4 _OverlayColor;
        float _OverlayDensity;
        float4 _LightColor0;

        cbuffer UnityPerCamera : register(b3)
        {
            float4 _Time;
            float4 _SinTime;
            float4 _CosTime;
            float4 unity_DeltaTime;
            float3 _WorldSpaceCameraPos;
        };

        cbuffer UnityLighting : register(b4)
        {
            float4 _WorldSpaceLightPos0;
        };

        Texture2D _MainTex : register(t0);
        SamplerState sampler_MainTex : register(s0);

        struct appdata
        {
            float4 vertex : POSITION;
            float3 normal : NORMAL;
            float2 uv     : TEXCOORD0;
        };

        struct v2f
        {
            float4 pos      : SV_POSITION;
            float2 uv       : TEXCOORD0;
            float3 worldNrm : TEXCOORD1;
            float3 worldPos : TEXCOORD2;
        };

        v2f vert(appdata v)
        {
            v2f o;
            float4 wp = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0));
            o.pos = mul(unity_MatrixVP, wp);
            float2 st = (abs(_MainTex_ST.x) + abs(_MainTex_ST.y) < 0.0001) ? float2(1.0, 1.0) : _MainTex_ST.xy;
            o.uv = v.uv * st + _MainTex_ST.zw;
            o.worldNrm = normalize(mul(v.normal, (float3x3)unity_WorldToObject));
            o.worldPos = wp.xyz;
            return o;
        }

        float4 frag(v2f i) : SV_Target
        {
            float4 tex = _MainTex.Sample(sampler_MainTex, i.uv);
            float3 N = normalize(i.worldNrm);
            float3 L = (_WorldSpaceLightPos0.w == 0.0)
                ? normalize(_WorldSpaceLightPos0.xyz + float3(0.0, 0.0001, 0.0))
                : normalize(_WorldSpaceLightPos0.xyz - i.worldPos);
            float halfLambert = dot(N, L) * 0.5 + 0.5;
            float toonStep = smoothstep(0.35, 0.65, halfLambert);

            float3 hiCol = (_Color.r == 0.0 && _Color.g == 0.0 && _Color.b == 0.0) ? float3(0.95, 0.95, 0.95) : _Color.rgb;
            float3 shCol = lerp(hiCol * 0.58, _SColor.rgb, 0.35);
            float3 lit = tex.rgb * lerp(shCol, hiCol * 1.15, toonStep);

            float3 V = normalize(_WorldSpaceCameraPos - i.worldPos);
            float rim = 1.0 - saturate(dot(V, N));
            float rMin = (_RimMax > _RimMin) ? _RimMin : 0.45;
            float rMax = (_RimMax > _RimMin) ? _RimMax : 0.85;
            float rimFactor = smoothstep(rMin, rMax, rim) * _RimColor.a * 0.45;
            lit += _RimColor.rgb * rimFactor;

            // Combat hit-flash (_OverlayDensity animated 0..1 when Kido or enemies take damage)
            lit = lerp(lit, _OverlayColor.rgb, saturate(_OverlayDensity)) + (_LightColor0.rgb * 0.0);
            return float4(lit, tex.a);
        }
        """;

    private static string BuildLitSurfaceHlsl(bool lightmapped, bool cutout, bool transparent) => CommonUnityCbHlsl + $$"""
        float4 _MainTex_ST;
        float4 _Color;
        float _Cutoff;
        float4 _LightColor0;

        cbuffer UnityLighting : register(b3)
        {
            float4 _WorldSpaceLightPos0;
            float4 glstate_lightmodel_ambient;
        };

        {{(lightmapped ? """
        cbuffer UnityLightmaps : register(b4)
        {
            float4 unity_LightmapST;
            float4 unity_DynamicLightmapST;
            float4 unity_Lightmap_HDR;
        };
        Texture2D unity_Lightmap : register(t1);
        SamplerState samplerunity_Lightmap : register(s1);
        """ : "")}}

        Texture2D _MainTex : register(t0);
        SamplerState sampler_MainTex : register(s0);

        struct appdata
        {
            float4 vertex : POSITION;
            float3 normal : NORMAL;
            float2 uv0    : TEXCOORD0;
            {{(lightmapped ? "float2 uv1 : TEXCOORD1;" : "")}}
        };

        struct v2f
        {
            float4 pos      : SV_POSITION;
            float2 uv0      : TEXCOORD0;
            float3 worldNrm : TEXCOORD1;
            {{(lightmapped ? "float2 lmUv : TEXCOORD2;" : "")}}
        };

        v2f vert(appdata v)
        {
            v2f o;
            o.pos = ObjectToClipPos(v.vertex.xyz);
            float2 st = (abs(_MainTex_ST.x) + abs(_MainTex_ST.y) < 0.0001) ? float2(1.0, 1.0) : _MainTex_ST.xy;
            o.uv0 = v.uv0 * st + _MainTex_ST.zw;
            o.worldNrm = normalize(mul(v.normal, (float3x3)unity_WorldToObject));
            {{(lightmapped ? "o.lmUv = v.uv1 * unity_LightmapST.xy + unity_LightmapST.zw;" : "")}}
            return o;
        }

        float4 frag(v2f i) : SV_Target
        {
            float4 baseCol = _MainTex.Sample(sampler_MainTex, i.uv0);
            float4 tint = (_Color.a == 0.0 && _Color.r == 0.0 && _Color.g == 0.0 && _Color.b == 0.0)
                ? float4(1.0, 1.0, 1.0, 1.0) : _Color;
            baseCol *= tint;
            {{(cutout ? "clip(baseCol.a - max(_Cutoff, 0.1));" : "")}}

            {{(lightmapped ? """
            float4 lmSample = unity_Lightmap.Sample(samplerunity_Lightmap, i.lmUv);
            float mult = (unity_Lightmap_HDR.x > 0.0) ? unity_Lightmap_HDR.x : 2.0;
            float3 lmRgb = (mult * pow(max(lmSample.a, 0.0001), unity_Lightmap_HDR.y)) * lmSample.rgb;
            float3 finalRgb = baseCol.rgb * max(lmRgb, float3(0.12, 0.12, 0.14)) + (_WorldSpaceLightPos0.xyz * 0.0) + (_LightColor0.rgb * 0.0) + (glstate_lightmodel_ambient.rgb * 0.0);
            """ : """
            float3 N = normalize(i.worldNrm);
            float3 L = normalize(_WorldSpaceLightPos0.xyz + float3(0.25, 0.85, -0.35));
            float ndl = saturate(dot(N, L)) * 0.65 + 0.35;
            float3 lCol = (_LightColor0.r + _LightColor0.g + _LightColor0.b > 0.01) ? _LightColor0.rgb : float3(0.95, 0.95, 0.95);
            float3 amb = max(glstate_lightmodel_ambient.rgb, float3(0.32, 0.32, 0.36));
            float3 finalRgb = baseCol.rgb * saturate(amb + lCol * ndl);
            """)}}

            return float4(finalRgb, {{(transparent ? "baseCol.a" : "1.0")}});
        }
        """;

    private static string BuildParticleHlsl(int mode) => CommonUnityCbHlsl + $$"""
        float4 _MainTex_ST;
        float4 _TintColor;
        float4 _Color;

        Texture2D _MainTex : register(t0);
        SamplerState sampler_MainTex : register(s0);

        struct appdata
        {
            float4 vertex : POSITION;
            float4 color  : COLOR;
            float2 uv     : TEXCOORD0;
        };

        struct v2f
        {
            float4 pos   : SV_POSITION;
            float4 color : COLOR;
            float2 uv    : TEXCOORD0;
        };

        v2f vert(appdata v)
        {
            v2f o;
            o.pos = ObjectToClipPos(v.vertex.xyz);
            float2 st = (abs(_MainTex_ST.x) + abs(_MainTex_ST.y) < 0.0001) ? float2(1.0, 1.0) : _MainTex_ST.xy;
            o.uv = v.uv * st + _MainTex_ST.zw;
            bool hasTint = (_TintColor.r + _TintColor.g + _TintColor.b + _TintColor.a) > 0.001;
            bool hasCol = (_Color.r + _Color.g + _Color.b + _Color.a) > 0.001;
            float4 matTint = hasTint ? (_TintColor * 2.0) : (hasCol ? _Color : float4(1.0, 1.0, 1.0, 1.0));
            o.color = v.color * matTint;
            return o;
        }

        float4 frag(v2f i) : SV_Target
        {
            float4 c = _MainTex.Sample(sampler_MainTex, i.uv) * i.color;
            {{(mode == 2 ? "return lerp(float4(1.0, 1.0, 1.0, 1.0), c, c.a);" : "return c;")}}
        }
        """;

    private static string BuildUnlitTexHlsl() => CommonUnityCbHlsl + """
        float4 _MainTex_ST;
        float4 _Color;

        Texture2D _MainTex : register(t0);
        SamplerState sampler_MainTex : register(s0);

        struct appdata
        {
            float4 vertex : POSITION;
            float2 uv     : TEXCOORD0;
        };

        struct v2f
        {
            float4 pos : SV_POSITION;
            float2 uv  : TEXCOORD0;
        };

        v2f vert(appdata v)
        {
            v2f o;
            o.pos = ObjectToClipPos(v.vertex.xyz);
            float2 st = (abs(_MainTex_ST.x) + abs(_MainTex_ST.y) < 0.0001) ? float2(1.0, 1.0) : _MainTex_ST.xy;
            o.uv = v.uv * st + _MainTex_ST.zw;
            return o;
        }

        float4 frag(v2f i) : SV_Target
        {
            float4 c = _MainTex.Sample(sampler_MainTex, i.uv);
            bool hasCol = (_Color.r + _Color.g + _Color.b + _Color.a) > 0.001;
            return hasCol ? (c * _Color) : c;
        }
        """;

    private static string BuildUnlitColorHlsl() => CommonUnityCbHlsl + """
        float4 _Color;

        struct appdata { float4 vertex : POSITION; };
        struct v2f { float4 pos : SV_POSITION; };

        v2f vert(appdata v)
        {
            v2f o;
            o.pos = ObjectToClipPos(v.vertex.xyz);
            return o;
        }

        float4 frag(v2f i) : SV_Target
        {
            return _Color;
        }
        """;

    private static string BuildProceduralSkyHlsl() => CommonUnityCbHlsl + """
        float4 _SkyTint;
        float4 _GroundColor;
        float _Exposure;

        struct appdata { float4 vertex : POSITION; };
        struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };

        v2f vert(appdata v)
        {
            v2f o;
            o.pos = ObjectToClipPos(v.vertex.xyz);
            o.dir = v.vertex.xyz;
            return o;
        }

        float4 frag(v2f i) : SV_Target
        {
            float t = saturate(normalize(i.dir).y * 0.5 + 0.5);
            float3 sky = (_SkyTint.r + _SkyTint.g + _SkyTint.b > 0.01) ? _SkyTint.rgb : float3(0.12, 0.16, 0.28);
            float3 gnd = (_GroundColor.r + _GroundColor.g + _GroundColor.b > 0.01) ? _GroundColor.rgb : float3(0.04, 0.05, 0.08);
            float expo = (_Exposure > 0.01) ? _Exposure : 1.0;
            return float4(lerp(gnd, sky, t) * expo, 1.0);
        }
        """;
}

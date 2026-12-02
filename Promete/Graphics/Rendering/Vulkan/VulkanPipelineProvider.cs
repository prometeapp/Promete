using System;
using System.Collections.Generic;
using Silk.NET.Core.Native;
using Silk.NET.Shaderc;
using Silk.NET.Vulkan;

namespace Promete.Graphics.Rendering.Vulkan;

/// <summary>
/// 描画パイプラインの遅延生成とキャッシュを担います。
/// レンダーパス互換性により、パイプラインは「オフスクリーン用」「スワップチェーン用」の 2 系統をキャッシュします。
/// </summary>
internal sealed unsafe class VulkanPipelineProvider : IDisposable
{
    private readonly VulkanContext _ctx;
    private readonly VulkanResourceManager _resources;
    private readonly VulkanShaderManager _shaders;
    private readonly VulkanMaterialSystem _materials;
    private readonly VulkanShaderCompiler _compiler = new();
    private readonly Dictionary<
        (
            PipelineKind Kind,
            PassClass Pass,
            PrimitiveTopology Topology,
            StencilMode Stencil,
            BlendMode Blend
        ),
        Pipeline
    > _cache = [];
    private readonly Dictionary<
        (
            int ShaderId,
            CustomKind Kind,
            PassClass Pass,
            StencilMode Stencil,
            PrimitiveTopology Topology,
            BlendMode Blend
        ),
        Pipeline
    > _customCache = [];
    private readonly Dictionary<
        (int ShaderId, CustomKind Kind),
        PipelineLayout
    > _customLayoutCache = [];

    private PipelineLayout _textureLayout;
    private PipelineLayout _primitiveLayout;
    private PipelineLayout _blitLayout;
    private PipelineLayout _pieLayout;
    private PipelineLayout _deformedLayout;
    private PipelineLayout _maskedLayout;
    private PipelineLayout _stencilWriteLayout;
    private DescriptorSetLayout _emptySetLayout;
    private bool _initialized;
    private bool _disposed;

    public VulkanPipelineProvider(
        VulkanContext ctx,
        VulkanResourceManager resources,
        VulkanShaderManager shaders,
        VulkanMaterialSystem materials
    )
    {
        _ctx = ctx;
        _resources = resources;
        _shaders = shaders;
        _materials = materials;
    }

    /// <summary>描画先レンダーパスの系統。</summary>
    public enum PassClass
    {
        Offscreen,
        Swapchain,
    }

    /// <summary>カスタムシェーダーパイプラインの種別。</summary>
    public enum CustomKind
    {
        /// <summary>インスタンシングスプライト用 (texture_instanced 互換の頂点レイアウト)。</summary>
        Sprite,

        /// <summary>フルスクリーンブリット用 (頂点入力なし)。</summary>
        Blit,

        /// <summary>扇形テクスチャ用 (pie 互換の頂点レイアウトと push constant)。</summary>
        Pie,

        /// <summary>プリミティブ用 (primitive 互換の頂点レイアウトと push constant)。</summary>
        Primitive,

        /// <summary>変形テクスチャ用 (deformed 互換の頂点レイアウトと push constant)。</summary>
        Deformed,
    }

    /// <summary>ステンシルの動作モード。</summary>
    public enum StencilMode
    {
        /// <summary>ステンシルテスト無効。</summary>
        None,

        /// <summary>マスク書き込み (Always/Replace, ref=1, カラー書き込みなし)。</summary>
        WriteMask,

        /// <summary>マスク適用 (Equal, ref=1, 書き込みなし)。</summary>
        TestEqual,
    }

    private enum PipelineKind
    {
        Texture,
        Primitive,
        Blit,
        Pie,
        Deformed,
        Masked,
        StencilWrite,
    }

    private enum VertexLayout
    {
        None,
        Position2D,
        PositionUv,
        PositionUvq,
        InstancedSprite,
    }

    /// <summary>インスタンシングテクスチャ描画用のパイプラインレイアウトを取得します。</summary>
    public PipelineLayout TextureLayout
    {
        get
        {
            EnsureInitialized();
            return _textureLayout;
        }
    }

    /// <summary>プリミティブ描画用のパイプラインレイアウトを取得します。</summary>
    public PipelineLayout PrimitiveLayout
    {
        get
        {
            EnsureInitialized();
            return _primitiveLayout;
        }
    }

    /// <summary>ブリット用のパイプラインレイアウトを取得します。</summary>
    public PipelineLayout BlitLayout
    {
        get
        {
            EnsureInitialized();
            return _blitLayout;
        }
    }

    /// <summary>扇形テクスチャ描画用のパイプラインレイアウトを取得します。</summary>
    public PipelineLayout PieLayout
    {
        get
        {
            EnsureInitialized();
            return _pieLayout;
        }
    }

    /// <summary>変形テクスチャ描画用のパイプラインレイアウトを取得します。</summary>
    public PipelineLayout DeformedLayout
    {
        get
        {
            EnsureInitialized();
            return _deformedLayout;
        }
    }

    /// <summary>アルファマスク合成用のパイプラインレイアウトを取得します。</summary>
    public PipelineLayout MaskedLayout
    {
        get
        {
            EnsureInitialized();
            return _maskedLayout;
        }
    }

    /// <summary>ステンシル書き込み用のパイプラインレイアウトを取得します。</summary>
    public PipelineLayout StencilWriteLayout
    {
        get
        {
            EnsureInitialized();
            return _stencilWriteLayout;
        }
    }

    /// <summary>
    /// カスタムシェーダー用のパイプラインレイアウトを取得します。
    /// シェーダーのリフレクション結果 (追加テクスチャのセット数) に基づいて生成・キャッシュされます。
    /// </summary>
    public PipelineLayout GetCustomLayout(int shaderId, CustomKind kind)
    {
        var key = (shaderId, kind);
        if (_customLayoutCache.TryGetValue(key, out var cached))
            return cached;

        EnsureInitialized();
        var entry = _shaders.Get(shaderId);
        var layout = CreateCustomLayout(kind, entry.MaxSet);
        _customLayoutCache[key] = layout;
        return layout;
    }

    // 以下の blend 引数は、シェーダーの出力形式に合わせて解決済み (BlendMode.Resolve) のものを渡す。
    // null の場合は BlendMode.Normal。

    /// <summary>インスタンシングテクスチャ描画用のパイプラインを取得します。</summary>
    public Pipeline GetTexturePipeline(
        PassClass pass,
        StencilMode stencil = StencilMode.None,
        BlendMode? blend = null
    ) => GetOrCreate(PipelineKind.Texture, pass, PrimitiveTopology.TriangleList, stencil, blend);

    /// <summary>プリミティブ描画用のパイプラインを取得します。</summary>
    public Pipeline GetPrimitivePipeline(
        PassClass pass,
        PrimitiveTopology topology,
        StencilMode stencil = StencilMode.None,
        BlendMode? blend = null
    ) => GetOrCreate(PipelineKind.Primitive, pass, topology, stencil, blend);

    /// <summary>フルスクリーンブリット用のパイプラインを取得します。</summary>
    public Pipeline GetBlitPipeline(PassClass pass) =>
        GetOrCreate(
            PipelineKind.Blit,
            pass,
            PrimitiveTopology.TriangleList,
            StencilMode.None,
            null
        );

    /// <summary>扇形テクスチャ描画用のパイプラインを取得します。</summary>
    public Pipeline GetPiePipeline(
        PassClass pass,
        StencilMode stencil = StencilMode.None,
        BlendMode? blend = null
    ) => GetOrCreate(PipelineKind.Pie, pass, PrimitiveTopology.TriangleList, stencil, blend);

    /// <summary>変形テクスチャ描画用のパイプラインを取得します。</summary>
    public Pipeline GetDeformedPipeline(
        PassClass pass,
        StencilMode stencil = StencilMode.None,
        BlendMode? blend = null
    ) => GetOrCreate(PipelineKind.Deformed, pass, PrimitiveTopology.TriangleList, stencil, blend);

    /// <summary>アルファマスク合成用のパイプラインを取得します。</summary>
    public Pipeline GetMaskedPipeline(PassClass pass) =>
        GetOrCreate(
            PipelineKind.Masked,
            pass,
            PrimitiveTopology.TriangleList,
            StencilMode.None,
            null
        );

    /// <summary>ステンシルへのマスク書き込み用のパイプラインを取得します。</summary>
    public Pipeline GetStencilWritePipeline(PassClass pass) =>
        GetOrCreate(
            PipelineKind.StencilWrite,
            pass,
            PrimitiveTopology.TriangleList,
            StencilMode.WriteMask,
            null
        );

    /// <summary>カスタムシェーダーによるスプライト描画用のパイプラインを取得します。</summary>
    public Pipeline GetCustomSpritePipeline(
        int shaderId,
        PassClass pass,
        StencilMode stencil = StencilMode.None,
        BlendMode? blend = null
    ) =>
        GetOrCreateCustom(
            shaderId,
            CustomKind.Sprite,
            pass,
            stencil,
            PrimitiveTopology.TriangleList,
            blend
        );

    /// <summary>カスタムシェーダーによるフルスクリーンブリット用のパイプラインを取得します。</summary>
    public Pipeline GetCustomBlitPipeline(int shaderId, PassClass pass) =>
        GetOrCreateCustom(
            shaderId,
            CustomKind.Blit,
            pass,
            StencilMode.None,
            PrimitiveTopology.TriangleList,
            null
        );

    /// <summary>カスタムシェーダーによる扇形テクスチャ描画用のパイプラインを取得します。</summary>
    public Pipeline GetCustomPiePipeline(
        int shaderId,
        PassClass pass,
        StencilMode stencil = StencilMode.None,
        BlendMode? blend = null
    ) =>
        GetOrCreateCustom(
            shaderId,
            CustomKind.Pie,
            pass,
            stencil,
            PrimitiveTopology.TriangleList,
            blend
        );

    /// <summary>カスタムシェーダーによる変形テクスチャ描画用のパイプラインを取得します。</summary>
    public Pipeline GetCustomDeformedPipeline(
        int shaderId,
        PassClass pass,
        StencilMode stencil = StencilMode.None,
        BlendMode? blend = null
    ) =>
        GetOrCreateCustom(
            shaderId,
            CustomKind.Deformed,
            pass,
            stencil,
            PrimitiveTopology.TriangleList,
            blend
        );

    /// <summary>カスタムシェーダーによるプリミティブ描画用のパイプラインを取得します。</summary>
    public Pipeline GetCustomPrimitivePipeline(
        int shaderId,
        PassClass pass,
        PrimitiveTopology topology,
        StencilMode stencil = StencilMode.None,
        BlendMode? blend = null
    ) => GetOrCreateCustom(shaderId, CustomKind.Primitive, pass, stencil, topology, blend);

    /// <summary>
    /// 破棄されたカスタムシェーダーのパイプラインをキャッシュから除去します。
    /// </summary>
    public void InvalidateShader(int shaderId)
    {
        var vk = _ctx.Vk;
        var device = _ctx.Device;

        var keys =
            new List<(int, CustomKind, PassClass, StencilMode, PrimitiveTopology, BlendMode)>();
        foreach (var key in _customCache.Keys)
            if (key.ShaderId == shaderId)
                keys.Add(key);
        foreach (var key in keys)
        {
            if (_customCache.Remove(key, out var pipeline))
                _ctx.DeferDestroy(() => vk.DestroyPipeline(device, pipeline, null));
        }

        var layoutKeys = new List<(int, CustomKind)>();
        foreach (var key in _customLayoutCache.Keys)
            if (key.ShaderId == shaderId)
                layoutKeys.Add(key);
        foreach (var key in layoutKeys)
        {
            if (_customLayoutCache.Remove(key, out var layout))
                _ctx.DeferDestroy(() => vk.DestroyPipelineLayout(device, layout, null));
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        var vk = _ctx.Vk;
        var device = _ctx.Device;

        foreach (var pipeline in _cache.Values)
            vk.DestroyPipeline(device, pipeline, null);
        _cache.Clear();
        foreach (var pipeline in _customCache.Values)
            vk.DestroyPipeline(device, pipeline, null);
        _customCache.Clear();
        foreach (var layout in _customLayoutCache.Values)
            vk.DestroyPipelineLayout(device, layout, null);
        _customLayoutCache.Clear();

        if (_initialized)
        {
            vk.DestroyPipelineLayout(device, _textureLayout, null);
            vk.DestroyPipelineLayout(device, _primitiveLayout, null);
            vk.DestroyPipelineLayout(device, _blitLayout, null);
            vk.DestroyPipelineLayout(device, _pieLayout, null);
            vk.DestroyPipelineLayout(device, _deformedLayout, null);
            vk.DestroyPipelineLayout(device, _maskedLayout, null);
            vk.DestroyPipelineLayout(device, _stencilWriteLayout, null);
            vk.DestroyDescriptorSetLayout(device, _emptySetLayout, null);
        }

        _compiler.Dispose();
    }

    private void EnsureInitialized()
    {
        if (_initialized)
            return;

        var vk = _ctx.Vk;
        var device = _ctx.Device;
        var textureSetLayout = _resources.TextureSetLayout;

        // texture: set0 = sampler, push constant = mat4 + float premultipliedInput (両ステージ, 68 bytes)
        {
            var pushConstant = new PushConstantRange(
                ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit,
                0,
                68
            );
            var layoutInfo = new PipelineLayoutCreateInfo
            {
                SType = StructureType.PipelineLayoutCreateInfo,
                SetLayoutCount = 1,
                PSetLayouts = &textureSetLayout,
                PushConstantRangeCount = 1,
                PPushConstantRanges = &pushConstant,
            };
            vk.CreatePipelineLayout(device, in layoutInfo, null, out _textureLayout);
        }

        // primitive: セットなし, push constant = vec4 (fragment)
        {
            var pushConstant = new PushConstantRange(ShaderStageFlags.FragmentBit, 0, 16);
            var layoutInfo = new PipelineLayoutCreateInfo
            {
                SType = StructureType.PipelineLayoutCreateInfo,
                PushConstantRangeCount = 1,
                PPushConstantRanges = &pushConstant,
            };
            vk.CreatePipelineLayout(device, in layoutInfo, null, out _primitiveLayout);
        }

        // blit: set0 = sampler のみ
        {
            var layoutInfo = new PipelineLayoutCreateInfo
            {
                SType = StructureType.PipelineLayoutCreateInfo,
                SetLayoutCount = 1,
                PSetLayouts = &textureSetLayout,
            };
            vk.CreatePipelineLayout(device, in layoutInfo, null, out _blitLayout);
        }

        // pie: set0 = sampler, push constant = mat4 + vec4 + vec2 + vec2 + vec2 + float premultipliedInput (両ステージ, 108 bytes)
        {
            var pushConstant = new PushConstantRange(
                ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit,
                0,
                108
            );
            var layoutInfo = new PipelineLayoutCreateInfo
            {
                SType = StructureType.PipelineLayoutCreateInfo,
                SetLayoutCount = 1,
                PSetLayouts = &textureSetLayout,
                PushConstantRangeCount = 1,
                PPushConstantRanges = &pushConstant,
            };
            vk.CreatePipelineLayout(device, in layoutInfo, null, out _pieLayout);
        }

        // deformed: set0 = sampler, push constant = mat4 + vec4 + float premultipliedInput (両ステージ, 84 bytes)
        {
            var pushConstant = new PushConstantRange(
                ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit,
                0,
                84
            );
            var layoutInfo = new PipelineLayoutCreateInfo
            {
                SType = StructureType.PipelineLayoutCreateInfo,
                SetLayoutCount = 1,
                PSetLayouts = &textureSetLayout,
                PushConstantRangeCount = 1,
                PPushConstantRanges = &pushConstant,
            };
            vk.CreatePipelineLayout(device, in layoutInfo, null, out _deformedLayout);
        }

        // カスタムプリミティブ用の空セットレイアウト (set0 プレースホルダー)
        {
            var layoutInfo = new DescriptorSetLayoutCreateInfo
            {
                SType = StructureType.DescriptorSetLayoutCreateInfo,
                BindingCount = 0,
            };
            vk.CreateDescriptorSetLayout(device, in layoutInfo, null, out _emptySetLayout);
        }

        // masked: set0 = content, set1 = mask, push constant = mat4 + vec4 + float premultipliedInput (両ステージ, 84 bytes)
        {
            var twoTextureLayouts = stackalloc DescriptorSetLayout[2]
            {
                textureSetLayout,
                textureSetLayout,
            };
            var pushConstant = new PushConstantRange(
                ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit,
                0,
                84
            );
            var layoutInfo = new PipelineLayoutCreateInfo
            {
                SType = StructureType.PipelineLayoutCreateInfo,
                SetLayoutCount = 2,
                PSetLayouts = twoTextureLayouts,
                PushConstantRangeCount = 1,
                PPushConstantRanges = &pushConstant,
            };
            vk.CreatePipelineLayout(device, in layoutInfo, null, out _maskedLayout);
        }

        // stencil write: set0 = sampler, push constant = mat4 + vec4 (両ステージ, 80 bytes)
        {
            var pushConstant = new PushConstantRange(
                ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit,
                0,
                80
            );
            var layoutInfo = new PipelineLayoutCreateInfo
            {
                SType = StructureType.PipelineLayoutCreateInfo,
                SetLayoutCount = 1,
                PSetLayouts = &textureSetLayout,
                PushConstantRangeCount = 1,
                PPushConstantRanges = &pushConstant,
            };
            vk.CreatePipelineLayout(device, in layoutInfo, null, out _stencilWriteLayout);
        }

        _initialized = true;
    }

    private Pipeline GetOrCreate(
        PipelineKind kind,
        PassClass pass,
        PrimitiveTopology topology,
        StencilMode stencil,
        BlendMode? blendMode
    )
    {
        // ブレンディングを行わない種別には null が渡され、キーは Normal にそろう
        var blend = blendMode ?? BlendMode.Normal;
        var key = (kind, pass, topology, stencil, blend);
        if (_cache.TryGetValue(key, out var cached))
            return cached;

        EnsureInitialized();
        var pipeline = kind switch
        {
            PipelineKind.Texture => CreateEmbeddedPipeline(
                "texture_instanced",
                "texture_instanced",
                _textureLayout,
                pass,
                PrimitiveTopology.TriangleList,
                blend,
                VertexLayout.InstancedSprite,
                stencil
            ),
            PipelineKind.Primitive => CreateEmbeddedPipeline(
                "primitive",
                "primitive",
                _primitiveLayout,
                pass,
                topology,
                blend,
                VertexLayout.Position2D,
                stencil
            ),
            PipelineKind.Blit => CreateEmbeddedPipeline(
                "blit",
                "blit",
                _blitLayout,
                pass,
                PrimitiveTopology.TriangleList,
                null,
                VertexLayout.None,
                stencil
            ),
            PipelineKind.Pie => CreateEmbeddedPipeline(
                "pie",
                "pie",
                _pieLayout,
                pass,
                PrimitiveTopology.TriangleList,
                blend,
                VertexLayout.PositionUv,
                stencil
            ),
            PipelineKind.Deformed => CreateEmbeddedPipeline(
                "deformed",
                "deformed",
                _deformedLayout,
                pass,
                PrimitiveTopology.TriangleList,
                blend,
                VertexLayout.PositionUvq,
                stencil
            ),
            PipelineKind.Masked => CreateEmbeddedPipeline(
                "masked",
                "masked",
                _maskedLayout,
                pass,
                PrimitiveTopology.TriangleList,
                blend,
                VertexLayout.PositionUv,
                stencil
            ),
            PipelineKind.StencilWrite => CreateEmbeddedPipeline(
                "masked",
                "stencil_mask",
                _stencilWriteLayout,
                pass,
                PrimitiveTopology.TriangleList,
                null,
                VertexLayout.PositionUv,
                StencilMode.WriteMask
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        _cache[key] = pipeline;
        return pipeline;
    }

    private Pipeline GetOrCreateCustom(
        int shaderId,
        CustomKind kind,
        PassClass pass,
        StencilMode stencil,
        PrimitiveTopology topology,
        BlendMode? blendMode
    )
    {
        var blend = blendMode ?? BlendMode.Normal;
        var key = (shaderId, kind, pass, stencil, topology, blend);
        if (_customCache.TryGetValue(key, out var cached))
            return cached;

        EnsureInitialized();
        var entry = _shaders.Get(shaderId);
        var layout = GetCustomLayout(shaderId, kind);
        var (vertexLayout, enableBlend) = kind switch
        {
            CustomKind.Sprite => (VertexLayout.InstancedSprite, true),
            CustomKind.Blit => (VertexLayout.None, false),
            CustomKind.Pie => (VertexLayout.PositionUv, true),
            CustomKind.Deformed => (VertexLayout.PositionUvq, true),
            CustomKind.Primitive => (VertexLayout.Position2D, true),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

        var pipeline = CreatePipeline(
            entry.VertexModule,
            entry.FragmentModule,
            layout,
            pass,
            topology,
            enableBlend ? blend : null,
            vertexLayout,
            stencil
        );
        _customCache[key] = pipeline;
        return pipeline;
    }

    /// <summary>
    /// カスタムシェーダー用のパイプラインレイアウトを生成します。
    /// set0 = メインテクスチャ (Primitive は空)、set1 = Uniform ブロック、
    /// set2 以降 = Material の追加テクスチャ。
    /// </summary>
    private PipelineLayout CreateCustomLayout(CustomKind kind, uint maxSet)
    {
        var vk = _ctx.Vk;
        var device = _ctx.Device;
        var textureSetLayout = _resources.TextureSetLayout;
        var uboSetLayout = _materials.UboSetLayout;

        var setCount = Math.Max(2u, maxSet + 1);

        // デバイス上限を超える set 数を渡すと仕様違反となり、
        // バリデーションレイヤ不在の環境ではドライバ内でアクセス違反を起こす
        // (VUID-VkPipelineLayoutCreateInfo-setLayoutCount-00286)。
        var maxSets = _ctx.MaxBoundDescriptorSets;
        if (setCount > maxSets)
        {
            throw new InvalidOperationException(
                $"カスタムシェーダーが descriptor set {maxSet} を宣言しており、"
                    + $"{setCount} 個のセットが必要ですが、このデバイスがバインドできるのは "
                    + $"{maxSets} 個までです (指定できる set 番号は 0 〜 {maxSets - 1})。"
            );
        }

        var setLayouts = stackalloc DescriptorSetLayout[(int)setCount];
        setLayouts[0] = kind == CustomKind.Primitive ? _emptySetLayout : textureSetLayout;
        setLayouts[1] = uboSetLayout;
        for (var i = 2u; i < setCount; i++)
            setLayouts[i] = textureSetLayout;

        var pushConstant = kind switch
        {
            CustomKind.Sprite => new PushConstantRange(ShaderStageFlags.VertexBit, 0, 64),
            CustomKind.Pie => new PushConstantRange(
                ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit,
                0,
                104
            ),
            CustomKind.Primitive => new PushConstantRange(ShaderStageFlags.FragmentBit, 0, 16),
            CustomKind.Deformed => new PushConstantRange(
                ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit,
                0,
                80
            ),
            _ => default,
        };

        var layoutInfo = new PipelineLayoutCreateInfo
        {
            SType = StructureType.PipelineLayoutCreateInfo,
            SetLayoutCount = setCount,
            PSetLayouts = setLayouts,
            PushConstantRangeCount = kind == CustomKind.Blit ? 0u : 1u,
            PPushConstantRanges = &pushConstant,
        };
        vk.CreatePipelineLayout(device, in layoutInfo, null, out var layout);
        return layout;
    }

    private RenderPass GetRenderPass(PassClass pass) =>
        pass == PassClass.Offscreen ? _ctx.OffscreenClearPass : _ctx.SwapchainPass;

    private Pipeline CreateEmbeddedPipeline(
        string vertexShaderName,
        string fragmentShaderName,
        PipelineLayout layout,
        PassClass pass,
        PrimitiveTopology topology,
        BlendMode? blend,
        VertexLayout vertexLayout,
        StencilMode stencil
    )
    {
        var vertSpv = _compiler.Compile(
            EmbeddedResource.GetResourceAsString(
                $"Promete.Resources.shaders.vulkan.{vertexShaderName}.vert"
            ),
            ShaderKind.VertexShader,
            $"{vertexShaderName}.vert"
        );
        var fragSpv = _compiler.Compile(
            EmbeddedResource.GetResourceAsString(
                $"Promete.Resources.shaders.vulkan.{fragmentShaderName}.frag"
            ),
            ShaderKind.FragmentShader,
            $"{fragmentShaderName}.frag"
        );

        var vertModule = CreateShaderModule(vertSpv);
        var fragModule = CreateShaderModule(fragSpv);

        try
        {
            return CreatePipeline(
                vertModule,
                fragModule,
                layout,
                pass,
                topology,
                blend,
                vertexLayout,
                stencil
            );
        }
        finally
        {
            _ctx.Vk.DestroyShaderModule(_ctx.Device, vertModule, null);
            _ctx.Vk.DestroyShaderModule(_ctx.Device, fragModule, null);
        }
    }

    private Pipeline CreatePipeline(
        ShaderModule vertModule,
        ShaderModule fragModule,
        PipelineLayout layout,
        PassClass pass,
        PrimitiveTopology topology,
        BlendMode? blend,
        VertexLayout vertexLayout,
        StencilMode stencil
    )
    {
        var vk = _ctx.Vk;
        var device = _ctx.Device;

        var entryPoint = (byte*)SilkMarshal.StringToPtr("main");
        var stages = stackalloc PipelineShaderStageCreateInfo[2]
        {
            new PipelineShaderStageCreateInfo
            {
                SType = StructureType.PipelineShaderStageCreateInfo,
                Stage = ShaderStageFlags.VertexBit,
                Module = vertModule,
                PName = entryPoint,
            },
            new PipelineShaderStageCreateInfo
            {
                SType = StructureType.PipelineShaderStageCreateInfo,
                Stage = ShaderStageFlags.FragmentBit,
                Module = fragModule,
                PName = entryPoint,
            },
        };

        // 頂点入力レイアウト
        var bindings = stackalloc VertexInputBindingDescription[2];
        var attributes = stackalloc VertexInputAttributeDescription[8];
        uint bindingCount = 0;
        uint attributeCount = 0;
        switch (vertexLayout)
        {
            case VertexLayout.Position2D:
                bindings[0] = new VertexInputBindingDescription(0, 8, VertexInputRate.Vertex);
                attributes[0] = new VertexInputAttributeDescription(0, 0, Format.R32G32Sfloat, 0);
                bindingCount = 1;
                attributeCount = 1;
                break;
            case VertexLayout.PositionUv:
                bindings[0] = new VertexInputBindingDescription(0, 16, VertexInputRate.Vertex);
                attributes[0] = new VertexInputAttributeDescription(0, 0, Format.R32G32Sfloat, 0);
                attributes[1] = new VertexInputAttributeDescription(1, 0, Format.R32G32Sfloat, 8);
                bindingCount = 1;
                attributeCount = 2;
                break;
            case VertexLayout.PositionUvq:
                bindings[0] = new VertexInputBindingDescription(0, 20, VertexInputRate.Vertex);
                attributes[0] = new VertexInputAttributeDescription(0, 0, Format.R32G32Sfloat, 0);
                attributes[1] = new VertexInputAttributeDescription(
                    1,
                    0,
                    Format.R32G32B32Sfloat,
                    8
                );
                bindingCount = 1;
                attributeCount = 2;
                break;
            case VertexLayout.InstancedSprite:
                bindings[0] = new VertexInputBindingDescription(0, 16, VertexInputRate.Vertex);
                bindings[1] = new VertexInputBindingDescription(1, 96, VertexInputRate.Instance);
                attributes[0] = new VertexInputAttributeDescription(0, 0, Format.R32G32Sfloat, 0);
                attributes[1] = new VertexInputAttributeDescription(1, 0, Format.R32G32Sfloat, 8);
                attributes[2] = new VertexInputAttributeDescription(
                    2,
                    1,
                    Format.R32G32B32A32Sfloat,
                    0
                );
                attributes[3] = new VertexInputAttributeDescription(
                    3,
                    1,
                    Format.R32G32B32A32Sfloat,
                    16
                );
                attributes[4] = new VertexInputAttributeDescription(
                    4,
                    1,
                    Format.R32G32B32A32Sfloat,
                    32
                );
                attributes[5] = new VertexInputAttributeDescription(
                    5,
                    1,
                    Format.R32G32B32A32Sfloat,
                    48
                );
                attributes[6] = new VertexInputAttributeDescription(
                    6,
                    1,
                    Format.R32G32B32A32Sfloat,
                    64
                );
                attributes[7] = new VertexInputAttributeDescription(
                    7,
                    1,
                    Format.R32G32B32A32Sfloat,
                    80
                );
                bindingCount = 2;
                attributeCount = 8;
                break;
        }

        var vertexInput = new PipelineVertexInputStateCreateInfo
        {
            SType = StructureType.PipelineVertexInputStateCreateInfo,
            VertexBindingDescriptionCount = bindingCount,
            PVertexBindingDescriptions = bindings,
            VertexAttributeDescriptionCount = attributeCount,
            PVertexAttributeDescriptions = attributes,
        };

        var inputAssembly = new PipelineInputAssemblyStateCreateInfo
        {
            SType = StructureType.PipelineInputAssemblyStateCreateInfo,
            Topology = topology,
        };

        var viewportState = new PipelineViewportStateCreateInfo
        {
            SType = StructureType.PipelineViewportStateCreateInfo,
            ViewportCount = 1,
            ScissorCount = 1,
        };

        var rasterization = new PipelineRasterizationStateCreateInfo
        {
            SType = StructureType.PipelineRasterizationStateCreateInfo,
            PolygonMode = PolygonMode.Fill,
            CullMode = CullModeFlags.None,
            FrontFace = FrontFace.Clockwise,
            LineWidth = 1f,
        };

        var multisample = new PipelineMultisampleStateCreateInfo
        {
            SType = StructureType.PipelineMultisampleStateCreateInfo,
            RasterizationSamples = SampleCountFlags.Count1Bit,
        };

        // ブレンディングしない場合 (blend が null) も、係数は Normal の値で埋めておく。
        // ステンシル書き込みモードではカラーバッファへ書き込まない
        var blendValue = blend ?? BlendMode.Normal;
        var blendAttachment = new PipelineColorBlendAttachmentState
        {
            BlendEnable = blend is not null,
            SrcColorBlendFactor = ToVulkan(blendValue.ColorSrcFactor),
            DstColorBlendFactor = ToVulkan(blendValue.ColorDstFactor),
            ColorBlendOp = ToVulkan(blendValue.ColorOperation),
            SrcAlphaBlendFactor = ToVulkan(blendValue.AlphaSrcFactor),
            DstAlphaBlendFactor = ToVulkan(blendValue.AlphaDstFactor),
            AlphaBlendOp = ToVulkan(blendValue.AlphaOperation),
            ColorWriteMask =
                stencil == StencilMode.WriteMask
                    ? 0
                    : ColorComponentFlags.RBit
                        | ColorComponentFlags.GBit
                        | ColorComponentFlags.BBit
                        | ColorComponentFlags.ABit,
        };

        var stencilOp = stencil switch
        {
            StencilMode.WriteMask => new StencilOpState
            {
                FailOp = StencilOp.Keep,
                PassOp = StencilOp.Replace,
                DepthFailOp = StencilOp.Keep,
                CompareOp = CompareOp.Always,
                CompareMask = 0xFF,
                WriteMask = 0xFF,
                Reference = 1,
            },
            StencilMode.TestEqual => new StencilOpState
            {
                FailOp = StencilOp.Keep,
                PassOp = StencilOp.Keep,
                DepthFailOp = StencilOp.Keep,
                CompareOp = CompareOp.Equal,
                CompareMask = 0xFF,
                WriteMask = 0x00,
                Reference = 1,
            },
            _ => default,
        };

        var depthStencil = new PipelineDepthStencilStateCreateInfo
        {
            SType = StructureType.PipelineDepthStencilStateCreateInfo,
            DepthTestEnable = false,
            DepthWriteEnable = false,
            StencilTestEnable = stencil != StencilMode.None,
            Front = stencilOp,
            Back = stencilOp,
        };

        var colorBlend = new PipelineColorBlendStateCreateInfo
        {
            SType = StructureType.PipelineColorBlendStateCreateInfo,
            AttachmentCount = 1,
            PAttachments = &blendAttachment,
        };

        var dynamicStates = stackalloc DynamicState[2]
        {
            DynamicState.Viewport,
            DynamicState.Scissor,
        };
        var dynamicState = new PipelineDynamicStateCreateInfo
        {
            SType = StructureType.PipelineDynamicStateCreateInfo,
            DynamicStateCount = 2,
            PDynamicStates = dynamicStates,
        };

        var createInfo = new GraphicsPipelineCreateInfo
        {
            SType = StructureType.GraphicsPipelineCreateInfo,
            StageCount = 2,
            PStages = stages,
            PVertexInputState = &vertexInput,
            PInputAssemblyState = &inputAssembly,
            PViewportState = &viewportState,
            PRasterizationState = &rasterization,
            PMultisampleState = &multisample,
            PColorBlendState = &colorBlend,
            PDepthStencilState = pass == PassClass.Offscreen ? &depthStencil : null,
            PDynamicState = &dynamicState,
            Layout = layout,
            RenderPass = GetRenderPass(pass),
            Subpass = 0,
        };

        var result = vk.CreateGraphicsPipelines(
            device,
            default,
            1,
            in createInfo,
            null,
            out var pipeline
        );

        SilkMarshal.Free((nint)entryPoint);

        if (result != Result.Success)
            throw new InvalidOperationException($"パイプラインの作成に失敗しました: {result}");
        return pipeline;
    }

    private static BlendOp ToVulkan(BlendOperation operation) =>
        operation switch
        {
            BlendOperation.Add => BlendOp.Add,
            BlendOperation.Subtract => BlendOp.Subtract,
            BlendOperation.ReverseSubtract => BlendOp.ReverseSubtract,
            BlendOperation.Min => BlendOp.Min,
            BlendOperation.Max => BlendOp.Max,
            _ => throw new NotSupportedException($"未対応のブレンド演算です: {operation}"),
        };

    private static Silk.NET.Vulkan.BlendFactor ToVulkan(BlendFactor factor) =>
        factor switch
        {
            BlendFactor.Zero => Silk.NET.Vulkan.BlendFactor.Zero,
            BlendFactor.One => Silk.NET.Vulkan.BlendFactor.One,
            BlendFactor.SrcColor => Silk.NET.Vulkan.BlendFactor.SrcColor,
            BlendFactor.OneMinusSrcColor => Silk.NET.Vulkan.BlendFactor.OneMinusSrcColor,
            BlendFactor.DstColor => Silk.NET.Vulkan.BlendFactor.DstColor,
            BlendFactor.OneMinusDstColor => Silk.NET.Vulkan.BlendFactor.OneMinusDstColor,
            BlendFactor.SrcAlpha => Silk.NET.Vulkan.BlendFactor.SrcAlpha,
            BlendFactor.OneMinusSrcAlpha => Silk.NET.Vulkan.BlendFactor.OneMinusSrcAlpha,
            BlendFactor.DstAlpha => Silk.NET.Vulkan.BlendFactor.DstAlpha,
            BlendFactor.OneMinusDstAlpha => Silk.NET.Vulkan.BlendFactor.OneMinusDstAlpha,
            _ => throw new NotSupportedException($"未対応のブレンド係数です: {factor}"),
        };

    private ShaderModule CreateShaderModule(byte[] spirv)
    {
        fixed (byte* code = spirv)
        {
            var createInfo = new ShaderModuleCreateInfo
            {
                SType = StructureType.ShaderModuleCreateInfo,
                CodeSize = (nuint)spirv.Length,
                PCode = (uint*)code,
            };
            var result = _ctx.Vk.CreateShaderModule(
                _ctx.Device,
                in createInfo,
                null,
                out var module
            );
            if (result != Result.Success)
                throw new InvalidOperationException(
                    $"シェーダーモジュールの作成に失敗しました: {result}"
                );
            return module;
        }
    }
}

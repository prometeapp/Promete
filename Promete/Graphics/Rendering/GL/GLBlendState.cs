using System;
using Silk.NET.OpenGL;

namespace Promete.Graphics.Rendering.GL;

/// <summary>
/// <see cref="BlendMode"/> を OpenGL のブレンディング設定に反映するヘルパーです。
/// </summary>
internal static class GLBlendState
{
    private static readonly BlendMode LegacyBlendMode = BlendMode.Normal.ToStraightAlpha();

    /// <summary>
    /// ノードの描画用にブレンディングを有効にし、設定を反映します。
    /// </summary>
    /// <param name="gl">GL コンテキスト。</param>
    /// <param name="mode">ブレンディングの方法。null の場合は <see cref="BlendMode.Normal"/>。</param>
    /// <param name="material">描画に使うマテリアル。null の場合は標準シェーダー (premultiplied alpha を出力) とみなします。</param>
    public static void Apply(Silk.NET.OpenGL.GL gl, BlendMode? mode, Material? material)
    {
        var premultiplied = material?.Shader.PremultipliedOutput ?? true;
        Apply(gl, (mode ?? BlendMode.Normal).Resolve(premultiplied));
    }

    /// <summary>
    /// ブレンディングを有効にし、指定した設定をそのまま反映します。
    /// </summary>
    /// <param name="gl">GL コンテキスト。</param>
    /// <param name="mode">反映するブレンディングの方法。</param>
    public static void Apply(Silk.NET.OpenGL.GL gl, BlendMode mode)
    {
        gl.Enable(GLEnum.Blend);
        gl.BlendEquationSeparate(ToGL(mode.ColorOperation), ToGL(mode.AlphaOperation));
        gl.BlendFuncSeparate(
            ToGL(mode.ColorSrcFactor),
            ToGL(mode.ColorDstFactor),
            ToGL(mode.AlphaSrcFactor),
            ToGL(mode.AlphaDstFactor)
        );
    }

    /// <summary>
    /// ブレンディングの設定を、合成モード導入前 (v2.3 まで) に標準ランナーが残していた状態へ戻します。
    /// </summary>
    /// <remarks>
    /// 利用者が登録した独自のランナーが、ブレンディングの設定を前の状態に頼っていても、
    /// 直前のノードの合成モード (減算など) の影響を受けないようにするためのものです。
    /// </remarks>
    /// <param name="gl">GL コンテキスト。</param>
    public static void Restore(Silk.NET.OpenGL.GL gl) => Apply(gl, LegacyBlendMode);

    private static GLEnum ToGL(BlendOperation operation) =>
        operation switch
        {
            BlendOperation.Add => GLEnum.FuncAdd,
            BlendOperation.Subtract => GLEnum.FuncSubtract,
            BlendOperation.ReverseSubtract => GLEnum.FuncReverseSubtract,
            BlendOperation.Min => GLEnum.Min,
            BlendOperation.Max => GLEnum.Max,
            _ => throw new NotSupportedException($"未対応のブレンド演算です: {operation}"),
        };

    private static BlendingFactor ToGL(BlendFactor factor) =>
        factor switch
        {
            BlendFactor.Zero => BlendingFactor.Zero,
            BlendFactor.One => BlendingFactor.One,
            BlendFactor.SrcColor => BlendingFactor.SrcColor,
            BlendFactor.OneMinusSrcColor => BlendingFactor.OneMinusSrcColor,
            BlendFactor.DstColor => BlendingFactor.DstColor,
            BlendFactor.OneMinusDstColor => BlendingFactor.OneMinusDstColor,
            BlendFactor.SrcAlpha => BlendingFactor.SrcAlpha,
            BlendFactor.OneMinusSrcAlpha => BlendingFactor.OneMinusSrcAlpha,
            BlendFactor.DstAlpha => BlendingFactor.DstAlpha,
            BlendFactor.OneMinusDstAlpha => BlendingFactor.OneMinusDstAlpha,
            _ => throw new NotSupportedException($"未対応のブレンド係数です: {factor}"),
        };
}

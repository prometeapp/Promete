using System.Collections.Generic;
using Promete.Graphics;

namespace Promete;

/// <summary>
/// スクリーンへのブリット処理を抽象化するインターフェースです。
/// </summary>
public interface IScreenBlitter
{
    /// <summary>
    /// 全描画のキャプチャ先 RenderTexture を取得します。
    /// </summary>
    public RenderTexture ScreenRenderTexture { get; }

    /// <summary>
    /// ポストプロセスを適用し終えた、最後のフレームの描画結果を取得します。
    /// </summary>
    /// <remarks>
    /// 内容は <see cref="BlitToScreen"/> のたびに変わります。フレームをまたいで保持せず、使うたびに取得してください。
    /// </remarks>
    public Texture2D OutputTexture => ScreenRenderTexture.Texture;

    /// <summary>
    /// ポストプロセスマテリアルを順番に適用してスクリーンへブリットします。
    /// </summary>
    /// <param name="materials">
    /// 適用するマテリアルのリスト。空の場合はデフォルトシェーダーで直接ブリットします。
    /// </param>
    public void BlitToScreen(IReadOnlyList<Material> materials);
}

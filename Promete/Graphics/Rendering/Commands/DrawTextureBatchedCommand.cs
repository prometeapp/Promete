using System.Collections.Generic;

namespace Promete.Graphics.Rendering.Commands;

/// <summary>
/// 同テクスチャの <see cref="DrawTextureCommand"/> を集約したバッチ描画コマンドです。
/// <see cref="RenderCommandQueue"/> が <see cref="DrawTextureCommand"/> を受け取った際に
/// 自動的に生成・マージします。フレームをまたいで再利用されます。
/// </summary>
public sealed class DrawTextureBatchedCommand : IRenderCommand
{
    /// <summary>バッチ内の全アイテムで共通のテクスチャ。</summary>
    public Texture2D Texture { get; private set; }

    /// <summary>バッチ内の全アイテムで共通のマテリアル。null の場合はデフォルトシェーダー。</summary>
    public Material? Material { get; private set; }

    /// <summary>バッチ内の全アイテムで共通のブレンディングの方法 (v2.4~)。</summary>
    public BlendMode BlendMode { get; private set; } = BlendMode.Normal;

    /// <summary>バッチ内の個別描画アイテム。</summary>
    public List<DrawTextureCommand> Items { get; } = new(512);

    internal void Reset(DrawTextureCommand first)
    {
        Texture = first.Texture;
        Material = first.Material;
        BlendMode = first.BlendMode ?? BlendMode.Normal;
        Items.Clear();
        Items.Add(first);
    }

    /// <summary>同テクスチャのコマンドをバッチに追加します。</summary>
    internal void Add(DrawTextureCommand cmd) => Items.Add(cmd);
}

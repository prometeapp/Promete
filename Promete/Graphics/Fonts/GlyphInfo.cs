namespace Promete.Graphics.Fonts;

/// <summary>
/// 行を組み立てるために必要なグリフの情報を表します。ラスタライズは行われていません。
/// </summary>
public readonly record struct GlyphInfo
{
    /// <summary>
    /// このグリフを提供する <see cref="IGlyphSource" /> を取得します。
    /// フォールバックチェーンを辿った結果、実際にグリフを持っていたソースが格納されます。
    /// </summary>
    public required IGlyphSource Source { get; init; }

    /// <summary>
    /// <see cref="Source" /> 内でのグリフのインデックスを取得します。
    /// </summary>
    public required uint GlyphIndex { get; init; }

    /// <summary>
    /// このグリフに対応するコードポイントを取得します。
    /// </summary>
    public required int Codepoint { get; init; }

    /// <summary>
    /// 次のグリフまでの送り幅を取得します。
    /// </summary>
    public required float Advance { get; init; }
}

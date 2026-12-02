using System;
using System.IO;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Promete.AssetPacker.Tasks;

/// <summary>
/// アセットパッケージの難読化に使う鍵を決めます。固定の鍵 (<c>PrometeAssetKey</c>) があればそれを、無ければ <c>obj/</c> に保存した自動生成の鍵を使います。
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Key"/> が空 (空白だけを含む) でなければ固定の鍵として検証し、<see cref="KeyFile"/> には触れません。
/// 64 文字の 16 進数でなければ <c>PROMETE1030</c> を報告します (メッセージに値そのものは含めません)。
/// </para>
/// <para>
/// <see cref="Key"/> が空なら、<see cref="KeyFile"/> の鍵を使い回します。ファイルが無いか、中身が鍵として読めなければ、新しい鍵を生成して書き込みます
/// (ディレクトリが無ければ作ります)。ビルドのたびに生成すると、中身が変わらなくてもパッケージが毎回変わるため、使い回します。
/// <c>dotnet clean</c> でファイルが消えると、次のビルドで作り直されます。読み書きに失敗したら <c>PROMETE1031</c> を報告します。
/// </para>
/// <para>鍵とその指紋は、ログに出しません。</para>
/// </remarks>
public sealed class ResolvePrometeAssetKey : Task
{
    /// <summary>
    /// 固定の鍵 (<c>$(PrometeAssetKey)</c>)。空なら自動生成の鍵を使います。
    /// </summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>
    /// 自動生成の鍵を保存するファイル (<c>obj/</c> の下。例: <c>$(IntermediateOutputPath)$(AssemblyName).promete-assets.key</c>)。
    /// 中身は 64 文字の小文字の 16 進数 (改行なし) です。
    /// </summary>
    [Required]
    public string KeyFile { get; set; } = string.Empty;

    /// <summary>
    /// 決めた鍵 (64 文字の小文字の 16 進数)。属性とパッケージの書き出しに使います。
    /// </summary>
    [Output]
    public string ResolvedKey { get; private set; } = string.Empty;

    /// <summary>
    /// 鍵の指紋 (<see cref="AssetKeyFormat.ComputeFingerprint"/>)。インクリメンタルビルドの指紋に書きます。
    /// </summary>
    [Output]
    public string KeyFingerprint { get; private set; } = string.Empty;

    /// <summary>
    /// 固定の鍵 (<see cref="Key"/>) を使ったかどうか。<see langword="false"/> なら自動生成の鍵 (<see cref="KeyFile"/>) です。
    /// </summary>
    [Output]
    public bool IsFixed { get; private set; }

    /// <summary>
    /// この実行で新しい鍵を生成して <see cref="KeyFile"/> に書いたかどうか。
    /// </summary>
    [Output]
    public bool Generated { get; private set; }

    /// <inheritdoc />
    public override bool Execute()
    {
        if (!string.IsNullOrWhiteSpace(Key))
        {
            if (!AssetKeyFormat.TryParse(Key, out var fixedKey))
            {
                LogError(
                    ErrorCodes.InvalidKey,
                    "PrometeAssetKey は 64 文字の 16 進数 (32 バイト) にしてください。"
                );
                return false;
            }

            Apply(fixedKey, isFixed: true, generated: false);
            return true;
        }

        try
        {
            if (TryReadSavedKey(out var savedKey))
            {
                Apply(savedKey, isFixed: false, generated: false);
                return true;
            }

            var key = AssetKeyFormat.Generate();
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(KeyFile)));
            File.WriteAllText(KeyFile, AssetKeyFormat.ToHex(key));
            Apply(key, isFixed: false, generated: true);
            return true;
        }
        catch (Exception ex)
            when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
        {
            LogError(
                ErrorCodes.KeyFileFailed,
                $"自動生成の鍵を '{KeyFile}' に読み書きできません: {ex.Message}"
            );
            return false;
        }
    }

    /// <summary>
    /// 保存済みの自動生成の鍵を読みます。ファイルが無い、または鍵として読めなければ <see langword="false"/> を返します。
    /// </summary>
    /// <param name="key">読めた鍵 (32 バイト)。読めなかった場合は空の配列。</param>
    /// <returns>鍵を読めたら <see langword="true"/>。</returns>
    private bool TryReadSavedKey(out byte[] key)
    {
        key = new byte[0];
        return File.Exists(KeyFile) && AssetKeyFormat.TryParse(File.ReadAllText(KeyFile), out key);
    }

    /// <summary>
    /// 決まった鍵を出力のプロパティに設定します。鍵そのものはログに出さず、指紋だけを残します。
    /// </summary>
    /// <param name="key">決まった鍵 (32 バイト)。</param>
    /// <param name="isFixed">固定の鍵 (<see cref="Key"/>) なら <see langword="true"/>。</param>
    /// <param name="generated">この実行で新しく生成したなら <see langword="true"/>。</param>
    private void Apply(byte[] key, bool isFixed, bool generated)
    {
        ResolvedKey = AssetKeyFormat.ToHex(key);
        KeyFingerprint = AssetKeyFormat.ComputeFingerprint(key);
        IsFixed = isFixed;
        Generated = generated;
    }

    /// <summary>
    /// エラーを報告します。メッセージは書式として扱われないように <c>{0}</c> の引数で渡します。
    /// </summary>
    /// <param name="code">エラーのコード。</param>
    /// <param name="message">メッセージ。</param>
    private void LogError(string code, string message) =>
        Log.LogError(null, code, null, null, 0, 0, 0, 0, "{0}", message);
}

namespace Promete.Coroutines;

/// <summary>
/// コルーチンの最初の処理をいつ実行するかを表します。
/// </summary>
public enum CoroutineStartTiming
{
    /// <summary>
    /// 次に <see cref="CoroutineManager" /> が更新されるときに最初の処理を実行します。
    /// </summary>
    NextFrame = 0,

    /// <summary>
    /// 開始したその場で最初の処理を実行し、最初の <c>yield return</c> まで進めます。
    /// </summary>
    Immediate,
}

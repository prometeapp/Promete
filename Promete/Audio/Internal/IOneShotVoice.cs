using System;

namespace Promete.Audio.Internal;

/// <summary>
/// 再生中の単発再生を1つ表します。<see cref="Dispose"/> で再生を止め、資源を解放します。
/// </summary>
internal interface IOneShotVoice : IDisposable
{
    /// <summary>
    /// 再生が終端まで達したかどうかを取得します。
    /// </summary>
    public bool IsFinished { get; }
}

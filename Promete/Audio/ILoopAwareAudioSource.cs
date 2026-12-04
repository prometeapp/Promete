namespace Promete.Audio;

/// <summary>
/// ループ開始位置の通知を受け取るオーディオソースです。
/// </summary>
internal interface ILoopAwareAudioSource
{
    /// <summary>
    /// ループ開始位置 (フレーム単位) を通知します。
    /// </summary>
    public void NotifyLoopStart(int loopStartFrames);
}

namespace Promete.Audio;

/// <summary>
/// ループ開始位置を前もって知ることで、ループの瞬間の読み出しを軽くできるオーディオソースです。
/// <see cref="AudioRenderPipeline"/> は、ループ再生中にソースから読み出す前に、ループ開始位置を通知します。
/// </summary>
internal interface ILoopAwareAudioSource
{
    /// <summary>
    /// ループ再生中であり、いずれ指定した位置から読み出すことを通知します。毎回のレンダリングで呼ばれます。
    /// </summary>
    /// <param name="loopStartFrames">ループ開始位置（フレーム単位）。ソースの長さに収まるようクランプ済みです。</param>
    public void NotifyLoopStart(int loopStartFrames);
}

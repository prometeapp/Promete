using System;
using System.Threading;
using System.Threading.Tasks;

namespace Promete.Audio.Internal;

/// <summary>
/// 単発再生を1回行い、再生の終了またはキャンセルまで待つ処理です。
/// </summary>
internal static class OneShotPlayback
{
    /// <summary>
    /// <paramref name="start"/> で再生を始め、再生が終わるかキャンセルされるまで待ちます。
    /// 再生が終わった後・キャンセルされた後のどちらでも、音声は必ず1回だけ解放されます。
    /// </summary>
    /// <param name="start">再生を始め、再生中の単発再生を返します。</param>
    /// <param name="cancellationToken">再生を止めるためのトークン。</param>
    /// <returns>再生が終わるか、キャンセルされると完了するタスク。</returns>
    public static async ValueTask RunAsync(
        Func<IOneShotVoice> start,
        CancellationToken cancellationToken
    )
    {
        if (cancellationToken.IsCancellationRequested)
            return;

        // start の実行中にキャンセルされた場合に備え、start より前に登録する。
        // gate は start の間も保持するため、キャンセル側は start が終わるまで待つ。
        var gate = new object();
        IOneShotVoice? voice = null;
        var isReleased = false;

        void Release()
        {
            lock (gate)
            {
                if (voice is null || isReleased)
                    return;

                isReleased = true;
                voice.Dispose();
            }
        }

        using var registration = cancellationToken.Register(Release);

        try
        {
            lock (gate)
            {
                if (cancellationToken.IsCancellationRequested)
                    return;

                voice = start();
            }

            while (true)
            {
                lock (gate)
                {
                    if (isReleased)
                        return;

                    if (voice is { IsFinished: true })
                    {
                        Release();
                        return;
                    }
                }

                await Task.Delay(1);
            }
        }
        finally
        {
            // IsFinished などが例外を投げても、登録を解除する前に音声を解放する。
            Release();
        }
    }
}

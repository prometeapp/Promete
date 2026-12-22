using System;
using System.Threading;
using System.Threading.Tasks;
using Promete.Audio.Internal;
using Silk.NET.OpenAL;

namespace Promete.Audio;

/// <summary>
/// OpenAL を用いる、既定の <see cref="IAudioProvider"/> の実装です。
/// </summary>
internal sealed class OpenALAudioProvider : IAudioProvider
{
    private OpenALAudioProvider() { }

    /// <summary>
    /// 共有のインスタンスを取得します。
    /// </summary>
    public static OpenALAudioProvider Shared { get; } = new();

    public IAudioOutput CreateOutput()
    {
        return new OpenALAudioOutput(AudioDevice.Acquire(), ownsDevice: true);
    }

    public ValueTask PlayOneShotAsync(IAudioSource source, float gain, float pitch, float pan)
    {
        return PlayOneShotAsync(source, gain, pitch, pan, CancellationToken.None);
    }

    public async ValueTask PlayOneShotAsync(
        IAudioSource source,
        float gain,
        float pitch,
        float pan,
        CancellationToken cancellationToken
    )
    {
        var frames =
            source.Frames
            ?? throw new ArgumentException(
                "PlayOneShot requires AudioSource which has determined length."
            );

        var floatBuffer = new float[frames * source.Channels];
        source.FillSamples(floatBuffer, 0);
        var buffer = ToInt16Buffer(floatBuffer);
        var bufferFormat = GetBufferFormat(source);
        var sampleRate = source.SampleRate;

        var gate = new object();
        var isReleased = false;
        AudioDevice? device = null;
        ALSource? alSrc = null;
        ALBuffer? alBuf = null;

        void Release()
        {
            lock (gate)
            {
                if (isReleased)
                    return;

                isReleased = true;
                if (device is null)
                    return;

                // ソースに結び付いたバッファは、ソースを消すまで解放できない。
                if (alSrc is { } src)
                {
                    device.Al.SourceStop(src.Handle);
                    src.Dispose();
                }

                alBuf?.Dispose();
                device.Dispose();
            }
        }

        // 再生の準備中にキャンセルされても、解放が済むまでキャンセル側を待たせる必要がある。
        // デバイスが開いたままプロセスが終了すると、Windows では異常終了する。
        using var registration = cancellationToken.Register(Release);

        try
        {
            lock (gate)
            {
                if (isReleased)
                    return;

                device = AudioDevice.Acquire();
                var al = device.Al;
                alSrc = new ALSource(al);
                alBuf = new ALBuffer(al);
                var srcHandle = alSrc.Value.Handle;
                var bufHandle = alBuf.Value.Handle;

                al.BufferData(bufHandle, bufferFormat, buffer, sampleRate);
                al.SourceQueueBuffers(srcHandle, new uint[] { bufHandle });
                al.SetSourceProperty(srcHandle, SourceFloat.Gain, gain);
                al.SetSourceProperty(srcHandle, SourceFloat.Pitch, pitch);
                var z = MathF.Abs(pan) < 1.0f ? -MathF.Sqrt(1.0f - (pan * pan)) : 0.0f;
                al.SetSourceProperty(srcHandle, SourceVector3.Position, pan, 0, z);
                al.SetSourceProperty(srcHandle, SourceBoolean.SourceRelative, true);
                al.SetSourceProperty(srcHandle, SourceFloat.MaxDistance, 1);
                al.SetSourceProperty(srcHandle, SourceFloat.ReferenceDistance, 0.5f);
                al.SourcePlay(srcHandle);
            }

            while (true)
            {
                lock (gate)
                {
                    if (isReleased)
                        return;

                    device.Al.GetSourceProperty(
                        alSrc.Value.Handle,
                        GetSourceInteger.BuffersProcessed,
                        out var buffersProcessed
                    );
                    if (buffersProcessed >= 1)
                        return;
                }

                await Task.Delay(1);
            }
        }
        finally
        {
            Release();
        }
    }

    private static BufferFormat GetBufferFormat(IAudioSource source)
    {
        return source.Channels switch
        {
            1 => BufferFormat.Mono16,
            2 => BufferFormat.Stereo16,
            _ => throw new NotSupportedException("Unsupported format."),
        };
    }

    /// <summary>
    /// float PCM (-1.0～1.0) を16bit整数PCMの新しい配列へクランプ付きで変換します。
    /// </summary>
    private static short[] ToInt16Buffer(ReadOnlySpan<float> source)
    {
        var result = new short[source.Length];
        for (var i = 0; i < source.Length; i++)
        {
            var clamped = Math.Clamp(source[i], -1f, 1f);
            result[i] = (short)(clamped * short.MaxValue);
        }

        return result;
    }
}

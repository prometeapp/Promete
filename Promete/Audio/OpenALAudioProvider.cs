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

        await OneShotPlayback.RunAsync(
            () => OpenALOneShotVoice.Start(buffer, bufferFormat, sampleRate, gain, pitch, pan),
            cancellationToken
        );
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

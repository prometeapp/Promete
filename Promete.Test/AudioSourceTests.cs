using System.IO;
using FluentAssertions;
using Promete.Audio;

namespace Promete.Test;

/// <summary>
/// <see cref="IAudioSource"/> の各実装（<see cref="WaveAudioSource"/>, <see cref="VorbisAudioSource"/>）の契約を検証するテストです。
/// </summary>
public class AudioSourceTests
{
    // Wave フォーマット読み込みテスト
    [Fact]
    public void Wave_8bit_LoadsExpectedValues()
    {
        // 8bit unsigned PCM: 0, 64, 128, 192, 255 という階段波
        var wave = LoadWave(Write8BitWave([0, 64, 128, 192, 255], 1, 8000));

        wave.Channels.Should().Be(1);
        wave.SampleRate.Should().Be(8000);
        wave.Frames.Should().Be(5);

        var buffer = new float[5];
        var (filledFrames, isFinished) = wave.FillSamples(buffer, 0);

        filledFrames.Should().Be(5);
        isFinished.Should().BeTrue();
        buffer[0].Should().BeApproximately(-1f, 0.01f);
        buffer[1].Should().BeApproximately(-64 / 128f, 0.01f);
        buffer[2].Should().BeApproximately(0f, 0.01f);
        buffer[3].Should().BeApproximately(64 / 128f, 0.01f);
        buffer[4].Should().BeApproximately(127 / 128f, 0.01f);
    }

    [Fact]
    public void Wave_16bit_LoadsExpectedValues()
    {
        short[] samples = [short.MinValue, -16384, 0, 16384, short.MaxValue];
        var wave = LoadWave(Write16BitWave(samples, 1, 44100));

        wave.Channels.Should().Be(1);
        wave.SampleRate.Should().Be(44100);
        wave.Frames.Should().Be(5);

        var buffer = new float[5];
        var (filledFrames, isFinished) = wave.FillSamples(buffer, 0);

        filledFrames.Should().Be(5);
        isFinished.Should().BeTrue();
        for (var i = 0; i < samples.Length; i++)
            buffer[i].Should().BeApproximately(samples[i] / (float)short.MaxValue, 0.001f);
    }

    [Fact]
    public void Wave_24bit_LoadsExpectedValues()
    {
        int[] samples = [-8388608, -4194304, 0, 4194304, 8388607];
        var wave = LoadWave(Write24BitWave(samples, 1, 44100));

        wave.Frames.Should().Be(5);

        var buffer = new float[5];
        var (filledFrames, isFinished) = wave.FillSamples(buffer, 0);

        filledFrames.Should().Be(5);
        isFinished.Should().BeTrue();
        for (var i = 0; i < samples.Length; i++)
            buffer[i].Should().BeApproximately(samples[i] / 8388608f, 0.001f);
    }

    [Fact]
    public void Wave_32bitFloat_LoadsExpectedValues()
    {
        float[] samples = [-1f, -0.5f, 0f, 0.5f, 0.999f];
        var wave = LoadWave(Write32BitFloatWave(samples, 1, 44100));

        wave.Frames.Should().Be(5);

        var buffer = new float[5];
        var (filledFrames, isFinished) = wave.FillSamples(buffer, 0);

        filledFrames.Should().Be(5);
        isFinished.Should().BeTrue();
        for (var i = 0; i < samples.Length; i++)
            buffer[i].Should().BeApproximately(samples[i], 0.0001f);
    }

    [Fact]
    public void Wave_Stereo16bit_InterleavesChannelsCorrectly()
    {
        // L, R, L, R ... の順にインターリーブされていることを検証
        short[] samples = [1000, -1000, 2000, -2000];
        var wave = LoadWave(Write16BitWave(samples, 2, 44100));

        wave.Channels.Should().Be(2);
        wave.Frames.Should().Be(2);

        var buffer = new float[4];
        var (filledFrames, _) = wave.FillSamples(buffer, 0);

        filledFrames.Should().Be(2);
        buffer[0].Should().BeApproximately(1000 / (float)short.MaxValue, 0.001f);
        buffer[1].Should().BeApproximately(-1000 / (float)short.MaxValue, 0.001f);
        buffer[2].Should().BeApproximately(2000 / (float)short.MaxValue, 0.001f);
        buffer[3].Should().BeApproximately(-2000 / (float)short.MaxValue, 0.001f);
    }

    // FillSamples 振る舞いテスト
    [Fact]
    public void Wave_FillSamples_RespectsOffsetFrames()
    {
        short[] samples = [0, 100, 200, 300, 400];
        var wave = LoadWave(Write16BitWave(samples, 1, 44100));

        var buffer = new float[2];
        var (filledFrames, isFinished) = wave.FillSamples(buffer, 2);

        filledFrames.Should().Be(2);
        isFinished.Should().BeFalse();
        buffer[0].Should().BeApproximately(200 / (float)short.MaxValue, 0.001f);
        buffer[1].Should().BeApproximately(300 / (float)short.MaxValue, 0.001f);
    }

    [Fact]
    public void Wave_FillSamples_DoesNotWriteBeyondBufferLength()
    {
        short[] samples = [0, 100, 200, 300, 400];
        var wave = LoadWave(Write16BitWave(samples, 1, 44100));

        // バッファ長より読み込めるサンプル数が多い場合でも、バッファ長を超えて書き込まないことを検証
        var buffer = new float[3];
        var sentinel = 12345f;
        var extended = new float[4];
        buffer.CopyTo(extended, 0);
        extended[3] = sentinel;

        var (filledFrames, isFinished) = wave.FillSamples(extended.AsSpan(0, 3), 0);

        filledFrames.Should().Be(3);
        isFinished.Should().BeFalse();
        extended[3]
            .Should()
            .Be(sentinel, "FillSamples must not write past the given buffer length");
    }

    [Fact]
    public void Wave_FillSamples_IsFinished_ExactlyAtEnd()
    {
        short[] samples = [0, 100, 200];
        var wave = LoadWave(Write16BitWave(samples, 1, 44100));

        var buffer = new float[3];
        var (filledFrames, isFinished) = wave.FillSamples(buffer, 0);

        filledFrames.Should().Be(3);
        isFinished.Should().BeTrue();
    }

    [Fact]
    public void Wave_FillSamples_IsFinished_WhenOffsetPastEnd()
    {
        short[] samples = [0, 100, 200];
        var wave = LoadWave(Write16BitWave(samples, 1, 44100));

        var buffer = new float[3];
        var (filledFrames, isFinished) = wave.FillSamples(buffer, 10);

        filledFrames.Should().Be(0);
        isFinished.Should().BeTrue();
    }

    // Vorbis フォーマットテスト
    [Fact]
    public void VorbisAudioSource_CanLoad()
    {
        var initialize = () => new VorbisAudioSource("./assets/amaebi.ogg");

        initialize.Should().NotThrow();
    }

    [Fact]
    public void VorbisAudioSource_Properties_AreValid()
    {
        using var vorbis = new VorbisAudioSource("./assets/amaebi.ogg");

        vorbis.Frames.Should().NotBeNull();
        vorbis.Frames!.Value.Should().BeGreaterThan(0);
        vorbis.Channels.Should().BeGreaterThan(0);
        vorbis.SampleRate.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task VorbisAudioSource_FillSamples_ProducesValuesInRangeAndReachesEnd()
    {
        using var vorbis = new VorbisAudioSource("./assets/amaebi.ogg");

        // デコードスレッドの完了を待つ
        while (!vorbis.IsLoadingFinished)
            await Task.Delay(10);

        var totalFrames = vorbis.Frames!.Value;
        var buffer = new float[totalFrames * vorbis.Channels];
        var (filledFrames, isFinished) = vorbis.FillSamples(buffer, 0);

        filledFrames.Should().Be(totalFrames);
        isFinished.Should().BeTrue();

        foreach (var sample in buffer)
            sample.Should().BeInRange(-1f, 1f);
    }

    [Fact]
    public void VorbisAudioSource_IsLoadingFinished_IsTrueFromStart()
    {
        using var vorbis = new VorbisAudioSource(VorbisPath);

        vorbis.IsLoadingFinished.Should().BeTrue();
        vorbis.LoadedSize.Should().Be(vorbis.Frames!.Value * vorbis.Channels);
    }

    [Fact]
    public void VorbisAudioSource_SequentialReads_MatchFullDecode()
    {
        using var vorbis = new VorbisAudioSource(VorbisPath);
        var reference = VorbisReference.Value;
        var channels = vorbis.Channels;
        var buffer = new float[1024 * channels];

        var offset = 0;
        var isFinished = false;
        while (!isFinished)
        {
            (var filled, isFinished) = vorbis.FillSamples(buffer, offset);
            AssertMatchesReference(
                buffer.AsSpan(0, filled * channels),
                reference,
                offset,
                channels
            );
            offset += filled;
        }

        offset.Should().Be(vorbis.Frames);
    }

    [Fact]
    public void VorbisAudioSource_RandomOffsets_MatchFullDecode()
    {
        using var vorbis = new VorbisAudioSource(VorbisPath);
        var reference = VorbisReference.Value;
        var channels = vorbis.Channels;
        var totalFrames = vorbis.Frames!.Value;
        var buffer = new float[2048 * channels];

        // 前へ進む位置と後ろへ戻る位置を混ぜる
        int[] offsets =
        [
            totalFrames / 2,
            totalFrames / 4,
            totalFrames - 100,
            0,
            1,
            totalFrames / 3,
            totalFrames / 3 + 2048,
            totalFrames / 3 + 5000,
        ];

        foreach (var offset in offsets)
        {
            var (filled, isFinished) = vorbis.FillSamples(buffer, offset);
            var expectedFrames = Math.Min(2048, totalFrames - offset);

            filled.Should().Be(expectedFrames);
            isFinished.Should().Be(offset + expectedFrames >= totalFrames);
            AssertMatchesReference(
                buffer.AsSpan(0, filled * channels),
                reference,
                offset,
                channels
            );
        }
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.4)]
    [InlineData(0.95)]
    public void VorbisAudioSource_LoopWithNotifiedStart_DoesNotDecodeFromBeginning(double loopRatio)
    {
        using var vorbis = new VorbisAudioSource(VorbisPath);
        ILoopAwareAudioSource loopAware = vorbis;
        var reference = VorbisReference.Value;
        var channels = vorbis.Channels;
        var totalFrames = vorbis.Frames!.Value;
        var loopStart = (int)(totalFrames * loopRatio);
        var buffer = new float[1024 * channels];

        // パイプラインと同じく、読み出しのたびにループ開始位置を通知しながら終端まで読む
        for (var loop = 0; loop < 2; loop++)
        {
            var offset = loop == 0 ? 0 : loopStart;
            var isFinished = false;
            while (!isFinished)
            {
                loopAware.NotifyLoopStart(loopStart);
                (var filled, isFinished) = vorbis.FillSamples(buffer, offset);
                offset += filled;
            }
        }

        loopAware.NotifyLoopStart(loopStart);
        var (loopFilled, _) = vorbis.FillSamples(buffer, loopStart);

        AssertMatchesReference(
            buffer.AsSpan(0, loopFilled * channels),
            reference,
            loopStart,
            channels
        );
        vorbis
            .CatchUpFrames.Should()
            .Be(0, "ループ開始位置で待機するデコーダーが間に合っているはず");
    }

    [Fact]
    public void VorbisAudioSource_InterleavedReaders_MatchFullDecode()
    {
        // 1 つのソースを 2 つのプレイヤーで共有した場合を模す
        using var vorbis = new VorbisAudioSource(VorbisPath);
        var reference = VorbisReference.Value;
        var channels = vorbis.Channels;
        var buffer = new float[1024 * channels];

        var a = 0;
        var b = vorbis.Frames!.Value / 2;
        for (var i = 0; i < 50; i++)
        {
            var (filledA, _) = vorbis.FillSamples(buffer, a);
            AssertMatchesReference(buffer.AsSpan(0, filledA * channels), reference, a, channels);
            a += filledA;

            var (filledB, _) = vorbis.FillSamples(buffer, b);
            AssertMatchesReference(buffer.AsSpan(0, filledB * channels), reference, b, channels);
            b += filledB;
        }

        vorbis
            .CatchUpFrames.Should()
            .Be(vorbis.Frames!.Value / 2, "2 つ目の位置へ初回に読み進めた分だけのはず");
    }

    [Fact]
    public void VorbisAudioSource_FillSamplesAfterDispose_ReturnsFinished()
    {
        var vorbis = new VorbisAudioSource(VorbisPath);
        vorbis.Dispose();

        var (filled, isFinished) = vorbis.FillSamples(new float[1024 * vorbis.Channels], 0);

        filled.Should().Be(0);
        isFinished.Should().BeTrue();
    }

    [Fact]
    public void VorbisAudioSource_FromStream_ClosesStream()
    {
        var stream = new MemoryStream(File.ReadAllBytes(VorbisPath));

        using var vorbis = new VorbisAudioSource(stream);

        stream.CanRead.Should().BeFalse();
        vorbis.Frames.Should().Be(VorbisReference.Value.Length / vorbis.Channels);
    }

    [Fact]
    public void VorbisAudioSource_LoopThroughAudioPlayer_DoesNotDecodeFromBeginning()
    {
        var output = new CaptureAudioOutput();
        using var audioPlayer = new AudioPlayer(output);
        using var vorbis = new VorbisAudioSource(VorbisPath);
        var loopStart = vorbis.Frames!.Value / 2;
        var looped = false;
        audioPlayer.Loop += (_, _) => looped = true;

        audioPlayer.Play(vorbis, loopStart);
        for (var i = 0; i < 20_000 && !looped; i++)
            output.RenderNext();

        looped.Should().BeTrue();
        vorbis.CatchUpFrames.Should().Be(0);
    }

    private const string VorbisPath = "./assets/amaebi.ogg";

    /// <summary>
    /// NVorbis で先頭から順に全体をデコードした結果。比較の基準にする。
    /// </summary>
    private static readonly Lazy<float[]> VorbisReference = new(() =>
    {
        using var reader = new NVorbis.VorbisReader(VorbisPath);
        var samples = new float[reader.TotalSamples * reader.Channels];
        var filled = 0;
        int read;
        while (
            (
                read = reader.ReadSamples(
                    samples.AsSpan(filled, Math.Min(8192, samples.Length - filled))
                )
            ) > 0
        )
        {
            filled += read;
        }

        return samples;
    });

    private static void AssertMatchesReference(
        ReadOnlySpan<float> actual,
        float[] reference,
        int offsetFrames,
        int channels
    )
    {
        var expected = reference.AsSpan(offsetFrames * channels, actual.Length);
        for (var i = 0; i < actual.Length; i++)
        {
            if (actual[i] != expected[i])
            {
                throw new Xunit.Sdk.XunitException(
                    $"フレーム {offsetFrames + (i / channels)} のサンプルが基準と異なります: {actual[i]} != {expected[i]}"
                );
            }
        }
    }

    // Private helpers
    private static WaveAudioSource LoadWave(byte[] wavBytes)
    {
        var path = Path.GetTempFileName();
        File.WriteAllBytes(path, wavBytes);
        try
        {
            return new WaveAudioSource(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static byte[] Write8BitWave(byte[] samples, short channels, int sampleRate) =>
        BuildWaveFile(1, 8, channels, sampleRate, samples);

    private static byte[] Write16BitWave(short[] samples, short channels, int sampleRate)
    {
        var raw = new byte[samples.Length * 2];
        Buffer.BlockCopy(samples, 0, raw, 0, raw.Length);
        return BuildWaveFile(1, 16, channels, sampleRate, raw);
    }

    private static byte[] Write24BitWave(int[] samples, short channels, int sampleRate)
    {
        var raw = new byte[samples.Length * 3];
        for (var i = 0; i < samples.Length; i++)
        {
            var value = samples[i];
            raw[i * 3] = (byte)(value & 0xFF);
            raw[(i * 3) + 1] = (byte)((value >> 8) & 0xFF);
            raw[(i * 3) + 2] = (byte)((value >> 16) & 0xFF);
        }

        return BuildWaveFile(1, 24, channels, sampleRate, raw);
    }

    private static byte[] Write32BitFloatWave(float[] samples, short channels, int sampleRate)
    {
        var raw = new byte[samples.Length * 4];
        Buffer.BlockCopy(samples, 0, raw, 0, raw.Length);
        return BuildWaveFile(3, 32, channels, sampleRate, raw);
    }

    /// <summary>
    /// 指定されたフォーマットとPCMデータから、最小限のWaveファイルバイト列を構築します。
    /// </summary>
    private static byte[] BuildWaveFile(
        short formatTag,
        short bitsPerSample,
        short channels,
        int sampleRate,
        byte[] data
    )
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        var blockAlign = (short)(channels * (bitsPerSample / 8));
        var byteRate = sampleRate * blockAlign;

        writer.Write("RIFF"u8.ToArray());
        writer.Write(36 + data.Length);
        writer.Write("WAVE"u8.ToArray());

        writer.Write("fmt "u8.ToArray());
        writer.Write(16);
        writer.Write(formatTag);
        writer.Write(channels);
        writer.Write(sampleRate);
        writer.Write(byteRate);
        writer.Write(blockAlign);
        writer.Write(bitsPerSample);

        writer.Write("data"u8.ToArray());
        writer.Write(data.Length);
        writer.Write(data);

        return ms.ToArray();
    }
}

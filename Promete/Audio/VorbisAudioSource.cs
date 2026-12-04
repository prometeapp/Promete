using System;
using System.IO;
using System.Threading;
using NVorbis;

namespace Promete.Audio;

/// <summary>
/// Ogg Vorbis形式のデータを表すオーディオソースです。
/// </summary>
public class VorbisAudioSource : IAudioSource, ILoopAwareAudioSource, IDisposable
{
    // NVorbis の SeekTo は位置によって無限ループ・例外・ずれを起こすため使わない (Promete.Web/DESIGN_NOTES.md §3.4)
    private const int ScratchFrames = 4096;

    private readonly Lock _lock = new();
    private readonly byte[] _data;
    private readonly int _totalFrames;
    private readonly float[] _scratch;
    private Decoder? _playing;
    private Decoder? _standby;
    private int? _loopStart;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="VorbisAudioSource"/> class.
    /// 指定されたパスからVorbisオーディオソースを初期化します。
    /// </summary>
    public VorbisAudioSource(string path)
        : this(File.ReadAllBytes(path)) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="VorbisAudioSource"/> class.
    /// 指定されたストリームからVorbisオーディオソースを初期化します。
    /// </summary>
    public VorbisAudioSource(Stream stream)
        : this(ReadAllAndClose(stream)) { }

    private VorbisAudioSource(byte[] data)
    {
        _data = data;
        _playing = CreateDecoder();

        Channels = _playing.Reader.Channels;
        SampleRate = _playing.Reader.SampleRate;
        _totalFrames = (int)_playing.Reader.TotalSamples;
        Frames = _totalFrames;
        _scratch = new float[ScratchFrames * Channels];
    }

    /// <summary>
    /// 読み込まれているサンプルのサイズを取得します。
    /// </summary>
    public int LoadedSize => _totalFrames * Channels;

    /// <summary>
    /// 全てのサンプルが読み込まれているかどうかを取得します。
    /// </summary>
    public bool IsLoadingFinished => true;

    /// <summary>
    /// 総フレーム数を取得します。
    /// </summary>
    public int? Frames { get; private set; }

    /// <summary>
    /// チャンネル数を取得します。
    /// </summary>
    public int Channels { get; init; }

    /// <summary>
    /// サンプリングレートを取得します。
    /// </summary>
    public int SampleRate { get; init; }

    /// <summary>
    /// 再生側の読み出しで読み捨てたフレーム数の累計です (テスト用)。
    /// </summary>
    internal long CatchUpFrames { get; private set; }

    /// <summary>
    /// サンプルデータを指定されたバッファに読み込みます。
    /// </summary>
    /// <returns></returns>
    public (int FilledFrames, bool IsFinished) FillSamples(Span<float> buffer, int offsetFrames)
    {
        lock (_lock)
        {
            if (_disposed)
                return (0, true);

            var offset = Math.Clamp(offsetFrames, 0, _totalFrames);
            var framesToRead = Math.Min(buffer.Length / Channels, _totalFrames - offset);
            if (framesToRead <= 0)
                return (0, true);

            var decoder = AcquirePlayingDecoder(offset);
            var filledFrames = ReadFrames(decoder, buffer[..(framesToRead * Channels)]);
            var playingPosition = decoder.Position;
            if (decoder.Ended || playingPosition >= _totalFrames)
            {
                decoder.Reader.Dispose();
                _playing = null;
            }

            AdvanceStandby(filledFrames, playingPosition);

            var isFinished = offset + filledFrames >= _totalFrames || filledFrames < framesToRead;
            return (filledFrames, isFinished);
        }
    }

    void ILoopAwareAudioSource.NotifyLoopStart(int loopStartFrames)
    {
        lock (_lock)
        {
            if (_disposed)
                return;

            _loopStart = Math.Clamp(loopStartFrames, 0, Math.Max(0, _totalFrames - 1));
            if (_standby is not null && _standby.Position > _loopStart)
            {
                _standby.Reader.Dispose();
                _standby = null;
            }
        }
    }

    /// <summary>
    /// このオブジェクトのリソースを解放します。
    /// </summary>
    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
                return;
            _disposed = true;

            _playing?.Reader.Dispose();
            _standby?.Reader.Dispose();
            _playing = null;
            _standby = null;
        }

        GC.SuppressFinalize(this);
    }

    private static byte[] ReadAllAndClose(Stream stream)
    {
        using (stream)
        {
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return memory.ToArray();
        }
    }

    private Decoder AcquirePlayingDecoder(int offset)
    {
        var playingUsable = _playing is not null && _playing.Position <= offset;
        var standbyUsable = _standby is not null && _standby.Position <= offset;

        if (standbyUsable && (!playingUsable || _standby!.Position > _playing!.Position))
        {
            _playing?.Reader.Dispose();
            _playing = _standby;
            _standby = null;
        }
        else if (!playingUsable)
        {
            _playing?.Reader.Dispose();
            _playing = CreateDecoder();
        }

        var playing = _playing!;
        CatchUpFrames += offset - playing.Position;
        Skip(playing, offset - playing.Position);
        return playing;
    }

    private void AdvanceStandby(int filledFrames, long playingPosition)
    {
        if (_loopStart is not { } target)
            return;

        _standby ??= CreateDecoder();
        var remaining = target - _standby.Position;
        if (remaining <= 0)
            return;

        var framesUntilEnd = Math.Max(1, _totalFrames - playingPosition);
        var budget = Math.Max(
            2L * filledFrames,
            (long)Math.Ceiling(2.0 * remaining * filledFrames / framesUntilEnd)
        );
        Skip(_standby, Math.Min(remaining, budget));
    }

    private Decoder CreateDecoder() =>
        new(new VorbisReader(new MemoryStream(_data, writable: false), closeOnDispose: true));

    private int ReadFrames(Decoder decoder, Span<float> buffer)
    {
        var filledSamples = 0;
        while (filledSamples < buffer.Length)
        {
            var read = decoder.Reader.ReadSamples(buffer[filledSamples..]);
            if (read == 0)
            {
                decoder.Ended = true;
                break;
            }

            filledSamples += read;
        }

        var frames = filledSamples / Channels;
        decoder.Position += frames;
        return frames;
    }

    private void Skip(Decoder decoder, long frames)
    {
        while (frames > 0 && !decoder.Ended)
        {
            var chunk = (int)Math.Min(frames, ScratchFrames);
            frames -= ReadFrames(decoder, _scratch.AsSpan(0, chunk * Channels));
        }
    }

    private sealed class Decoder(VorbisReader reader)
    {
        public VorbisReader Reader { get; } = reader;

        public long Position { get; set; }

        public bool Ended { get; set; }
    }
}

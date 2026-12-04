using System;
using System.Collections.Generic;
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
    private const int MaxLoopTargets = 4;
    private const int MaxPlayingDecoders = 4;
    private const int ScratchFrames = 4096;

    private readonly Lock _lock = new();
    private readonly byte[] _data;
    private readonly int _totalFrames;
    private readonly List<Decoder> _decoders = [];
    private readonly List<int> _loopTargets = [];
    private readonly float[] _scratch;
    private long _useCounter;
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
        var first = CreateDecoder();

        Channels = first.Reader.Channels;
        SampleRate = first.Reader.SampleRate;
        _totalFrames = (int)first.Reader.TotalSamples;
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

            var decoder = AcquireDecoder(offset);
            var filledFrames = ReadFrames(decoder, buffer[..(framesToRead * Channels)]);
            var reachedEnd = decoder.Ended || decoder.Position >= _totalFrames;
            if (reachedEnd)
                RemoveDecoder(decoder);

            PrepareLoopDecoders(filledFrames, decoder.Position);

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

            var target = Math.Clamp(loopStartFrames, 0, Math.Max(0, _totalFrames - 1));
            var index = _loopTargets.IndexOf(target);
            if (index == 0)
                return;
            if (index > 0)
                _loopTargets.RemoveAt(index);
            _loopTargets.Insert(0, target);

            if (_loopTargets.Count <= MaxLoopTargets)
                return;

            var evicted = _loopTargets[^1];
            _loopTargets.RemoveAt(_loopTargets.Count - 1);
            for (var i = _decoders.Count - 1; i >= 0; i--)
            {
                if (_decoders[i].StandbyFor == evicted)
                    RemoveDecoder(_decoders[i]);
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

            foreach (var decoder in _decoders)
                decoder.Reader.Dispose();
            _decoders.Clear();
            _loopTargets.Clear();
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

    private Decoder AcquireDecoder(int offset)
    {
        Decoder? exact = null;
        Decoder? behind = null;
        foreach (var decoder in _decoders)
        {
            if (decoder.Position == offset)
            {
                if (exact is null || (exact.StandbyFor is not null && decoder.StandbyFor is null))
                    exact = decoder;
            }
            else if (
                decoder.Position < offset
                && (behind is null || decoder.Position > behind.Position)
            )
            {
                behind = decoder;
            }
        }

        var chosen = exact ?? behind ?? CreateDecoder();
        chosen.StandbyFor = null;
        chosen.LastUsed = ++_useCounter;
        CatchUpFrames += offset - chosen.Position;
        Skip(chosen, offset - chosen.Position);
        TrimPlayingDecoders(chosen);
        return chosen;
    }

    private void PrepareLoopDecoders(int filledFrames, long playingPosition)
    {
        var framesUntilEnd = Math.Max(1, _totalFrames - playingPosition);
        foreach (var target in _loopTargets)
        {
            Decoder? standby = null;
            foreach (var decoder in _decoders)
            {
                if (decoder.StandbyFor == target)
                {
                    standby = decoder;
                    break;
                }
            }

            if (standby is null)
            {
                standby = CreateDecoder();
                standby.StandbyFor = target;
            }

            var remaining = target - standby.Position;
            if (remaining <= 0)
                continue;

            var budget = Math.Max(
                2L * filledFrames,
                (long)Math.Ceiling(2.0 * remaining * filledFrames / framesUntilEnd)
            );
            Skip(standby, Math.Min(remaining, budget));
        }
    }

    private void TrimPlayingDecoders(Decoder keep)
    {
        while (true)
        {
            var count = 0;
            Decoder? oldest = null;
            foreach (var decoder in _decoders)
            {
                if (decoder.StandbyFor is not null)
                    continue;
                count++;
                if (decoder != keep && (oldest is null || decoder.LastUsed < oldest.LastUsed))
                    oldest = decoder;
            }

            if (count <= MaxPlayingDecoders || oldest is null)
                return;
            RemoveDecoder(oldest);
        }
    }

    private Decoder CreateDecoder()
    {
        var reader = new VorbisReader(
            new MemoryStream(_data, writable: false),
            closeOnDispose: true
        );
        var decoder = new Decoder(reader);
        _decoders.Add(decoder);
        return decoder;
    }

    private void RemoveDecoder(Decoder decoder)
    {
        decoder.Reader.Dispose();
        _decoders.Remove(decoder);
    }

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
            var read = ReadFrames(decoder, _scratch.AsSpan(0, chunk * Channels));
            frames -= read;
        }
    }

    private sealed class Decoder(VorbisReader reader)
    {
        public VorbisReader Reader { get; } = reader;

        public long Position { get; set; }

        public int? StandbyFor { get; set; }

        public long LastUsed { get; set; }

        public bool Ended { get; set; }
    }
}

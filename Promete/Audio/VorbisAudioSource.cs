using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using NVorbis;

namespace Promete.Audio;

/// <summary>
/// Ogg Vorbis形式のデータを表すオーディオソースです。
/// </summary>
/// <remarks>
/// <para>
/// (v2.5~) 全体を前もってデコードせず、<see cref="FillSamples"/> が呼ばれたときに、要求された範囲だけをデコードします。
/// メモリに保持するのは圧縮されたままのファイルの内容だけで、別スレッドも使いません。
/// </para>
/// <para>
/// 再生位置を前に戻すとき (<see cref="AudioPlayer.Time"/> を減らす、途中から再生し直す等) は、
/// ファイルの先頭からその位置までデコードし直すため、曲の長さに応じた時間がかかります。
/// ループ再生の巻き戻しは、ループ開始位置で待機するデコーダーを前もって用意するため、この影響を受けません。
/// </para>
/// </remarks>
public class VorbisAudioSource : IAudioSource, ILoopAwareAudioSource, IDisposable
{
    // NVorbis の SeekTo は、0.10.5 では位置によって無限ループや例外を起こし、
    // 1.0.0-rc.2 でも位置によっては数百フレームずれる (計測は Promete.Web/DESIGN_NOTES.md §3.4)。
    // そのため SeekTo は使わず、先頭から順に読むデコーダーだけで位置を合わせる。
    private const int MaxLoopTargets = 4;
    private const int MaxPlayingDecoders = 4;
    private const int ScratchFrames = 4096;

    private readonly Lock _lock = new();
    private readonly byte[] _data;
    private readonly int _totalFrames;
    private readonly List<Decoder> _decoders = [];

    // 通知されたループ開始位置。先頭ほど最近通知されたもの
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
    /// <remarks>
    /// ストリームの内容はこのコンストラクターの中ですべて読み込まれ、ストリームは閉じられます。
    /// </remarks>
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
    /// <remarks>
    /// (v2.5~) 必要な範囲をその場でデコードするようになったため、常に全体のサンプル数 (<see cref="Frames"/> × <see cref="Channels"/>) を返します。
    /// </remarks>
    public int LoadedSize => _totalFrames * Channels;

    /// <summary>
    /// 全てのサンプルが読み込まれているかどうかを取得します。
    /// </summary>
    /// <remarks>
    /// (v2.5~) 必要な範囲をその場でデコードするようになったため、常に <c>true</c> を返します。
    /// </remarks>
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
    /// 再生側の読み出しのために、その場で読み捨てたフレーム数の累計です (テスト用)。
    /// ループの巻き戻しで待機中のデコーダーが使えていれば増えません。
    /// </summary>
    internal long CatchUpFrames { get; private set; }

    /// <summary>
    /// サンプルデータを指定されたバッファに読み込みます。
    /// </summary>
    /// <remarks>
    /// 指定した範囲をこの呼び出しの中でデコードします。直前の読み出しより前の位置を指定すると、
    /// 先頭からデコードし直すため時間がかかります。
    /// </remarks>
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

            // 総フレーム数より手前でデコーダーが尽きた場合 (壊れたファイル等) も終端として扱う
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

            // 長く通知されていないループ開始位置の待機デコーダーを片付ける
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

    /// <summary>
    /// 指定した位置から読み出すデコーダーを選び、その位置まで読み進めます。
    /// ちょうどその位置にいるものを優先し、なければ手前にいるもののうち最も近いものを使います。
    /// どれも先へ進んでいる場合は、新しいデコーダーを先頭から読み進めます。
    /// </summary>
    private Decoder AcquireDecoder(int offset)
    {
        Decoder? exact = null;
        Decoder? behind = null;
        foreach (var decoder in _decoders)
        {
            if (decoder.Position == offset)
            {
                // 待機中のものは、再生中のものが同じ位置にいなければ使う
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

    /// <summary>
    /// 通知されたループ開始位置ごとに、そこで待機するデコーダーを用意して読み進めます。
    /// 再生しているデコーダーが終端に着くより前に、ループ開始位置へ着くだけの量を読み進めます。
    /// </summary>
    /// <param name="filledFrames">今回の読み出しで再生側が進んだフレーム数。</param>
    /// <param name="playingPosition">再生しているデコーダーの現在位置。</param>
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

            // 再生側の 2 倍の速さを基本にし、ループ区間が短い場合は終端までに間に合う速さに上げる
            var budget = Math.Max(
                2L * filledFrames,
                (long)Math.Ceiling(2.0 * remaining * filledFrames / framesUntilEnd)
            );
            Skip(standby, Math.Min(remaining, budget));
        }
    }

    /// <summary>
    /// 再生用のデコーダーが増えすぎたら、長く使われていないものから片付けます。待機中のものは対象外です。
    /// </summary>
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

    /// <summary>
    /// バッファが埋まるか、デコーダーが尽きるまで読みます。読んだフレーム数を返します。
    /// </summary>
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

    /// <summary>
    /// 指定したフレーム数だけ読み捨てます。
    /// </summary>
    private void Skip(Decoder decoder, long frames)
    {
        while (frames > 0 && !decoder.Ended)
        {
            var chunk = (int)Math.Min(frames, ScratchFrames);
            var read = ReadFrames(decoder, _scratch.AsSpan(0, chunk * Channels));
            frames -= read;
        }
    }

    /// <summary>
    /// 先頭から順に読み進めるデコーダーと、その読み出し位置です。
    /// </summary>
    private sealed class Decoder(VorbisReader reader)
    {
        public VorbisReader Reader { get; } = reader;

        /// <summary>次に読み出すフレーム位置。</summary>
        public long Position { get; set; }

        /// <summary>ループ開始位置で待機している場合は、その位置。再生に使われたら <c>null</c> になります。</summary>
        public int? StandbyFor { get; set; }

        public long LastUsed { get; set; }

        public bool Ended { get; set; }
    }
}

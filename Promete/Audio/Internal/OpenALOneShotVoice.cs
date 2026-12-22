using System;
using Silk.NET.OpenAL;

namespace Promete.Audio.Internal;

/// <summary>
/// OpenAL で再生中の単発再生1つを表す <see cref="IOneShotVoice"/> の実装です。
/// </summary>
internal sealed class OpenALOneShotVoice : IOneShotVoice
{
    private readonly AudioDevice _device;
    private readonly ALSource _source;
    private readonly ALBuffer _buffer;

    private OpenALOneShotVoice(AudioDevice device, ALSource source, ALBuffer buffer)
    {
        _device = device;
        _source = source;
        _buffer = buffer;
    }

    public bool IsFinished
    {
        get
        {
            _device.Al.GetSourceProperty(
                _source.Handle,
                GetSourceInteger.BuffersProcessed,
                out var buffersProcessed
            );
            return buffersProcessed >= 1;
        }
    }

    /// <summary>
    /// 単発再生を開始します。失敗した場合は確保した資源を解放してから例外を伝えます。
    /// </summary>
    public static IOneShotVoice Start(
        short[] buffer,
        BufferFormat format,
        int sampleRate,
        float gain,
        float pitch,
        float pan
    )
    {
        var device = AudioDevice.Acquire();
        ALSource? alSource = null;
        ALBuffer? alBuffer = null;
        try
        {
            alSource = new ALSource(device.Al);
            alBuffer = new ALBuffer(device.Al);
            var voice = new OpenALOneShotVoice(device, alSource.Value, alBuffer.Value);
            voice.Play(buffer, format, sampleRate, gain, pitch, pan);
            return voice;
        }
        catch
        {
            ReleaseResources(device, alSource, alBuffer);
            throw;
        }
    }

    /// <summary>
    /// AL ソースを停止し、ソース、バッファ、デバイスの順に解放します。
    /// ソースに結び付いたバッファは、ソースを消すまで解放できません。
    /// </summary>
    public void Dispose()
    {
        ReleaseResources(_device, _source, _buffer);
    }

    private static void ReleaseResources(AudioDevice device, ALSource? source, ALBuffer? buffer)
    {
        if (source is { } alSource)
        {
            device.Al.SourceStop(alSource.Handle);
            alSource.Dispose();
        }

        buffer?.Dispose();
        device.Dispose();
    }

    private void Play(
        short[] buffer,
        BufferFormat format,
        int sampleRate,
        float gain,
        float pitch,
        float pan
    )
    {
        var al = _device.Al;
        al.BufferData(_buffer.Handle, format, buffer, sampleRate);
        al.SourceQueueBuffers(_source.Handle, new uint[] { _buffer.Handle });
        al.SetSourceProperty(_source.Handle, SourceFloat.Gain, gain);
        al.SetSourceProperty(_source.Handle, SourceFloat.Pitch, pitch);
        var z = MathF.Abs(pan) < 1.0f ? -MathF.Sqrt(1.0f - (pan * pan)) : 0.0f;
        al.SetSourceProperty(_source.Handle, SourceVector3.Position, pan, 0, z);
        al.SetSourceProperty(_source.Handle, SourceBoolean.SourceRelative, true);
        al.SetSourceProperty(_source.Handle, SourceFloat.MaxDistance, 1);
        al.SetSourceProperty(_source.Handle, SourceFloat.ReferenceDistance, 0.5f);
        al.SourcePlay(_source.Handle);
    }
}

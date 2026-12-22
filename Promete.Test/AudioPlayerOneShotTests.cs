using System.Collections.Concurrent;
using FluentAssertions;
using Promete.Audio;
using Promete.Backends.Headless;

namespace Promete.Test;

/// <summary>
/// <see cref="AudioPlayer"/> の破棄と、再生の待機・単発再生の関係を確かめるテスト。
/// </summary>
public class AudioPlayerOneShotTests
{
    private const float FirstGain = 0.25f;
    private const float SecondGain = 0.5f;

    [Fact]
    public async Task Dispose_ShouldStopPlayingOneShotsBeforeReturning()
    {
        using var app = PrometeApp.Create().Build<OneShotBackend>(null);
        var provider = (PendingAudioProvider)app.GetPlugin<IAudioProvider>()!;
        var player = new AudioPlayer(new CaptureAudioOutput());
        var first = player.PlayOneShotAsync(new SilentAudioSource(), FirstGain).AsTask();
        var second = player.PlayOneShotAsync(new SilentAudioSource(), SecondGain).AsTask();
        await provider.Ready.WaitAsync();
        await provider.Ready.WaitAsync();

        player.Dispose();

        provider.Stopped.Should().BeEquivalentTo([FirstGain, SecondGain]);
        await first;
        await second;
    }

    [Fact]
    public async Task Dispose_ShouldNotStopOneShotsOfOtherPlayers()
    {
        using var app = PrometeApp.Create().Build<OneShotBackend>(null);
        var provider = (PendingAudioProvider)app.GetPlugin<IAudioProvider>()!;
        var disposed = new AudioPlayer(new CaptureAudioOutput());
        using var other = new AudioPlayer(new CaptureAudioOutput());
        _ = disposed.PlayOneShotAsync(new SilentAudioSource(), FirstGain).AsTask();
        var otherTask = other.PlayOneShotAsync(new SilentAudioSource(), SecondGain).AsTask();
        await provider.Ready.WaitAsync();
        await provider.Ready.WaitAsync();

        disposed.Dispose();

        provider.Stopped.Should().Equal(FirstGain);
        otherTask.IsCompleted.Should().BeFalse("別のプレイヤーの単発再生は続くはず");
    }

    [Fact]
    public async Task PlayOneShot_AfterDispose_ShouldNotPlay()
    {
        using var app = PrometeApp.Create().Build<OneShotBackend>(null);
        var provider = (PendingAudioProvider)app.GetPlugin<IAudioProvider>()!;
        provider.CompletesImmediately = true;
        var player = new AudioPlayer(new CaptureAudioOutput());
        player.Dispose();

        var playAsync = () => player.PlayOneShotAsync(new SilentAudioSource()).AsTask();
        var play = () => player.PlayOneShot(new SilentAudioSource());

        await playAsync.Should().ThrowAsync<ObjectDisposedException>();
        play.Should().NotThrow();
        provider.Started.Should().BeEmpty();
    }

    [Fact]
    public void Dispose_ShouldCompletePendingPlayAsync()
    {
        var player = new AudioPlayer(new CaptureAudioOutput());
        var task = player.PlayAsync(new SilentAudioSource()).AsTask();
        task.IsCompleted.Should().BeFalse();

        player.Dispose();

        task.IsCompletedSuccessfully.Should().BeTrue();
    }

    internal sealed class OneShotBackend : HeadlessBackend
    {
        public override IAudioProvider SetupAudioProvider() => new PendingAudioProvider();
    }

    /// <summary>
    /// キャンセルされるまで単発再生が終わらない <see cref="IAudioProvider"/>。
    /// </summary>
    internal sealed class PendingAudioProvider : IAudioProvider
    {
        public bool CompletesImmediately { get; set; }

        public ConcurrentQueue<float> Started { get; } = new();

        public ConcurrentQueue<float> Stopped { get; } = new();

        /// <summary>
        /// 単発再生が始まり、キャンセルを受け取れるようになるたびに解放されるセマフォ。
        /// </summary>
        public SemaphoreSlim Ready { get; } = new(0);

        public IAudioOutput CreateOutput() => new CaptureAudioOutput();

        public ValueTask PlayOneShotAsync(IAudioSource source, float gain, float pitch, float pan)
        {
            Started.Enqueue(gain);
            Ready.Release();
            return ValueTask.CompletedTask;
        }

        public async ValueTask PlayOneShotAsync(
            IAudioSource source,
            float gain,
            float pitch,
            float pan,
            CancellationToken cancellationToken
        )
        {
            Started.Enqueue(gain);
            if (CompletesImmediately)
                return;

            var completion = new TaskCompletionSource();
            using var registration = cancellationToken.Register(() =>
            {
                Stopped.Enqueue(gain);
                completion.TrySetResult();
            });
            Ready.Release();
            await completion.Task;
        }
    }

    private sealed class SilentAudioSource : IAudioSource
    {
        public int? Frames => 10;

        public int Channels => 1;

        public int SampleRate => 44100;

        public (int FilledFrames, bool IsFinished) FillSamples(Span<float> buffer, int offsetFrames)
        {
            buffer.Clear();
            return (buffer.Length, true);
        }
    }
}

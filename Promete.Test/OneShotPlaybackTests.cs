using FluentAssertions;
using Promete.Audio.Internal;

namespace Promete.Test;

/// <summary>
/// <see cref="OneShotPlayback"/> が、キャンセルと再生完了のどちらでも音声を確実に解放することを確かめるテスト。
/// </summary>
public class OneShotPlaybackTests
{
    [Fact]
    public async Task Cancel_ShouldReleaseVoiceBeforeReturning()
    {
        using var cancellation = new CancellationTokenSource();
        var voice = new FakeVoice();
        var playing = OneShotPlayback.RunAsync(() => voice, cancellation.Token).AsTask();

        cancellation.Cancel();

        voice.DisposeCount.Should().Be(1);
        await playing;
        voice.DisposeCount.Should().Be(1);
        voice.WasUsedAfterDispose.Should().BeFalse();
    }

    [Fact]
    public async Task Cancel_WhileStarting_ShouldReleaseVoiceBeforeReturning()
    {
        using var cancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        var voice = new FakeVoice();
        var canceling = Task.FromResult(0);

        await OneShotPlayback.RunAsync(
            () =>
            {
                canceling = Task.Run(() =>
                {
                    cancellation.Cancel();
                    return voice.DisposeCount;
                });
                token.WaitHandle.WaitOne();
                return voice;
            },
            token
        );

        var disposeCountWhenCancelReturned = await canceling;
        disposeCountWhenCancelReturned.Should().Be(1);
    }

    [Fact]
    public async Task Cancel_WhileReleasingFinishedVoice_ShouldWaitForRelease()
    {
        using var cancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        using var releasing = new ManualResetEventSlim();
        var voice = new FakeVoice
        {
            IsFinished = true,
            OnDispose = () =>
            {
                releasing.Set();
                token.WaitHandle.WaitOne();
            },
        };
        var playing = Task.Run(() => OneShotPlayback.RunAsync(() => voice, token).AsTask());
        releasing.Wait();

        cancellation.Cancel();

        voice.DisposeCount.Should().Be(1);
        await playing;
        voice.DisposeCount.Should().Be(1);
    }

    [Fact]
    public async Task RunAsync_WhenAlreadyCanceled_ShouldNotStart()
    {
        var isStarted = false;

        await OneShotPlayback.RunAsync(
            () =>
            {
                isStarted = true;
                return new FakeVoice { IsFinished = true };
            },
            new CancellationToken(canceled: true)
        );

        isStarted.Should().BeFalse();
    }

    private sealed class FakeVoice : IOneShotVoice
    {
        private readonly bool _isFinished;
        private volatile int _disposeCount;
        private volatile bool _wasUsedAfterDispose;

        public bool IsFinished
        {
            get
            {
                if (_disposeCount > 0)
                    _wasUsedAfterDispose = true;
                return _isFinished;
            }
            init => _isFinished = value;
        }

        public Action? OnDispose { get; init; }

        public int DisposeCount => _disposeCount;

        public bool WasUsedAfterDispose => _wasUsedAfterDispose;

        public void Dispose()
        {
            OnDispose?.Invoke();
            Interlocked.Increment(ref _disposeCount);
        }
    }
}

using System.Collections;
using System.Runtime.CompilerServices;
using FluentAssertions;
using Promete.Coroutines;
using Promete.Headless;

namespace Promete.Test;

/// <summary>
/// コルーチンの開始タイミング (<see cref="CoroutineStartTiming"/>) を確かめるテスト。
/// </summary>
public class CoroutineStartTimingTests
{
    [Fact]
    public void Start_WithoutTiming_ShouldFollowDefaultStartTiming()
    {
        using var app = CreateApp();
        var coroutines = app.GetPlugin<CoroutineManager>();
        var steps = 0;

        IEnumerator Routine()
        {
            steps++;
            yield return null;
        }

        coroutines.Start(Routine());
        steps.Should().Be(0, "v2 の既定は NextFrame のはず");

        coroutines.DefaultStartTiming = CoroutineStartTiming.Immediate;
        coroutines.Start(Routine());
        steps.Should().Be(1, "既定を Immediate にすると、Start の中で一歩目が実行されるはず");
    }

    [Fact]
    public void Start_WithTiming_ShouldOverrideDefaultStartTiming()
    {
        using var app = CreateApp();
        var coroutines = app.GetPlugin<CoroutineManager>();
        coroutines.DefaultStartTiming = CoroutineStartTiming.Immediate;
        var steps = 0;

        IEnumerator Routine()
        {
            steps++;
            yield return null;
        }

        coroutines.Start(Routine(), CoroutineStartTiming.NextFrame);
        steps.Should().Be(0);

        app.OnUpdate();
        steps.Should().Be(1);
    }

    [Fact]
    public void Immediate_ShouldWaitForFirstYieldInstruction()
    {
        using var app = CreateApp();
        var coroutines = app.GetPlugin<CoroutineManager>();
        var released = false;
        var resumed = false;

        IEnumerator Routine()
        {
            yield return new WaitUntil(() => released);
            resumed = true;
        }

        coroutines.Start(Routine(), CoroutineStartTiming.Immediate);
        app.OnUpdate();
        app.OnUpdate();
        resumed.Should().BeFalse("最初に返したイールド命令を待つはず");

        released = true;
        app.OnUpdate();
        resumed.Should().BeTrue();
    }

    [Fact]
    public void Immediate_ShouldStartChildImmediatelyAndWaitForIt()
    {
        using var app = CreateApp();
        var coroutines = app.GetPlugin<CoroutineManager>();
        var childStarted = false;
        var released = false;
        var parentResumed = false;

        IEnumerator Child()
        {
            childStarted = true;
            yield return new WaitUntil(() => released);
        }

        IEnumerator Parent()
        {
            yield return Child();
            parentResumed = true;
        }

        coroutines.Start(Parent(), CoroutineStartTiming.Immediate);
        childStarted.Should().BeTrue("子の開始は親のタイミングにそろうはず");

        app.OnUpdate();
        app.OnUpdate();
        parentResumed.Should().BeFalse("子が終わるまで親は待つはず");

        released = true;
        app.OnUpdate();
        app.OnUpdate();
        parentResumed.Should().BeTrue();
    }

    [Fact]
    public void NextFrame_ShouldStartChildInNextFrameEvenIfDefaultIsImmediate()
    {
        using var app = CreateApp();
        var coroutines = app.GetPlugin<CoroutineManager>();
        coroutines.DefaultStartTiming = CoroutineStartTiming.Immediate;
        var childStarted = false;

        IEnumerator Child()
        {
            childStarted = true;
            yield return null;
        }

        IEnumerator Parent()
        {
            yield return Child();
        }

        coroutines.Start(Parent(), CoroutineStartTiming.NextFrame);
        app.OnUpdate();
        childStarted.Should().BeFalse("子は既定値ではなく親のタイミングに従うはず");

        app.OnUpdate();
        childStarted.Should().BeTrue();
    }

    [Fact]
    public void Immediate_CompletedInFirstStep_ShouldInvokeThenOnRegistration()
    {
        using var app = CreateApp();
        var coroutines = app.GetPlugin<CoroutineManager>();
        var executed = false;
        var thenCount = 0;

        IEnumerator Routine()
        {
            executed = true;
            yield break;
        }

        var coroutine = coroutines.Start(Routine(), CoroutineStartTiming.Immediate);
        executed.Should().BeTrue();
        coroutine.IsRunning.Should().BeFalse("一歩目で終わったら、その場で完了するはず");

        coroutine.Then(() => thenCount++);
        thenCount.Should().Be(1, "完了済みなので、登録した時点で呼ばれるはず");

        app.OnUpdate();
        app.OnUpdate();
        thenCount.Should().Be(1);
    }

    [Fact]
    public void NextFrame_ThenRegisteredAfterCompletion_ShouldNotBeInvoked()
    {
        using var app = CreateApp();
        var coroutines = app.GetPlugin<CoroutineManager>();
        var thenCalled = false;

        IEnumerator Routine()
        {
            yield break;
        }

        var coroutine = coroutines.Start(Routine(), CoroutineStartTiming.NextFrame);
        app.OnUpdate();
        coroutine.IsRunning.Should().BeFalse();

        coroutine.Then(() => thenCalled = true);
        app.OnUpdate();
        thenCalled.Should().BeFalse();
    }

    [Fact]
    public void Immediate_ThrownInFirstStep_ShouldInvokeErrorInNextUpdate()
    {
        using var app = CreateApp();
        var coroutines = app.GetPlugin<CoroutineManager>();
        var thrown = new InvalidOperationException("first step");
        var executed = false;
        var errors = new List<Exception>();
        var thenCalled = false;

        IEnumerator Routine()
        {
            executed = true;
            ThrowFromFirstStep(thrown);
            yield break;
        }

        coroutines
            .Start(Routine(), CoroutineStartTiming.Immediate)
            .Then(() => thenCalled = true)
            .Error(errors.Add);
        executed.Should().BeTrue();
        errors.Should().BeEmpty();

        app.OnUpdate();
        errors.Should().ContainSingle().Which.Should().BeSameAs(thrown);

        app.OnUpdate();
        errors.Should().ContainSingle();
        thenCalled.Should().BeFalse();
    }

    [Fact]
    public void Immediate_ThrownInFirstStepWithoutErrorCallback_ShouldThrowFromNextUpdate()
    {
        using var app = CreateApp();
        var coroutines = app.GetPlugin<CoroutineManager>();
        var thrown = new InvalidOperationException("first step");

        IEnumerator Routine()
        {
            ThrowFromFirstStep(thrown);
            yield break;
        }

        coroutines.Start(Routine(), CoroutineStartTiming.Immediate);

        Action update = app.OnUpdate;
        var actual = update.Should().Throw<InvalidOperationException>().Which;
        actual.Should().BeSameAs(thrown);
        actual.StackTrace.Should().Contain(nameof(ThrowFromFirstStep));
    }

    [Fact]
    public void Immediate_ClearedAfterFirstStepThrew_ShouldNotReportException()
    {
        using var app = CreateApp();
        var coroutines = app.GetPlugin<CoroutineManager>();
        var errors = new List<Exception>();

        IEnumerator Routine()
        {
            ThrowFromFirstStep(new InvalidOperationException("first step"));
            yield break;
        }

        coroutines.Start(Routine(), CoroutineStartTiming.Immediate).Error(errors.Add);
        coroutines.Start(Routine(), CoroutineStartTiming.Immediate);
        coroutines.Clear();

        Action update = app.OnUpdate;
        update.Should().NotThrow();
        errors.Should().BeEmpty();
    }

    [Fact]
    public void Immediate_StartedBeforeUpdateInFrame_ShouldAdvanceInNextFrame()
    {
        using var app = CreateApp();
        var steps = 0;

        IEnumerator Routine()
        {
            steps++;
            yield return null;
            steps++;
        }

        // CoroutineManager は最初に取得したときに生成されるため、フレームの途中での生成も兼ねる
        app.NextFrame(() =>
            app.GetPlugin<CoroutineManager>().Start(Routine(), CoroutineStartTiming.Immediate)
        );
        app.OnUpdate();
        steps.Should().Be(1, "開始したフレームの更新では、2歩目に進まないはず");

        app.OnUpdate();
        steps.Should().Be(2);
    }

    [Fact]
    public void Immediate_StartedAfterUpdateInFrame_ShouldAdvanceInNextFrame()
    {
        using var app = CreateApp();
        var coroutines = app.GetPlugin<CoroutineManager>();
        var started = false;
        var steps = 0;

        IEnumerator Routine()
        {
            steps++;
            yield return null;
            steps++;
        }

        app.PostUpdate += () =>
        {
            if (started)
                return;
            started = true;
            coroutines.Start(Routine(), CoroutineStartTiming.Immediate);
        };
        app.OnUpdate();
        steps.Should().Be(1);

        app.OnUpdate();
        steps.Should().Be(2, "余計に1フレーム遅れないはず");
    }

    [Fact]
    public void Immediate_ChildCompletedInFirstStep_ShouldResumeParentInNextFrame()
    {
        using var app = CreateApp();
        var coroutines = app.GetPlugin<CoroutineManager>();
        var parentResumed = false;

        IEnumerator Child()
        {
            yield break;
        }

        IEnumerator Parent()
        {
            yield return Child();
            parentResumed = true;
        }

        app.NextFrame(() => coroutines.Start(Parent(), CoroutineStartTiming.Immediate));
        app.OnUpdate();
        parentResumed.Should().BeFalse();

        app.OnUpdate();
        parentResumed.Should().BeTrue();
    }

    [Fact]
    public void Immediate_StartedDuringUpdate_ShouldNotAdvanceTwiceInSameFrame()
    {
        using var app = CreateApp();
        var coroutines = app.GetPlugin<CoroutineManager>();
        var steps = 0;

        IEnumerator Inner()
        {
            steps++;
            yield return null;
            steps++;
        }

        IEnumerator Outer()
        {
            coroutines.Start(Inner(), CoroutineStartTiming.Immediate);
            yield break;
        }

        coroutines.Start(Outer(), CoroutineStartTiming.NextFrame);
        app.OnUpdate();
        steps.Should().Be(1);

        app.OnUpdate();
        steps.Should().Be(2);
    }

    [Fact]
    public void Immediate_ClearedInFirstStep_ShouldNotContinue()
    {
        using var app = CreateApp();
        var coroutines = app.GetPlugin<CoroutineManager>();
        var steps = 0;
        var thenCalled = false;

        IEnumerator Routine()
        {
            steps++;
            coroutines.Clear();
            yield return null;
            steps++;
        }

        var coroutine = coroutines
            .Start(Routine(), CoroutineStartTiming.Immediate)
            .Then(() => thenCalled = true);
        coroutine.IsRunning.Should().BeFalse();

        app.OnUpdate();
        app.OnUpdate();
        steps.Should().Be(1);
        thenCalled.Should().BeFalse("途中で止めたコルーチンの Then は呼ばれないはず");
    }

    [Fact]
    public void Immediate_KeepAlive_ShouldAlsoKeepChildStartedInFirstStep()
    {
        using var app = CreateApp();
        var coroutines = app.GetPlugin<CoroutineManager>();
        var released = false;
        var childCompleted = false;

        IEnumerator Child()
        {
            yield return new WaitUntil(() => released);
            childCompleted = true;
        }

        IEnumerator Parent()
        {
            yield return Child();
        }

        coroutines.Start(Parent(), CoroutineStartTiming.Immediate).KeepAlive();
        app.LoadScene<EmptyScene>();

        released = true;
        app.OnUpdate();
        childCompleted.Should().BeTrue("シーンを切り替えても、待っている子は止まらないはず");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowFromFirstStep(Exception exception)
    {
        throw exception;
    }

    private static PrometeApp CreateApp()
    {
        return PrometeApp
            .Create()
            .Use<CoroutineManager>()
            .UseScenesFrom<CoroutineStartTimingTests>()
            .BuildWithHeadless();
    }

    internal sealed class EmptyScene : Scene { }
}

using System.Collections;
using FluentAssertions;
using Promete.Coroutines;
using Promete.Headless;

namespace Promete.Test;

/// <summary>
/// 更新や描画の最中に、バックエンドが次のフレームを入れ子で呼び出した場合のテスト。
/// macOS では、更新中にウィンドウの状態を変えると、この呼び出しが起こる。
/// </summary>
public class NestedFrameTests
{
    [Theory]
    [InlineData(CoroutineStartTiming.NextFrame)]
    [InlineData(CoroutineStartTiming.Immediate)]
    public void NestedFrame_InCoroutine_ShouldNotBreakCoroutine(CoroutineStartTiming timing)
    {
        using var app = CreateApp();
        List<string> log = [];

        IEnumerator Routine()
        {
            log.Add("1");
            yield return null;
            InvokeFrame(app);
            log.Add("2");
            yield return null;
            log.Add("3");
        }

        app.GetPlugin<CoroutineManager>().Start(Routine(), timing).Then(() => log.Add("Then"));

        for (var i = 0; i < 5; i++)
            InvokeFrame(app);

        log.Should().Equal("1", "2", "3", "Then");
    }

    [Fact]
    public void NestedFrame_InFirstStepOutsideUpdate_ShouldNotBreakCoroutine()
    {
        using var app = CreateApp();
        List<string> log = [];

        IEnumerator Routine()
        {
            log.Add("1");
            InvokeFrame(app);
            log.Add("2");
            yield return null;
            log.Add("3");
        }

        // キー入力などのイベントから開始すると、最初のステップは更新の外で実行される
        app.GetPlugin<CoroutineManager>()
            .Start(Routine(), CoroutineStartTiming.Immediate)
            .Then(() => log.Add("Then"));

        for (var i = 0; i < 5; i++)
            InvokeFrame(app);

        log.Should().Equal("1", "2", "3", "Then");
    }

    [Fact]
    public void NestedFrame_InChildFirstStepOutsideUpdate_ShouldNotAdvanceParent()
    {
        using var app = CreateApp();
        List<string> log = [];

        IEnumerator Parent()
        {
            log.Add("Parent1");
            yield return Child();
            log.Add("Parent2");
        }

        IEnumerator Child()
        {
            log.Add("Child1");
            InvokeFrame(app);
            log.Add("Child2");
            yield return null;
            log.Add("Child3");
        }

        app.GetPlugin<CoroutineManager>().Start(Parent(), CoroutineStartTiming.Immediate);

        for (var i = 0; i < 5; i++)
            InvokeFrame(app);

        log.Should().Equal("Parent1", "Child1", "Child2", "Child3", "Parent2");
    }

    [Theory]
    [InlineData(nameof(PrometeApp.PreUpdate))]
    [InlineData(nameof(PrometeApp.NextFrame))]
    [InlineData(nameof(PrometeApp.Update))]
    [InlineData(nameof(PrometeApp.PostUpdate))]
    public void NestedUpdate_InAnyPhase_ShouldBeIgnored(string phase)
    {
        using var app = CreateApp();
        var nestCount = 0;

        void Nest()
        {
            if (++nestCount >= 5)
                return;
            app.OnUpdate();
            app.OnUpdate();
        }

        switch (phase)
        {
            case nameof(PrometeApp.PreUpdate):
                app.PreUpdate += Nest;
                break;
            case nameof(PrometeApp.NextFrame):
                app.NextFrame(Nest);
                break;
            case nameof(PrometeApp.Update):
                app.Update += Nest;
                break;
            case nameof(PrometeApp.PostUpdate):
                app.PostUpdate += Nest;
                break;
        }

        app.OnUpdate();

        nestCount.Should().Be(1);
        app.FrameIndex.Should().Be(1, "無視した更新は、フレームとして数えないはず");
    }

    [Fact]
    public void NestedUpdate_InUpdate_ShouldDeferNextFrameActions()
    {
        using var app = CreateApp();
        List<string> log = [];
        var isNested = false;
        app.Update += () =>
        {
            if (isNested)
                return;
            isNested = true;
            app.NextFrame(() => log.Add("NextFrame"));
            app.OnUpdate();
            log.Add("Update");
        };

        app.OnUpdate();
        log.Should().Equal("Update");

        app.OnUpdate();
        log.Should().Equal("Update", "NextFrame");
    }

    [Fact]
    public void Update_AfterException_ShouldRunInNextFrame()
    {
        using var app = CreateApp();
        var updateCount = 0;
        app.Update += () =>
        {
            updateCount++;
            if (updateCount == 1)
                throw new InvalidOperationException("test");
        };

        app.Invoking(a => a.OnUpdate()).Should().Throw<InvalidOperationException>();
        app.OnUpdate();

        updateCount.Should().Be(2);
    }

    [Fact]
    public void NestedRender_InUpdate_ShouldRender()
    {
        using var app = CreateApp();
        var renderCount = 0;
        app.Update += app.OnRender;
        app.Render += () => renderCount++;

        app.OnUpdate();

        renderCount.Should().Be(1, "更新中でも、OS が求めた再描画はするはず");
    }

    [Theory]
    [InlineData(nameof(PrometeApp.PreRender))]
    [InlineData(nameof(PrometeApp.Render))]
    [InlineData(nameof(PrometeApp.PostRender))]
    public void NestedFrame_InAnyRenderPhase_ShouldBeIgnored(string phase)
    {
        using var app = CreateApp();
        var updateCount = 0;
        var renderCount = 0;
        app.Update += () => updateCount++;

        void Nest()
        {
            if (++renderCount >= 5)
                return;
            InvokeFrame(app);
            InvokeFrame(app);
        }

        switch (phase)
        {
            case nameof(PrometeApp.PreRender):
                app.PreRender += Nest;
                break;
            case nameof(PrometeApp.Render):
                app.Render += Nest;
                break;
            case nameof(PrometeApp.PostRender):
                app.PostRender += Nest;
                break;
        }

        app.OnRender();

        updateCount.Should().Be(0, "描画の途中でゲームの状態が変わらないはず");
        renderCount.Should().Be(1);

        InvokeFrame(app);
        updateCount.Should().Be(1);
        renderCount.Should().Be(2);
    }

    [Fact]
    public void Render_AfterException_ShouldRunInNextFrame()
    {
        using var app = CreateApp();
        var updateCount = 0;
        var renderCount = 0;
        app.Update += () => updateCount++;
        app.Render += () =>
        {
            renderCount++;
            if (renderCount == 1)
                throw new InvalidOperationException("test");
        };

        app.Invoking(a => a.OnRender()).Should().Throw<InvalidOperationException>();
        InvokeFrame(app);

        updateCount.Should().Be(1);
        renderCount.Should().Be(2);
    }

    private static PrometeApp CreateApp()
    {
        var app = PrometeApp.Create().Use<CoroutineManager>().BuildWithHeadless();
        app.OnStart();
        return app;
    }

    private static void InvokeFrame(PrometeApp app)
    {
        app.OnUpdate();
        app.OnRender();
    }
}

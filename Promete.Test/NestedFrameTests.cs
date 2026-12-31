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
    public void NestedUpdate_InUpdate_ShouldBeIgnored()
    {
        using var app = CreateApp();
        var updateCount = 0;
        app.Update += () =>
        {
            updateCount++;
            if (updateCount < 5)
                app.OnUpdate();
        };

        app.OnUpdate();

        updateCount.Should().Be(1);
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

    [Fact]
    public void NestedFrame_InRender_ShouldBeIgnored()
    {
        using var app = CreateApp();
        var updateCount = 0;
        var renderCount = 0;
        app.Update += () => updateCount++;
        app.Render += () =>
        {
            renderCount++;
            if (renderCount < 5)
                InvokeFrame(app);
        };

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

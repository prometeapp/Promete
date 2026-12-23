using FluentAssertions;
using Promete.Backends.Headless;
using Promete.Headless;
using Promete.Windowing;

namespace Promete.Test;

/// <summary>
/// DI に登録していないクラスを生成する <see cref="PrometeApp.Instantiate{T}"/> のテスト。
/// </summary>
public class InstantiateTests
{
    [Fact]
    public void Instantiate_ShouldInjectPluginAndPassArguments()
    {
        using var app = PrometeApp.Create().Use<TestPlugin>().BuildWithHeadless();

        var foo = app.Instantiate<Foo>("bar");

        foo.Plugin.Should().BeSameAs(app.GetPlugin<TestPlugin>());
        foo.Name.Should().Be("bar");
    }

    [Fact]
    public void Instantiate_WithType_ShouldInjectPluginAndPassArguments()
    {
        using var app = PrometeApp.Create().Use<TestPlugin>().BuildWithHeadless();

        var foo = app.Instantiate(typeof(Foo), "bar").Should().BeOfType<Foo>().Subject;

        foo.Plugin.Should().BeSameAs(app.GetPlugin<TestPlugin>());
        foo.Name.Should().Be("bar");
    }

    [Fact]
    public void Instantiate_ShouldReturnNewUnregisteredInstanceEachTime()
    {
        using var app = PrometeApp.Create().Use<TestPlugin>().BuildWithHeadless();

        var first = app.Instantiate<Foo>("bar");
        var second = app.Instantiate<Foo>("bar");

        second.Should().NotBeSameAs(first);
        app.TryGetPlugin<Foo>(out _).Should().BeFalse();
    }

    [Fact]
    public void Instantiate_ShouldNotDisposeInstanceWithApp()
    {
        var app = PrometeApp.Create().BuildWithHeadless();
        var instance = app.Instantiate<DisposableObject>();

        app.Dispose();

        instance.IsDisposed.Should().BeFalse();
    }

    [Fact]
    public void Instantiate_ShouldNotCallLifecycleMethods()
    {
        using var app = PrometeApp.Create().BuildWithHeadless();
        var beforeRun = app.Instantiate<LifecycleObject>();
        LifecycleObject? duringRun = null;
        var frames = 0;

        app.Update += () =>
        {
            duringRun ??= app.Instantiate<LifecycleObject>();
            if (++frames == 3)
                app.Exit();
        };

        app.Run();

        frames.Should().BeGreaterThanOrEqualTo(3);
        beforeRun.CallCount.Should().Be(0);
        duringRun!.CallCount.Should().Be(0);
    }

    [Fact]
    public void Instantiate_WithoutRequiredPlugin_ShouldThrow()
    {
        using var app = PrometeApp.Create().BuildWithHeadless();

        var generic = () => app.Instantiate<Foo>("bar");
        var nonGeneric = () => app.Instantiate(typeof(Foo), "bar");

        generic.Should().Throw<InvalidOperationException>();
        nonGeneric.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Instantiate_BeforeAppIsBuilt_ShouldThrow()
    {
        var generic = () => PrometeApp.Create().Build<GenericCallBackend>(null);
        var nonGeneric = () => PrometeApp.Create().Build<NonGenericCallBackend>(null);

        generic.Should().Throw<InvalidOperationException>().WithMessage("*has been built*");
        nonGeneric.Should().Throw<InvalidOperationException>().WithMessage("*has been built*");
    }

    private sealed class TestPlugin;

    private sealed class Foo(TestPlugin plugin, string name)
    {
        public TestPlugin Plugin => plugin;

        public string Name => name;
    }

    private sealed class DisposableObject : IDisposable
    {
        public bool IsDisposed { get; private set; }

        public void Dispose() => IsDisposed = true;
    }

    private sealed class LifecycleObject : IInitializable, IUpdatable
    {
        public int CallCount { get; private set; }

        public void OnStart() => CallCount++;

        public void OnUpdate() => CallCount++;
    }

    private sealed class GenericCallBackend : HeadlessBackend
    {
        public override void OnInitialize(PrometeApp app, WindowOptions opts) =>
            app.Instantiate<DisposableObject>();
    }

    private sealed class NonGenericCallBackend : HeadlessBackend
    {
        public override void OnInitialize(PrometeApp app, WindowOptions opts) =>
            app.Instantiate(typeof(DisposableObject));
    }
}

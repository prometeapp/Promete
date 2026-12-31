using FluentAssertions;
using Promete.Headless;

namespace Promete.Test;

/// <summary>
/// 特別なインターフェイスを実装したプラグインのライフサイクルが、登録の形式によらず呼ばれることを確かめるテスト。
/// </summary>
public class PluginLifecycleTests
{
    [Fact]
    public void Use_WithInterfaceAndImplementation_ShouldRunLifecycleOnce()
    {
        var app = PrometeApp.Create().Use<ITestPlugin, TestPlugin>().BuildWithHeadless();

        app.OnStart();
        app.OnUpdate();

        var plugin = (TestPlugin)app.GetPlugin<ITestPlugin>();
        plugin.Log.Should().Equal("Start", "Update");

        app.OnDestroy();
        plugin.Log.Should().Equal("Start", "Update", "Dispose");
    }

    [Fact]
    public void Use_WithInstanceAsInterface_ShouldRunLifecycleOnce()
    {
        var plugin = new TestPlugin();
        var app = PrometeApp.Create().Use<ITestPlugin>(plugin).BuildWithHeadless();

        app.OnStart();
        app.OnUpdate();

        app.GetPlugin<ITestPlugin>().Should().BeSameAs(plugin);
        plugin.Log.Should().Equal("Start", "Update");

        app.OnDestroy();
        plugin.Log.Should().Equal("Start", "Update", "Dispose");
    }

    [Fact]
    public void Use_WithSameInstanceAsMultipleTypes_ShouldRunLifecycleOnce()
    {
        var plugin = new TestPlugin();
        var app = PrometeApp
            .Create()
            .Use(plugin)
            .Use<ITestPlugin>(plugin)
            .Use<IAnotherPlugin>(plugin)
            .BuildWithHeadless();

        app.OnStart();
        app.OnUpdate();
        app.OnDestroy();

        plugin.Log.Should().Equal("Start", "Update", "Dispose");
    }

    [Fact]
    public void Use_WithSameClassTwice_ShouldStartAndUpdateOnce()
    {
        using var app = PrometeApp.Create().Use<TestPlugin>().Use<TestPlugin>().BuildWithHeadless();

        app.OnStart();
        app.OnUpdate();

        app.GetPlugin<TestPlugin>().Log.Should().Equal("Start", "Update");
    }

    [Fact]
    public void Use_WithSameTypeTwice_ShouldRunLifecycleOnlyOnResolvedPlugin()
    {
        var replaced = new TestPlugin();
        var app = PrometeApp
            .Create()
            .Use<ITestPlugin>(replaced)
            .Use<ITestPlugin, TestPlugin>()
            .BuildWithHeadless();

        app.OnStart();
        app.OnUpdate();

        var plugin = (TestPlugin)app.GetPlugin<ITestPlugin>();
        plugin.Should().NotBeSameAs(replaced);

        app.OnDestroy();
        plugin.Log.Should().Equal("Start", "Update", "Dispose");
        replaced.Log.Should().BeEmpty("DI から取り出せないプラグインは呼ばれないはず");
    }

    [Fact]
    public void Use_WithDifferentForms_ShouldRunLifecycleInRegisteredOrder()
    {
        List<string> order = [];
        using var app = PrometeApp
            .Create()
            .Use(order)
            .Use<IFirstPlugin, FirstPlugin>()
            .Use<SecondPlugin>()
            .Use<IThirdPlugin>(new ThirdPlugin(order))
            .BuildWithHeadless();

        app.OnStart();

        order.Should().Equal("First", "Second", "Third");
    }

    private interface ITestPlugin;

    private interface IAnotherPlugin;

    private interface IFirstPlugin;

    private interface IThirdPlugin;

    private sealed class TestPlugin
        : ITestPlugin,
            IAnotherPlugin,
            IInitializable,
            IUpdatable,
            IDisposable
    {
        public List<string> Log { get; } = [];

        public void OnStart() => Log.Add("Start");

        public void OnUpdate() => Log.Add("Update");

        public void Dispose() => Log.Add("Dispose");
    }

    private sealed class FirstPlugin(List<string> order) : IFirstPlugin, IInitializable
    {
        public void OnStart() => order.Add("First");
    }

    private sealed class SecondPlugin(List<string> order) : IInitializable
    {
        public void OnStart() => order.Add("Second");
    }

    private sealed class ThirdPlugin(List<string> order) : IThirdPlugin, IInitializable
    {
        public void OnStart() => order.Add("Third");
    }
}

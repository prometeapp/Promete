using System.Numerics;
using FluentAssertions;
using Promete.Backends.Headless;
using Promete.Windowing;

namespace Promete.Test;

public class DisplayLayoutTests
{
    [Fact]
    public void Centered_ShowsAtOriginalSizeInCenter()
    {
        var rect = DisplayLayout.CalculateCentered((1000, 600), (320, 240), isAdaptive: false);

        rect.Location.Should().Be(new VectorInt(340, 180));
        rect.Size.Should().Be(new VectorInt(320, 240));
    }

    [Theory]
    [InlineData(1920, 1080, 4)]
    [InlineData(1000, 600, 2)]
    [InlineData(320, 240, 1)]
    [InlineData(200, 100, 1)]
    public void CenteredAdaptive_UsesLargestIntegerScale(int width, int height, int scale)
    {
        var size = new VectorInt(320, 240);
        var rect = DisplayLayout.CalculateCentered((width, height), size, isAdaptive: true);

        rect.Size.Should().Be(size * scale);
        rect.Location.Should().Be((new VectorInt(width, height) - (size * scale)) / 2);
    }

    [Fact]
    public void WindowToScreen_AppliesOffsetAndScale()
    {
        var position = DisplayLayout.WindowToScreen(
            new Vector2(120, 80),
            new RectInt(100, 50, 640, 480),
            (320, 240)
        );

        position.Should().Be(new Vector2(10, 15));
    }

    [Fact]
    public void WindowToScreen_WithoutDisplayRect_ReturnsPositionAsIs()
    {
        DisplayLayout
            .WindowToScreen(new Vector2(12, 34), default, (320, 240))
            .Should()
            .Be(new Vector2(12, 34));
    }

    [Fact]
    public void GameView_Normal_LinksWindowSizeWithSize()
    {
        var view = new HeadlessGameView { Size = (320, 240), Scale = 2 };

        view.WindowSize.Should().Be(new VectorInt(640, 480));
        view.DisplayRect.Size.Should().Be(new VectorInt(640, 480));
    }

    [Fact]
    public void GameView_OtherThanNormal_SeparatesWindowSizeFromSize()
    {
        var view = new HeadlessGameView { Size = (640, 480) };
        view.DisplayMode = DisplayAttachmentMode.CenteredAdaptive;
        view.Size = (320, 240);

        view.WindowSize.Should().Be(new VectorInt(640, 480));

        view.WindowSize = (1000, 600);

        view.Size.Should().Be(new VectorInt(320, 240));
        view.DisplayRect.Size.Should().Be(new VectorInt(640, 480));
    }

    [Fact]
    public void GameView_DisplayRect_IsUsedOnlyWhenDetached()
    {
        var view = new HeadlessGameView { Size = (320, 240) };
        view.DisplayRect = new RectInt(10, 20, 30, 40);

        view.DisplayRect.Location.Should().Be(VectorInt.Zero);

        view.DisplayMode = DisplayAttachmentMode.Detached;

        view.DisplayRect.Location.Should().Be(new VectorInt(10, 20));
    }
}

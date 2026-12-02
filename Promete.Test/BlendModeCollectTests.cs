using System.Drawing;
using FluentAssertions;
using Promete.Graphics;
using Promete.Graphics.Rendering;
using Promete.Graphics.Rendering.Commands;
using Promete.Nodes;

namespace Promete.Test;

/// <summary>
/// ノードの <see cref="Node.BlendMode"/> が描画コマンドとバッチに反映されることのテスト。
/// </summary>
public class BlendModeCollectTests
{
    private static readonly RenderContext Context = new() { WindowSize = (640, 480) };

    [Fact]
    public void ノードのBlendModeは既定でNormal()
    {
        new Sprite().BlendMode.Should().BeSameAs(BlendMode.Normal);
    }

    [Fact]
    public void SpriteのBlendModeがバッチに渡る()
    {
        var sprite = new Sprite(CreateTexture(1)) { BlendMode = BlendMode.Add };

        var commands = CollectAll(sprite);

        commands
            .Should()
            .ContainSingle()
            .Which.Should()
            .BeOfType<DrawTextureBatchedCommand>()
            .Which.BlendMode.Should()
            .Be(BlendMode.Add);
    }

    [Fact]
    public void BlendModeが異なる連続したスプライトは別のバッチになる()
    {
        var texture = CreateTexture(1);
        var container = new Container
        {
            new Sprite(texture),
            new Sprite(texture),
            new Sprite(texture) { BlendMode = BlendMode.Multiply },
        };

        var commands = CollectAll(container);

        commands.Should().HaveCount(2);
        var batches = commands.Cast<DrawTextureBatchedCommand>().ToArray();
        batches[0].BlendMode.Should().Be(BlendMode.Normal);
        batches[0].Items.Should().HaveCount(2);
        batches[1].BlendMode.Should().Be(BlendMode.Multiply);
        batches[1].Items.Should().ContainSingle();
    }

    [Fact]
    public void 係数が同じなら別インスタンスのBlendModeでも同じバッチになる()
    {
        var texture = CreateTexture(1);
        var custom = BlendMode.Add with { };
        var container = new Container
        {
            new Sprite(texture) { BlendMode = BlendMode.Add },
            new Sprite(texture) { BlendMode = custom },
        };

        var commands = CollectAll(container);

        commands.Should().ContainSingle();
    }

    [Fact]
    public void ShapeはBlendModeを変えるとコマンドを作り直す()
    {
        var shape = Shape.CreateRect((0, 0), (10, 10), Color.Red);
        CollectAll(shape)
            .Should()
            .ContainSingle()
            .Which.As<DrawPrimitiveCommand>()
            .BlendMode.Should()
            .Be(BlendMode.Normal);

        shape.BlendMode = BlendMode.Screen;

        CollectAll(shape)
            .Should()
            .ContainSingle()
            .Which.As<DrawPrimitiveCommand>()
            .BlendMode.Should()
            .Be(BlendMode.Screen);
    }

    [Fact]
    public void RenderTextureのテクスチャはpremultipliedとして扱われる()
    {
        var provider = new NullRenderTextureProvider();
        var rt = new RenderTexture((4, 4), CreateTexture(1), provider);

        rt.Texture.IsPremultiplied.Should().BeTrue();

        rt.Texture = CreateTexture(2);
        rt.Texture.IsPremultiplied.Should().BeTrue();
        rt.Texture.Handle.Should().Be(2);
    }

    [Fact]
    public void 通常のテクスチャはpremultipliedではない()
    {
        CreateTexture(1).IsPremultiplied.Should().BeFalse();
    }

    [Fact]
    public void RenderTextureはクリア色をpremultiplyしてから渡す()
    {
        var provider = new NullRenderTextureProvider();
        var rt = new RenderTexture((4, 4), CreateTexture(1), provider);

        rt.BeginCapture(Color.Transparent);
        provider.LastClearColor.Should().Be(Color.FromArgb(0, 0, 0, 0));

        rt.BeginCapture(Color.FromArgb(128, 200, 100, 50));
        provider.LastClearColor.Should().Be(Color.FromArgb(128, 100, 50, 25));

        rt.BeginCapture(Color.Orange);
        provider.LastClearColor.Should().Be(Color.Orange);

        rt.BeginCapture();
        provider.LastClearColor.Should().BeNull();
    }

    [Fact]
    public void 画面用のキャプチャはクリア色をそのまま渡す()
    {
        var provider = new NullRenderTextureProvider();
        var rt = new RenderTexture((4, 4), CreateTexture(1), provider);

        rt.BeginCaptureWithStraightClearColor(Color.Transparent);

        provider.LastClearColor.Should().Be(Color.Transparent);
    }

    [Fact]
    public void PieSpriteのBlendModeがコマンドに渡る()
    {
        var pie = new PieSprite(CreateTexture(1)) { BlendMode = BlendMode.Screen };

        CollectAll(pie)
            .Should()
            .ContainSingle()
            .Which.As<DrawPieTextureCommand>()
            .BlendMode.Should()
            .Be(BlendMode.Screen);
    }

    [Fact]
    public void DeformedSpriteはBlendModeを変えるとコマンドを作り直す()
    {
        var sprite = new DeformedSprite(CreateTexture(1), (0, 0), (16, 0), (0, 16), (16, 16));
        CollectAll(sprite)
            .Should()
            .ContainSingle()
            .Which.As<DrawDeformedTextureCommand>()
            .BlendMode.Should()
            .Be(BlendMode.Normal);

        sprite.BlendMode = BlendMode.Subtract;

        CollectAll(sprite)
            .Should()
            .ContainSingle()
            .Which.As<DrawDeformedTextureCommand>()
            .BlendMode.Should()
            .Be(BlendMode.Subtract);
    }

    [Fact]
    public void Tilemapの既定のタイルはTilemapのBlendModeを使う()
    {
        var map = new Tilemap((16, 16), renderingMode: TilemapRenderingMode.RenderAll)
        {
            BlendMode = BlendMode.Multiply,
        };
        map.SetTile(0, 0, new FixedTextureTile(CreateTexture(1)));

        CollectAll(map)
            .Should()
            .ContainSingle()
            .Which.As<DrawTextureBatchedCommand>()
            .BlendMode.Should()
            .Be(BlendMode.Multiply);
    }

    private static Texture2D CreateTexture(int handle) => new(handle, (16, 16), _ => { });

    private static List<IRenderCommand> CollectAll(Node node)
    {
        var queue = new RenderCommandQueue();
        var captured = new List<IRenderCommand>();
        queue.RegisterRunner(new CapturingRunner<DrawPrimitiveCommand>(captured));
        queue.RegisterRunner(new CapturingRunner<DrawTextureBatchedCommand>(captured));
        queue.RegisterRunner(new CapturingRunner<DrawPieTextureCommand>(captured));
        queue.RegisterRunner(new CapturingRunner<DrawDeformedTextureCommand>(captured));

        node.BeforeRender();
        node.Collect(queue, Context);
        queue.ProcessAndFlush();
        return captured;
    }

    private sealed class CapturingRunner<T>(List<IRenderCommand> sink) : CommandRunner<T>
        where T : IRenderCommand
    {
        public override void Execute(T command) => sink.Add(command);
    }

    private sealed class FixedTextureTile(Texture2D texture) : ITile
    {
        public Texture2D GetTexture(Tilemap map, VectorInt tileLocation) => texture;

        public void Destroy() { }
    }

    private sealed class NullRenderTextureProvider : IRenderTextureProvider
    {
        public Color? LastClearColor { get; private set; }

        public RenderTexture Create(VectorInt size) => throw new NotSupportedException();

        public IDisposable BeginCapture(RenderTexture renderTexture, Color? clearColor = null)
        {
            LastClearColor = clearColor;
            return new NullScope();
        }

        public void Resize(RenderTexture renderTexture, VectorInt newSize) { }

        public void Release(RenderTexture renderTexture) { }

        private sealed class NullScope : IDisposable
        {
            public void Dispose() { }
        }
    }
}

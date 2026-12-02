using System.Drawing;
using Promete.Example.Kernel;
using Promete.Graphics;
using Promete.Input;
using Promete.Nodes;

namespace Promete.Example.examples.graphics;

/// <summary>
/// ノードの合成モード (BlendMode) の比較デモ。
/// 同じ図形とスプライトを、モードごとに色付きの背景の上へ重ねて描画します。
/// </summary>
[Demo("/graphics/blendMode.demo", "合成モード (BlendMode) の比較")]
public class BlendModeDemo(ConsoleLayer console, Keyboard keyboard) : Scene
{
    private const int ColumnWidth = 120;
    private const int Top = 60;

    private static readonly (string Name, BlendMode Mode)[] Modes =
    [
        ("Normal", BlendMode.Normal),
        ("Add", BlendMode.Add),
        ("Multiply", BlendMode.Multiply),
        ("Screen", BlendMode.Screen),
        ("Subtract", BlendMode.Subtract),
    ];

    private Texture2D _texture;
    private Graphics.FrameBuffer? _frameBuffer;

    public override void OnStart()
    {
        console.Clear();
        console.Print("列ごとに合成モードを変えて、暗い背景 (上) と明るい背景 (下) に重ねる");
        console.Print("各段: 半透明の図形 / スプライト / FrameBuffer 経由の半透明スプライト");
        console.Print("Press [ESC] to exit");

        _texture = App.TextureFactory.Load("assets/ichigo.png");

        // 背景: 上半分は暗い青、下半分は明るいオレンジ。モードの違いが明暗両方で分かるようにする
        Root.Add(Shape.CreateRect((0, Top), (640, Top + 300), Color.FromArgb(255, 30, 40, 90)));
        Root.Add(
            Shape.CreateRect((0, Top + 150), (640, Top + 300), Color.FromArgb(255, 240, 170, 90))
        );

        // 透明でクリアした FrameBuffer に、半透明のスプライトを描いておく
        if (App.IsFrameBufferSupported)
        {
            _frameBuffer = new Graphics.FrameBuffer(32, 32) { BackgroundColor = Color.Transparent };
            _frameBuffer.Add(new Sprite(_texture, Color.FromArgb(160, 255, 255, 255)));
        }

        for (var i = 0; i < Modes.Length; i++)
        {
            var (name, mode) = Modes[i];
            var x = 10 + (i * ColumnWidth);

            Root.Add(new Text(name, null, Color.White).Location(x, Top - 24));

            Root.Add(
                Shape
                    .CreateRect(
                        (x, Top + 20),
                        (x + 100, Top + 60),
                        Color.FromArgb(160, 220, 60, 60)
                    )
                    .BlendMode(mode)
            );
            Root.Add(
                Shape
                    .CreateRect(
                        (x, Top + 170),
                        (x + 100, Top + 210),
                        Color.FromArgb(160, 60, 120, 220)
                    )
                    .BlendMode(mode)
            );

            Root.Add(new Sprite(_texture).Location(x, Top + 75).Scale(2, 2).BlendMode(mode));
            Root.Add(new Sprite(_texture).Location(x + 50, Top + 225).Scale(2, 2).BlendMode(mode));

            if (_frameBuffer is not null)
            {
                Root.Add(
                    new Sprite(_frameBuffer.Texture)
                        .Location(x + 50, Top + 75)
                        .Scale(2, 2)
                        .BlendMode(mode)
                );
                Root.Add(
                    new Sprite(_frameBuffer.Texture)
                        .Location(x, Top + 225)
                        .Scale(2, 2)
                        .BlendMode(mode)
                );
            }
        }
    }

    public override void OnUpdate()
    {
        if (keyboard.Escape.IsKeyDown)
            App.LoadScene<MainScene>();
    }

    public override void OnDestroy()
    {
        _frameBuffer?.Dispose();
        _texture.Dispose();
    }
}

using System.Drawing;
using Promete.Example.Kernel;
using Promete.Graphics;
using Promete.Input;
using Promete.Nodes;

namespace Promete.Example.examples.graphics;

/// <summary>
/// Material とスプライト用のシェーダーによる画像エフェクトのデモ。
/// 1 行目は単体の画像、2 行目以降はスプライトシートのコマに、同じエフェクトを適用します。
/// </summary>
[Demo("/graphics/materialEffect.demo", "Materialとカスタムシェーダーによる画像エフェクトの例")]
public class MaterialEffectDemo(ConsoleLayer console, Keyboard keyboard) : Scene
{
    // 単色塗りつぶし
    private const string FillSource = """
        uniform vec4 uColor;

        vec4 effect(vec2 uv)
        {
            return vec4(uColor.rgb, source(uv).a * uColor.a);
        }
        """;

    // 縁取り: 透明なテクセルの上下左右に、透明でないテクセルがあれば塗る
    private const string OutlineSource = """
        uniform vec4 uColor;

        vec4 effect(vec2 uv)
        {
            vec4 c = source(uv);
            if (c.a > 0.0) return c;

            vec2 dx = vec2(uTexelSize.x, 0.0);
            vec2 dy = vec2(0.0, uTexelSize.y);
            float a = source(uv + dx).a + source(uv - dx).a
                    + source(uv + dy).a + source(uv - dy).a;
            return a > 0.0 ? uColor : vec4(0.0);
        }
        """;

    // セピア変換
    private const string SepiaSource = """
        vec4 effect(vec2 uv)
        {
            vec4 c = source(uv);
            float r = dot(c.rgb, vec3(0.393, 0.769, 0.189));
            float g = dot(c.rgb, vec3(0.349, 0.686, 0.168));
            float b = dot(c.rgb, vec3(0.272, 0.534, 0.131));
            return vec4(r, g, b, c.a);
        }
        """;

    // グレースケール変換（輝度係数: BT.601）
    private const string GrayscaleSource = """
        vec4 effect(vec2 uv)
        {
            vec4 c = source(uv);
            float gray = dot(c.rgb, vec3(0.299, 0.587, 0.114));
            return vec4(gray, gray, gray, c.a);
        }
        """;

    // モザイク（uBlockSize テクセル単位でスナップ）
    private const string MosaicSource = """
        uniform float uBlockSize;

        vec4 effect(vec2 uv)
        {
            vec2 block = uTexelSize * uBlockSize;
            return source(floor(uv / block) * block + uTexelSize * 0.5);
        }
        """;

    // ラスタースクロール: 走査線ごとに sin で X 方向にずらす
    private const string RasterScrollSource = """
        uniform float uTime;

        vec4 effect(vec2 uv)
        {
            float offset = sin(uv.y * 18.0 + uTime * 4.0) * uTexelSize.x * 2.0;
            return source(uv + vec2(offset, 0.0));
        }
        """;

    private const int DisplaySize = 64;

    private readonly List<ShaderProgram> _shaders = [];
    private Texture2D _single;
    private Texture2D[] _sheet = [];
    private Material _rasterScroll = null!;

    public override void OnStart()
    {
        console.Print("Press [ESC] to exit");
        App.BackgroundColor = Color.FromArgb(48, 56, 88);

        _single = App.TextureFactory.Load("assets/ichigo.png");
        _sheet = App.TextureFactory.LoadSpriteSheet("assets/icons.png", 3, 1, (32, 32));

        _rasterScroll = CreateMaterial(RasterScrollSource, padding: 2);
        _rasterScroll["uTime"] = 0f;

        var fill = CreateMaterial(FillSource);
        fill["uColor"] = Color.White;

        var outline = CreateMaterial(OutlineSource, padding: 1);
        outline["uColor"] = Color.White;

        var mosaic = CreateMaterial(MosaicSource);
        mosaic["uBlockSize"] = 2f;

        (string Label, Material? Material)[] effects =
        [
            ("なし", null),
            ("塗りつぶし", fill),
            ("縁取り", outline),
            ("セピア", CreateMaterial(SepiaSource)),
            ("グレー", CreateMaterial(GrayscaleSource)),
            ("モザイク", mosaic),
            ("ラスター", _rasterScroll),
        ];
        Texture2D[] textures = [_single, .. _sheet];

        var font = Graphics.Fonts.Font.GetDefault(12);
        var margin = (View.Width - (effects.Length * DisplaySize)) / (effects.Length + 1);
        for (var column = 0; column < effects.Length; column++)
        {
            var (label, material) = effects[column];
            var x = margin + (column * (DisplaySize + margin));
            Root.Add(new Text(label, font, Color.White).Location(x, 48));

            for (var row = 0; row < textures.Length; row++)
            {
                var texture = textures[row];
                var scale = DisplaySize / texture.Size.X;
                Root.Add(
                    new Sprite(texture) { Material = material }
                        .Location(x, 80 + (row * (DisplaySize + 24)))
                        .Scale(scale, scale)
                );
            }
        }
    }

    public override void OnUpdate()
    {
        _rasterScroll["uTime"] = Time.TotalTime;

        if (keyboard.Escape.IsKeyUp)
            App.LoadScene<MainScene>();
    }

    public override void OnDestroy()
    {
        App.BackgroundColor = Color.Black;
        _single.Dispose();
        _sheet[0].Dispose();
        foreach (var shader in _shaders)
            shader.Dispose();
    }

    private Material CreateMaterial(string source, int padding = 0)
    {
        var shader = SpriteShaderProgram.Create().Effect(source).WithPadding(padding).Compile();
        _shaders.Add(shader);
        return new Material(shader);
    }
}

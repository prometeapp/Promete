---
title: シェーダーとマテリアル
description: ShaderProgramとMaterialを使ってノードにカスタムシェーダーを適用する方法を解説します。
sidebar:
  order: 11
---

`ShaderProgram` と `Material` を使って、個々のノードにカスタムシェーダーを適用できます。
スプライトを単色で塗りつぶしたり、縁取りを付けたりするようなエフェクトを作れます。

シェーダーは、GLSL という言語で書きます。GLSL の文法は本ドキュメントでは解説しません。別途、リファレンスやチュートリアルを参照してください。

## スプライトのエフェクトを作る `v2.5~`

`SpriteShaderProgram` を使うと、「この位置を何色にするか」を決める `effect` 関数だけを書いて、スプライト用のシェーダーを作れます。
`Create()` でビルダーを作り、`Effect()` にソースコードを渡して、`Compile()` でコンパイルします。

次の例は、スプライトを単色で塗りつぶすシェーダーです。ダメージを受けたキャラクターを白く光らせるときなどに使えます。

```csharp
public class FillScene : Scene
{
    private const string FillSource = """
        uniform vec4 uColor;

        vec4 effect(vec2 uv)
        {
            return vec4(uColor.rgb, source(uv).a * uColor.a);
        }
        """;

    private Texture2D _texture;
    private SpriteShaderProgram _fill = null!;

    public override void OnStart()
    {
        _texture = App.TextureFactory.Load("assets/player.png");

        // 1. シェーダーをコンパイルする
        _fill = SpriteShaderProgram.Create().Effect(FillSource).Compile();

        // 2. シェーダーと uniform の値を、マテリアルにまとめる
        var material = new Material(_fill) { ["uColor"] = Color.White };

        // 3. スプライトに設定する
        Root.Add(new Sprite(_texture) { Material = material }.Location(100, 100));
    }

    public override void OnDestroy()
    {
        _texture.Dispose();
        _fill.Dispose();
    }
}
```

:::caution
`Compile()` はシーンの `OnStart()` 以降で呼び出してください。フィールド初期化子では呼び出せません。
:::

:::caution
`ShaderProgram` は `IDisposable` です。不要になったら `Dispose()` を呼んで GPU リソースを解放してください。
:::

### effect 関数

`effect` は、描画する位置ごとに呼ばれ、その位置の色を返す関数です。

- 引数の `uv` は、元の絵の中での位置です。左上が `(0, 0)`、右下が `(1, 1)` です。スプライトシートのコマでも、そのコマの中での位置になります
- 戻り値は、赤・緑・青・アルファの順に並んだ `0.0` ～ `1.0` の色です。RGB にアルファを掛ける必要はありません
- スプライトの `TintColor` は、`effect` が返した色に自動で掛けられます

`effect` の中では、次のものを使えます。

| 名前 | 内容 |
| --- | --- |
| `vec4 source(vec2 uv)` | 元の絵の、指定した位置の色を返す関数 |
| `vec2 uTexelSize` | 元の絵の 1 テクセル（テクスチャの 1 ピクセル）の大きさ |

`source` は、元の絵の範囲の外では透明を返します。スプライトシートのコマで隣のテクセルを読んでも、隣のコマの色は混ざりません。

`uTexelSize` の値は自動で決まります。`Material` に設定する必要はありません。たとえば、`source(uv + vec2(uTexelSize.x, 0.0))` で右隣のテクセルの色を読めます。

:::note
`#version` や `main` 関数は書かないでください。Promete が自動で付けます。
`uProjection`・`uTexture0`・`uPremultipliedInput` と、`promete_` で始まる名前は、Promete が使うため宣言できません。
:::

### 元の絵の外側に描く

スプライトは通常、元の絵の範囲の中にしか描かれません。
縁取りや影のように外側へはみ出すエフェクトでは、`WithPadding()` で、上下左右に広げるテクセル数を指定します。

```csharp
private const string OutlineSource = """
    uniform vec4 uColor;

    vec4 effect(vec2 uv)
    {
        vec4 c = source(uv);
        if (c.a > 0.0) return c;

        // 上下左右のどれかが透明でなければ、縁として塗る
        vec2 dx = vec2(uTexelSize.x, 0.0);
        vec2 dy = vec2(0.0, uTexelSize.y);
        float a = source(uv + dx).a + source(uv - dx).a
                + source(uv + dy).a + source(uv - dy).a;
        return a > 0.0 ? uColor : vec4(0.0);
    }
    """;
```

```csharp
_outline = SpriteShaderProgram.Create().Effect(OutlineSource).WithPadding(1).Compile();
sprite.Material = new Material(_outline) { ["uColor"] = Color.White };
```

- `WithPadding()` を指定しても、元の絵の位置と大きさ、ノードの `Size` は変わりません
- 広げた部分では、`uv` が `0.0` より小さい値や、`1.0` より大きい値になります
- 単位はテクセルです。スプライトを 3 倍に拡大すると、`WithPadding(1)` の縁は 3 ピクセルの太さになります

### 使えるノード

`SpriteShaderProgram` は、`Sprite` と `NineSliceSprite` で使えます。

- `NineSliceSprite` は 9 枚の画像をつなげて描くため、`effect` もその 1 枚ごとに実行されます。`uv` は 1 枚の中での位置になり、隣の画像の色は読めません。また、`WithPadding()` を指定したシェーダーを使うと `NotSupportedException` が発生します
- `PieSprite`・`DeformedSprite`・`Shape` と、[ポストプロセス](/guide/graphics/postprocess)で使うと、描画するときに `NotSupportedException` が発生します
- `Text` と `Tilemap` は、`Material` に対応していません。設定しても無視されます

これらのノードにエフェクトをかけたいときは、[フレームバッファ](/guide/graphics/framebuffer)に描き、そのテクスチャを `Sprite` で表示してください。

## uniform に値を渡す

シェーダーの `uniform` 変数には、`Material` のインデクサーで値を渡します。値はいつでも変更でき、次の描画から反映されます。

```csharp
material["uTime"] = Time.TotalTime;
material["uColor"] = Color.FromArgb(128, Color.Red);
```

C# の型は、GLSL の `uniform` の型に合わせてください。

| C# の型 | GLSL の型 |
| --- | --- |
| `float` | `float` |
| `int` | `int` |
| `Vector`、`System.Numerics.Vector2` | `vec2` |
| `VectorInt` | `ivec2` |
| `System.Numerics.Vector3` | `vec3` |
| `System.Numerics.Vector4` | `vec4` |
| `System.Drawing.Color` (v2.5~) | `vec4`（各成分は `0.0` ～ `1.0`、RGB にアルファは掛からない） |
| `System.Numerics.Matrix4x4` | `mat4` |
| `Texture2D` | `sampler2D` |

次の場合、その値は無視され、標準エラー出力に警告が 1 度だけ表示されます (v2.5~)。

- シェーダーに同じ名前の `uniform` がない。宣言だけして使っていない場合も含みます
- 値が、上の表にない型である。`1.0` は `double` なので、`1.0f` と書いてください

## 使用例：時間で揺れるスプライト

`uniform` を毎フレーム更新すると、動きのあるエフェクトを作れます。

```csharp
public class WaveScene : Scene
{
    private const string WaveSource = """
        uniform float uTime;

        vec4 effect(vec2 uv)
        {
            float offset = sin(uv.y * 18.0 + uTime * 4.0) * uTexelSize.x * 2.0;
            return source(uv + vec2(offset, 0.0));
        }
        """;

    private Texture2D _texture;
    private SpriteShaderProgram _shader = null!;
    private Material _material = null!;

    public override void OnStart()
    {
        _texture = App.TextureFactory.Load("assets/player.png");

        // 左右に 2 テクセルまで揺れるので、その分だけ広げる
        _shader = SpriteShaderProgram.Create().Effect(WaveSource).WithPadding(2).Compile();
        _material = new Material(_shader) { ["uTime"] = 0f };

        Root.Add(new Sprite(_texture) { Material = _material }.Location(100, 100));
    }

    public override void OnUpdate()
    {
        _material["uTime"] = Time.TotalTime;
    }

    public override void OnDestroy()
    {
        _texture.Dispose();
        _shader.Dispose();
    }
}
```

## 頂点シェーダーから書く

頂点の位置を動かしたい場合や、`Sprite` 以外のノードで使いたい場合は、`ShaderProgram.Create()` で、頂点シェーダーとフラグメントシェーダーの全体を書きます。

```csharp
var shader = ShaderProgram.Create()
    .Vertex(vertexGlsl)
    .Fragment(fragmentGlsl)
    .Compile();
```

この方法では、Promete が渡す頂点データの並びに合わせて、頂点シェーダーを書く必要があります。
次の例は、`Sprite` を左右に傾けるシェーダーです。

```glsl
// 頂点シェーダー
#version 330 core
layout(location = 0) in vec2 vPos;       // 四角の中での位置 (0.0 ～ 1.0)
layout(location = 1) in vec2 vUv;        // 絵の中での位置 (0.0 ～ 1.0)
layout(location = 2) in vec4 iModel0;    // モデル行列 (location 2 ～ 5)
layout(location = 3) in vec4 iModel1;
layout(location = 4) in vec4 iModel2;
layout(location = 5) in vec4 iModel3;
layout(location = 6) in vec4 iTintColor; // スプライトの TintColor
layout(location = 7) in vec4 iUvRect;    // テクスチャの中で絵が占める範囲

out vec2 fUv;
out vec4 fTintColor;

uniform mat4 uProjection; // Promete が設定する
uniform float uSkew;

void main()
{
    vec2 pos = vPos;
    pos.x += (1.0 - pos.y) * uSkew;

    mat4 model = mat4(iModel0, iModel1, iModel2, iModel3);
    gl_Position = uProjection * model * vec4(pos, 0.0, 1.0);
    fUv = mix(iUvRect.xy, iUvRect.zw, vUv);
    fTintColor = iTintColor;
}
```

```glsl
// フラグメントシェーダー
#version 330 core
in vec2 fUv;
in vec4 fTintColor;

uniform sampler2D uTexture0; // Promete が設定する

out vec4 FragColor;

void main()
{
    FragColor = texture(uTexture0, fUv) * fTintColor;
}
```

:::note
`#version` は、ソースコードの先頭に書いてください。上の例のコメント（`// 頂点シェーダー` など）は、コードには含めないでください。
:::

渡される値は、ノードによって異なります。`DeformedSprite` については、[DeformedSprite](/guide/graphics/deformed-sprite) のページを参照してください。

### 出力するアルファの形式 `v2.4~`

ノードは、描画先にアルファブレンディングで重ねて描画されます。
`ShaderProgram.Create()` で作ったシェーダーは既定で、**ストレートアルファ**（RGB にアルファを掛けていない色）を出力するものとして扱われます。

シェーダーが **premultiplied alpha**（RGB にアルファを掛け済みの色）を出力する場合は、`WithPremultipliedOutput()` で指定してください。

```csharp
var shader = ShaderProgram.Create()
    .Vertex(vertexGlsl)
    .Fragment(fragmentGlsl)
    .WithPremultipliedOutput()
    .Compile();
```

この指定は、[合成モード](/guide/graphics/blend-mode) の `Multiply`・`Screen` を正確に合成するために使います。
ポストプロセスのシェーダーでは、ブレンディングを行わないため使われません。

`SpriteShaderProgram` では、この変換が自動で行われるため、指定は不要です。

:::note[フレームバッファのテクスチャを読むとき]
[フレームバッファ](/guide/graphics/framebuffer) のテクスチャは、色が premultiplied alpha で格納されています (`Texture2D.IsPremultiplied` が `true`)。
`ShaderProgram.Create()` で作ったシェーダーには、この値がそのまま渡されます。

ストレートアルファ扱いのシェーダーでそのまま出力すると、合成のときにアルファがもう一度掛かり、半透明の縁が暗くなります。
フレームバッファのテクスチャを描くシェーダーでは、読んだ色にアルファを掛け直さずに出力し、`WithPremultipliedOutput()` を指定してください。

```glsl
// テクスチャはもう premultiplied alpha なので、ティントも premultiplied にして掛けるだけ
vec4 c = texture(uTexture0, fUv);
FragColor = c * vec4(fTintColor.rgb * fTintColor.a, fTintColor.a);
```

`SpriteShaderProgram` の `source` は、フレームバッファのテクスチャでも、ストレートアルファに直した色を返します。
:::

## バックエンドごとの対応

| バックエンド | `SpriteShaderProgram` | `ShaderProgram` |
| --- | --- | --- |
| OpenGL デスクトップ | 使える | GLSL 3.30 で書く |
| [Web](/guide/other/web) | 使える | GLSL 3.30 で書く。GLSL ES 3.00 に自動で変換される |
| [Vulkan](/guide/other/vulkan)（実験的） | 使えない。`Compile()` で `NotSupportedException` が発生する | Vulkan 向けの GLSL 4.50 で書く |

Web では、整数と小数が自動で変換されません。`1` ではなく `1.0` のように書いてください。

## サンプルプログラム

Promete のサンプルプロジェクト（`Promete.Example`）には、様々なシェーダーの実装例が含まれています。

| デモ                            | 内容                                                        |
| ------------------------------- | ----------------------------------------------------------- |
| `/graphics/materialEffect.demo` | Material とカスタムシェーダーによるノードへのエフェクト適用 |
| `/graphics/postProcess.demo`    | 画面全体へのポストプロセスエフェクト                        |

サンプルを起動してデモを選択するか、`Promete.Example/examples/graphics/` 以下のソースコードを参照してください。

## 関連項目

- [ポストプロセス](/guide/graphics/postprocess) - 画面全体へのエフェクト適用
- [合成モード](/guide/graphics/blend-mode) - 加算・乗算などの合成方法の切り替え

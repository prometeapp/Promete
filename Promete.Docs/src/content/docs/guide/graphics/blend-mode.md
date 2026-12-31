---
title: 合成モード
description: BlendModeを使って、ノードを描画先に重ねるときの合成方法（加算・乗算など）を切り替える方法を解説します。
sidebar:
  order: 11
---

`Node.BlendMode` を設定すると、ノードを描画先に重ねるときの合成方法を切り替えられます (v2.4~)。
光や炎を加算で明るく重ねたり、影を乗算で暗く落としたりするときに使います。

## 基本的な使い方

```csharp
var light = new Sprite(lightTexture).Location(100, 100);
light.BlendMode = BlendMode.Add;
Root.Add(light);
```

Setup API でも設定できます。

```csharp
Root.Add(new Sprite(shadowTexture).Location(100, 120).BlendMode(BlendMode.Multiply));
```

既定値は `BlendMode.Normal` です。何も設定しなければ、ノードはこれまでどおりの見た目で描画されます。

## 用意されている合成モード

| モード                | 合成のしかた                                                     | 向いている表現             |
| --------------------- | ---------------------------------------------------------------- | -------------------------- |
| `BlendMode.Normal`    | 描画する色を、アルファに応じて描画先に重ねる                     | 通常の描画                 |
| `BlendMode.Add`       | 描画する色を描画先に足す。重ねるほど明るくなる                   | 光、炎、魔法のエフェクト   |
| `BlendMode.Multiply`  | 描画する色を描画先に掛ける。重ねるほど暗くなる                   | 影、色かぶり               |
| `BlendMode.Screen`    | 色を反転して掛け合わせ、再び反転する。加算より穏やかに明るくなる | 柔らかい光、もや           |
| `BlendMode.Subtract`  | 描画先から描画する色を引く                                       | 色を抜く特殊なエフェクト   |

合成モードは、`Sprite`・`NineSliceSprite`・`PieSprite`・`DeformedSprite`・`Text`・`Shape`・`Tilemap` で使えます。
`Container` などのコンテナに設定しても、子ノードには引き継がれません。子ノードそれぞれに設定してください。
`MaskedContainer` 自身に設定した合成モードも使われず、常に `Normal` で合成されます。

:::note[FrameBuffer や MaskedContainer の中で使うとき]
`FrameBuffer` や、アルファマスクを使う `MaskedContainer` の子ノードは、画面ではなく、いったん透明なテクスチャに描かれます。そのため、この中で描画モードを指定した場合、背後のシーンではなく、そのフレームバッファや `MaskedContainer` の中にある描画情報が合成に使用されます。

特に、透明な部分に `Multiply` や `Subtract` で描くと、意図せず黒色が混ざって描画されます。
これらのモードは、描画先に不透明な色がある場所で使ってください。
:::

:::note[描画回数への影響]
同じテクスチャを使うスプライトは、まとめて1回で描画 (バッチ描画) されます。
ただし合成モードが異なるスプライトは、同じバッチにはまとめられません。
合成モードが交互に入れ替わるように並べると、描画回数が増えて重くなることがあります。
:::

## 独自の合成モードを作る

`BlendMode` は、ブレンディングの係数と演算の組み合わせを表すレコードです。
コンストラクタに係数を渡すか、既存のモードを `with` 式で書き換えると、独自の合成モードを作れます。

```csharp
// 描画先の色を、描画する色との明るい方に置き換える (比較 (明))
var lighten = BlendMode.Normal with
{
    ColorOperation = BlendOperation.Max,
};
```

係数は、シェーダーが **premultiplied alpha**（RGB にアルファを掛け済みの色）を出力する前提で指定します。
Promete の標準シェーダーは、この形式で出力します。

:::note
`BlendOperation.Min` と `BlendOperation.Max` では、係数が無視されます。
アルファによる薄まりもかからないため、半透明の部分も、そのままの色で比較されます。
:::

## カスタムシェーダーと組み合わせる

[マテリアル](/guide/graphics/shader) を設定したノードにも合成モードを使えます。
このとき、シェーダーがどの形式で色を出力するかによって、合成の正確さが変わります。

- `ShaderProgram.CreateSprite()` (v2.5~) で作ったシェーダーは、すべての合成モードが正確に合成されます
- `ShaderProgram.Create()` で作ったシェーダーは、既定では **ストレートアルファ**（RGB にアルファを掛けていない色）を出力するものとして扱われます
  - `Normal`・`Add`・`Subtract` は正確に合成されます
  - `Multiply`・`Screen` は正しく合成されません。透明な部分でも描画先の色が変わり、透明な部分の RGB によっては、明るくなったり黒く抜けたりします
- シェーダーが premultiplied alpha を出力する場合は、`WithPremultipliedOutput()` で指定してください。すべての合成モードが正確に合成されます

:::caution
`ShaderProgram.Create()` で作ったシェーダーで `Multiply`・`Screen` を使う場合は、シェーダーを premultiplied alpha の出力に書き換え、`WithPremultipliedOutput()` を指定してください。
:::

```csharp
var shader = ShaderProgram.Create()
    .Vertex(vertexGlsl)
    .Fragment(fragmentGlsl)
    .WithPremultipliedOutput()
    .Compile();
```

premultiplied alpha で出力するには、フラグメントシェーダーの最後で RGB にアルファを掛けます。

```glsl
vec4 color = texture(uTexture0, fUv) * fTintColor;
FragColor = vec4(color.rgb * color.a, color.a);
```

## 関連項目

- [シェーダーとマテリアル](/guide/graphics/shader) - カスタムシェーダーの適用
- [フレームバッファ](/guide/graphics/framebuffer) - ノードをテクスチャへ描画する

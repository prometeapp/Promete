---
title: 画像データの操作
description: RgbaImage を使って、画像ファイルのピクセルを読み書きする方法を解説します。
sidebar:
  order: 3
---

`RgbaImage` クラス (v2.4~) を使うと、画像ファイルをテクスチャにせず、ピクセルのデータとして扱えます。画像の色を調べてステージを組み立てたり、ピクセルを書き換えて PNG として保存したりするときに使います。

画面に表示するだけなら、[テクスチャ](/guide/graphics/textures/) の `Load` を使えば十分です。`RgbaImage` は、表示する前に画像の中身を調べたり、加工したりしたいときのためのものです。

`RgbaImage` は `Promete.Graphics.Imaging` 名前空間にあります。

## 画像を読み込む

`RgbaImage.Load` に、ファイルのパス、`Stream`、またはファイルの中身のバイト列を渡します。対応している形式は PNG と BMP です。

```csharp
using Promete.Graphics.Imaging;

var image = RgbaImage.Load("assets/stage.png");
Console.WriteLine($"サイズ: {image.Width} x {image.Height}");
```

PNG と BMP 以外の形式や、対応していない種類の PNG / BMP を渡すと `NotSupportedException`、データが壊れている場合は `InvalidDataException` がスローされます。

## ピクセルを読む

`GetPixel` で、指定した位置のピクセルの色を `System.Drawing.Color` として取得できます。座標の原点は左上です。

次の例では、ステージの設計図として描いた画像を読み込み、黒いピクセルの位置に壁を置いています。

```csharp title="StageLoader.cs"
using System.Drawing;
using Promete.Graphics.Imaging;

var map = RgbaImage.Load("assets/stage.png");

for (var y = 0; y < map.Height; y++)
{
    for (var x = 0; x < map.Width; x++)
    {
        var color = map.GetPixel(x, y);
        if (color.R == 0 && color.G == 0 && color.B == 0)
        {
            PlaceWall(x, y);
        }
    }
}
```

画像の範囲外の座標を渡すと、`ArgumentOutOfRangeException` がスローされます。

### バイト列としてまとめて読む

大きな画像をまとめて処理したいときは、`Pixels` でピクセルデータ全体を取得できます。左上から右下の順に、1ピクセルあたり R, G, B, A の4バイトが並んでいます。

```csharp
ReadOnlySpan<byte> pixels = image.Pixels;

// (x, y) のピクセルのアルファ値
var alpha = pixels[((y * image.Width) + x) * 4 + 3];
```

`Pixels` は読み取り専用です。`byte[]` として受け取りたい場合は、`ToArray` でコピーを取得してください。コピーを書き換えても、元の画像は変わりません。

```csharp
byte[] bytes = image.ToArray();
```

## 画像を作る・書き換える

コンストラクタで、新しい画像を作れます。サイズだけを指定すると、全ピクセルが透明な画像になります。

```csharp
// 32x32 の透明な画像
var image = new RgbaImage(32, 32);

// RGBA のバイト列から作る (長さは 幅 × 高さ × 4 である必要がある)
var fromBytes = new RgbaImage(2, 1, [255, 0, 0, 255, 0, 0, 255, 255]);
```

バイト列から作った場合、バイト列はコピーされます。作った後に元の配列を書き換えても、画像には影響しません。

`SetPixel` で、ピクセルの色を書き換えられます。

```csharp
image.SetPixel(0, 0, Color.Red);
image.SetPixel(1, 0, Color.FromArgb(128, 0, 0, 255)); // 半透明の青
```

## PNG として保存する

`SaveAsPng` で、画像を PNG ファイルとして保存できます。同じ名前のファイルがある場合は上書きされます。`Stream` へ書き出すこともできます。

```csharp
image.SaveAsPng("output.png");

using var stream = File.Create("output2.png");
image.SaveAsPng(stream);
```

## テクスチャにする

`RgbaImage` をそのまま `Sprite` などで表示することはできません。表示したい場合は、`ToArray` で得たバイト列からテクスチャを作ります。

```csharp
var texture = App.TextureFactory.Create(image.ToArray(), image.Size);
var sprite = new Sprite(texture);
```

テクスチャの扱いについては [テクスチャ](/guide/graphics/textures/) を参照してください。

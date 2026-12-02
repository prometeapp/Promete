---
title: レンダリングコマンドシステム
description: v2のコマンドキューベースのレンダリングアーキテクチャを解説します。
sidebar:
  order: 3
---

v2 のレンダリングは **コマンドキュー方式** で動作します。各ノードはフレームごとに `Collect()` メソッドを呼ばれ、自身の描画内容をコマンドとして `RenderCommandQueue` に積みます。エンジンはその後、登録された `CommandRunner` を使って各コマンドを実行します。

```
ノードツリーの走査
    ↓
各ノードの Collect() 呼び出し
    ↓
RenderCommandQueue にコマンドが蓄積
    ↓
CommandRunner が各コマンドを実行（OpenGL描画など）
```

## Collect() の実装

カスタムノードに描画処理を追加するには `Collect()` をオーバーライドします。`ModelMatrix` プロパティは位置・回転・スケールを合成した変換行列で、親ノードの変形も含まれます。

```csharp
using Promete.Graphics.Rendering;
using Promete.Graphics.Rendering.Commands;

public class MyNode : Node
{
    public Texture2D? Texture { get; set; }
    public Color TintColor { get; set; } = Color.White;

    public override void Collect(RenderCommandQueue queue, RenderContext ctx)
    {
        if (Texture is not { } tex) return;

        queue.Enqueue(new DrawTextureCommand
        {
            Texture = tex,
            ModelMatrix = ModelMatrix,  // 親の変形込みの変換行列
            TintColor = TintColor,
            Width = Size.X,
            Height = Size.Y,
            Material = Material,        // null でデフォルトシェーダーを使用
            BlendMode = BlendMode,      // (v2.4~) null で Normal
        });
    }
}
```

:::note[合成モードの受け渡し `v2.4~`]
`Node.BlendMode` は、描画コマンドの `BlendMode` に渡したときだけ反映されます。
カスタムノードで渡し忘れると、利用者が合成モードを設定しても反映されないので、`Material` と同じように渡してください。
:::

## コマンドの種類

### DrawTextureCommand

テクスチャを描画します。連続する同一テクスチャ・同一マテリアル・同一合成モードのコマンドは自動的にバッチにまとめられます。

```csharp
queue.Enqueue(new DrawTextureCommand
{
    Texture = tex,
    ModelMatrix = ModelMatrix,
    TintColor = Color.White,
    Width = Size.X,
    Height = Size.Y,
    Pivot = new Vector(0.5f, 0.5f),  // 描画オフセット（省略可）
    Material = material,              // 省略可、null でデフォルトシェーダー
    BlendMode = BlendMode,            // (v2.4~) 省略可、null で Normal
});
```

`BlendMode` は、`DrawPrimitiveCommand`・`DrawPieTextureCommand`・`DrawDeformedTextureCommand` にも同じように指定できます (v2.4~)。

### DrawPrimitiveCommand

矩形・円・三角形などのプリミティブを描画します。

```csharp
queue.Enqueue(new DrawPrimitiveCommand
{
    WorldVertices = vertices,     // ワールド座標頂点配列
    ShapeType = ShapeType.Rect,
    Color = Color.Red,
    LineWidth = 0,                // 0 で塗りつぶし
    LineColor = null,
});
```

### DrawPieTextureCommand

扇形のテクスチャを描画します。`PieSprite` で使用されます。

```csharp
queue.Enqueue(new DrawPieTextureCommand
{
    Texture = tex,
    ModelMatrix = ModelMatrix,
    TintColor = Color.White,
    Width = Size.X,
    Height = Size.Y,
    StartPercent = 0f,   // 開始位置（0〜1）
    Percent = 0.75f,     // 表示する割合（0〜1）
});
```

### DrawDeformedTextureCommand `v2.4~`

4つの頂点に合わせて、テクスチャを変形して描画します。`DeformedSprite` で使用されます。頂点はワールド座標で指定します。

```csharp
queue.Enqueue(new DrawDeformedTextureCommand
{
    Texture = tex,
    TopLeft = (100, 100),       // テクスチャの左上に対応する頂点
    TopRight = (200, 110),
    BottomLeft = (90, 220),
    BottomRight = (210, 200),
    TintColor = Color.White,
});
```

### シザーテスト（描画範囲のクリッピング）

`BeginTrimCommand` / `EndTrimCommand` で描画範囲を矩形に制限します。`Container` ノードの実装で使用されます。

```csharp
// トリム開始（物理ピクセル座標・左上原点で指定）
queue.Enqueue(new BeginTrimCommand
{
    X = physicalX,
    Y = physicalY,
    Width = physicalWidth,
    Height = physicalHeight,
});

// 描画コマンド...

// トリム終了（前の状態に戻す）
queue.Enqueue(new EndTrimCommand
{
    X = prevX, Y = prevY, Width = prevW, Height = prevH,
    WasEnabled = prevEnabled,
});
```

### マスクコマンド

`MaskedContainer` で使用されるマスク処理コマンドです。

| コマンド | 用途 |
|----------|------|
| `BeginStencilMaskCommand` | ステンシルバッファを使ったマスク開始 |
| `BeginAlphaMaskCommand` | アルファ値を使ったマスク開始 |
| `EndMaskCommand` | マスク終了 |

## RenderContext

`Collect()` の第2引数 `RenderContext` は描画時のコンテキスト情報を持ちます。

| プロパティ | 内容 |
|----------|------|
| `WindowSize` | ウィンドウのサイズ（論理ピクセル） |
| `WindowScale` | ウィンドウのスケール |
| `ActualWidth` / `ActualHeight` | ウィンドウの実際のサイズ（物理ピクセル） |

```csharp
public override void Collect(RenderCommandQueue queue, RenderContext ctx)
{
    // 物理ピクセル単位で計算が必要な場合に使う
    var scale = ctx.ActualWidth / (float)ctx.WindowSize.X;
}
```

### FrameBuffer への描画時 `v2.3.1~`

`FrameBuffer` の子ノードを描画するときは、`RenderContext` の各値が `FrameBuffer` 自身のサイズに合わせて設定されます。

- `WindowSize` は `FrameBuffer.Size` になる
- `WindowScale` は `1`、`ActualWidth` / `ActualHeight` は `FrameBuffer.Size` と同じ値になる

`Tilemap` の画面内判定やトリムのクランプは `WindowSize` を基準にするため、ゲーム画面と違うサイズの `FrameBuffer` でも、`FrameBuffer` の範囲に対して正しく動作します。

## CommandRunner の実装（バックエンド開発者向け）

カスタムコマンドを追加する場合は、`CommandRunner<T>` を継承して `Execute()` を実装し、`RenderCommandQueue` に登録します。

```csharp
public class MyCommandRunner : CommandRunner<MyCommand>
{
    public override void Execute(MyCommand command)
    {
        // コマンドの実行処理
    }
}

// バックエンドの初期化時に登録
app.GetPlugin<RenderCommandQueue>().RegisterRunner(new MyCommandRunner());
```

:::caution[ブレンディングの設定 `v2.4~`]
標準のランナーはノードの合成モードに合わせてブレンディングの設定を切り替え、描画の最後に v2.3 までと同じ設定へ戻します。
それでも、カスタムランナーでブレンディングを使うときは、前の状態に頼らず、毎回自分で設定してください。
:::

### 合成モードに対応する `v2.4~`

標準のコマンド (`DrawTextureCommand` など) を描くランナーを自作する場合や、[カスタムバックエンド](/guide/extends/backend) を作る場合は、次のガイドラインに従うと標準のランナーと同じ結果になります。

- 標準のシェーダーは、色を **premultiplied alpha**（RGB にアルファを掛け済みの色）で出力する
- 実際に使うブレンディングは、`(command.BlendMode ?? BlendMode.Normal).Resolve(material?.Shader.PremultipliedOutput ?? true)` で決める。マテリアルがなければ標準シェーダーなので `true` になる
- `Texture2D.IsPremultiplied` が `true` のテクスチャは、もうアルファが掛かっているので、シェーダーでアルファを掛け直さない
- `IRenderTextureProvider.BeginCapture` に渡されるクリア色は、`RenderTexture` 側で premultiply 済みなので、そのまま使う

## 関連項目

- [カスタムノード](/guide/extends/nodes) - カスタムノードの作成
- [カスタムノードのレンダリング](/guide/extends/renderers) - Collect() の基本的な使い方
- [カスタムバックエンド](/guide/extends/backend) - バックエンドの作成

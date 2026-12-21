---
title: ゲームビュー
description: ウィンドウの表示・サイズ・状態を管理するIGameViewについて解説します。
sidebar:
  order: 1
---

`IGameView` は、ウィンドウの表示・サイズ・タイトル・表示状態などを管理するインターフェースです。シーン内では `View` プロパティを通じてアクセスします。

```csharp
public class MyScene : Scene
{
    public override void OnStart()
    {
        View.Title = "ゲーム開始！";
        var (width, height) = View.Size;
    }
}
```

## プロパティ

### 位置とサイズ

```csharp
// ウィンドウの位置
View.Location = new VectorInt(100, 100);

// ゲーム解像度（論理ピクセル）
View.Size = new VectorInt(800, 600);

// 実際のデバイス解像度（DPIスケーリング後）
var actualSize = View.ActualSize;

// Retinaなどの高解像度ディスプレイのピクセル比
var pixelRatio = View.PixelRatio;
```

### スケール設定

ゲーム内の論理解像度を変えずに、ウィンドウの表示倍率を整数倍で拡大できます。ピクセルアートゲームに便利です。

```csharp
View.Scale = 1;  // 等倍
View.Scale = 2;  // 2倍（320x240 → 640x480）
View.Scale = 4;  // 4倍
```

### 表示状態

```csharp
View.IsVisible = true;        // 表示/非表示
var focused = View.IsFocused; // フォーカス状態（読み取り専用）
View.IsFullScreen = false;    // フルスクリーン
```

### タイトル

```csharp
View.Title = "My Game";
```

### ウィンドウモード

```csharp
View.Mode = WindowMode.Resizable;  // リサイズ可能
View.Mode = WindowMode.Fixed;      // 固定サイズ
View.Mode = WindowMode.NoFrame;    // フレームなし
```

## 表示モード `v2.5~`

`View.DisplayMode` で、ゲーム画面をウィンドウにどう表示するかを選べます。

| モード | 表示方法 |
| --- | --- |
| `Normal` (既定) | ゲーム画面の大きさをウィンドウに連動させ、ウィンドウ全体に表示します |
| `Centered` | ウィンドウの中央に、等倍で表示します |
| `CenteredAdaptive` | ウィンドウに収まる最大の整数倍に拡大し、中央に表示します |
| `Detached` | ウィンドウに表示しません。描画結果をプログラムから使います |

`Normal` 以外では、余った部分が黒で塗られます。

例えば、320x240 のドット絵のゲームを、全画面で整数倍に拡大して表示できます。

```csharp
View.DisplayMode = DisplayAttachmentMode.CenteredAdaptive;
View.Size = (320, 240);
View.IsFullScreen = true;
```

:::caution
`Normal` 以外のモードは、OpenGL Desktop バックエンドで動作します。Vulkan Desktop と Web では、設定しても無視されます。
:::

### ゲーム画面の大きさとウィンドウの大きさ

`Normal` 以外では、`View.Size` はゲーム画面の解像度だけを表し、ウィンドウの大きさに影響しません。ウィンドウの大きさは `View.WindowSize` で取得・設定します。

| | `Normal` | それ以外 |
| --- | --- | --- |
| `View.Size` を変える | ウィンドウの大きさも変わる | ゲーム画面の解像度だけが変わる |
| ウィンドウの大きさを変える | `View.Size` も変わる | `View.Size` は変わらない |
| `View.Scale` | ウィンドウの拡大率 | 使われない |

`Normal` に戻すと、ウィンドウは `View.Size` に `View.Scale` を掛けた大きさになります。

### 描画結果を自分で表示する

`Detached` では、`IScreenBlitter.OutputTexture` から、ポストプロセスを適用し終えた描画結果を取得できます。テクスチャは入れ替わることがあるので、保持せずに毎フレーム取得してください。

```csharp
var texture = App.GetPlugin<IScreenBlitter>().OutputTexture;
```

`View.DisplayRect` に、ゲーム画面を表示する場所をウィンドウ内の座標で設定すると、`Mouse` の座標がゲーム画面の座標に変換されます。`Detached` 以外では `View.DisplayRect` は自動で決まり、設定した値は使われません。

```csharp
View.DisplayMode = DisplayAttachmentMode.Detached;
View.DisplayRect = new RectInt(100, 50, 640, 480);
```

ImGui のウィンドウに表示する場合は、[ImGUI連携](/guide/plugins/imgui#ゲーム画面を-imgui-の中に表示する-v25)の `ImGuiGameView` を使えます。

## スクリーンショット

```csharp
// テクスチャとして取得
var texture = View.TakeScreenshot();

// ファイルに保存
await View.SaveScreenshotAsync("screenshot.png");
```

表示モードが `Detached` のときは、ウィンドウではなくゲーム画面を撮ります。(v2.5~)

## イベント

```csharp
// ウィンドウリサイズ
View.Resize += () =>
{
    Console.WriteLine($"新しいサイズ: {View.Size}");
};

// ファイルドロップ
View.FileDropped += e =>
{
    foreach (var file in e.Files)
        Console.WriteLine($"ドロップされたファイル: {file}");
};
```

## 関連項目

- [時間管理](/guide/manual/timeprovider) - フレーム時間・FPS・タイムスケール
- [PrometeApp](/guide/manual/app) - アプリケーションの初期化

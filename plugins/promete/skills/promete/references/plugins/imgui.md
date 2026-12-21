---
title: ImGUI連携
description: PrometeでImGUIを利用する方法・主なAPI・サンプル・注意点を解説します。
sidebar:
  order: 1
---

ImGUIプラグイン（Promete.ImGui）を利用することで、アプリケーションにImGUIベースのUIを組み込むことができます。

:::caution
本プラグインは、OpenGL Desktop バックエンド（`BuildWithOpenGLDesktop()`）または Vulkan Desktop バックエンド（`BuildWithVulkanDesktop()`）で動作します。
それ以外のバックエンドでは、起動時に `NotSupportedException` がスローされます。
:::

## インストール

ImGUI連携を利用するには、外部NuGetパッケージ `Promete.ImGui` をプロジェクトに追加してください。

```sh
dotnet add package Promete.ImGui
```

## 動作要件

- .NET 10
- Promete最新版
- OpenGL Desktop バックエンド、または Vulkan Desktop バックエンド

## 基本の使い方

ImGuiPluginをアプリケーションに登録し、シーンでインジェクションして利用します。

```csharp
using Promete;
using Promete.GLDesktop;
using Promete.ImGui;

var app = PrometeApp.Create()
    .Use<ImGuiPlugin>()
    .BuildWithOpenGLDesktop();

app.Run<MainScene>();

class MainScene(ImGuiPlugin imgui) : Scene
{
    public override void OnStart()
    {
        imgui.Render += OnRenderUI;
    }

    private void OnRenderUI()
    {
        ImGuiNET.ImGui.ShowDemoWindow();
    }
}
```

## ImGuiPluginのカスタマイズ

ImGuiPluginを継承し、`OnConfigure`メソッドをオーバーライドすることでImGuiの初期設定をカスタマイズできます。

`ImGuiPlugin` のコンストラクタは `PrometeApp` と `InputProvider` を受け取るため、継承したクラスでも同じ引数を受け取り、基底クラスへ渡す必要があります。これらはDIによって自動的に注入されます。

初期設定の具体的な説明については、ImGui.NETのドキュメント等を参照してください。本ドキュメントでは割愛します。

```csharp
using Promete;
using Promete.Backends.SilkNetCommon;
using Promete.ImGui;
using ImGuiNET;

public class MyImGuiPlugin(PrometeApp app, InputProvider provider) : ImGuiPlugin(app, provider)
{
    protected override void OnConfigure(ImGuiIOPtr io)
    {
        // ここでフォントや設定をカスタマイズ
        io.FontGlobalScale = 2.0f;
    }
}
```

アプリケーション登録時に `Use<MyImGuiPlugin>()` として利用できます。シーンでは `MyImGuiPlugin` 型として受け取ってください。

```csharp
var app = PrometeApp.Create()
    .Use<MyImGuiPlugin>()
    .BuildWithOpenGLDesktop();
```

## ゲーム画面を ImGui の中に表示する `v2.5~`

`ImGuiGameView` を使うと、ゲーム画面を ImGui のウィンドウの中に表示できます。ゲームの周りにデバッグ用の UI を並べるときなどに便利です。

```csharp
var app = PrometeApp.Create()
    .Use<ImGuiPlugin>()
    .Use<ImGuiGameView>()
    .BuildWithOpenGLDesktop();

class MainScene(ImGuiPlugin imgui, ImGuiGameView gameView) : Scene
{
    public override void OnStart()
    {
        imgui.Render += OnRenderUI;
    }

    public override void OnDestroy()
    {
        imgui.Render -= OnRenderUI;
        gameView.Detach();
    }

    private void OnRenderUI()
    {
        gameView.Draw("Game");
    }
}
```

`Draw` を呼ぶと、[表示モード](/guide/manual/gameview#表示モード-v25)が `Detached` に切り替わります。元に戻すには、`Draw` を呼ぶのをやめて `Detach` を呼んでください。ウィンドウを自分で用意する場合は、`Draw` の代わりに `DrawContent` を呼びます。

大きさの決め方は、`Fit` で選べます。

- `ImGuiGameViewFit.IntegerScale` (既定)<br/>解像度を変えず、収まる最大の整数倍に拡大して中央に表示します
- `ImGuiGameViewFit.MatchRegion`<br/>`View.Size` を表示領域の大きさに合わせます。`Scale` で拡大率を指定できます

マウスの座標は自動で変換されますが、ボタンやキーの入力は、ほかの ImGui のウィンドウを操作しているときにもゲームに届きます。必要に応じて、次のプロパティで判定してください。

- `WantsMouse`<br/>マウスの操作をゲームが受け取るべきかどうか。ゲーム画面の上で押したボタンは、カーソルが外に出ても離すまで `true` になります
- `IsHovered`<br/>カーソルがゲーム画面の上にあるかどうか
- `IsFocused`<br/>ゲーム画面のウィンドウがフォーカスされているかどうか

:::caution
`ImGuiGameView` は、OpenGL Desktop バックエンドで動作します。それ以外では、`Draw` や `DrawContent` を呼ぶと `NotSupportedException` がスローされます。
:::

## 主なAPI

- `ImGuiPlugin.Render`<br/>ImGUI描画時に呼ばれるイベント
- `IsSyncronizeWithWindowScaling`<br/>ウィンドウのスケーリング値と同期するかどうか

## サンプル：ImGUIでUIを表示

```csharp
imgui.Render += () =>
{
    ImGuiNET.ImGui.Begin("ImGui Window");
    ImGuiNET.ImGui.Text("Hello, ImGui from Promete!");
    if (ImGuiNET.ImGui.Button("Button")) { /* ... */ }
    ImGuiNET.ImGui.End();
};
```

## ノート

- ImGuiPluginはOpenGL DesktopバックエンドとVulkan Desktopバックエンドで利用可能です
- シーン破棄時は `imgui.Render -= ...` でイベント解除を推奨します
- ImGuiの初期設定をカスタマイズしたい場合はImGuiPluginを継承し、OnConfigureをオーバーライドしてください

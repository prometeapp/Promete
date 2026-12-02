---
title: Webブラウザ対応
description: Prometeの実験的なWebバックエンド（Promete.Web）を使って、ゲームをブラウザで動かす方法と注意点を解説します。
sidebar:
  order: 4
---

Promete.Web パッケージを使うと、Prometeで作ったゲームを、.NET の WebAssembly と WebGL2 でWebブラウザ上に動かせます。
シーンやノードのコードは、デスクトップ版とほとんど同じように書けます。

:::caution
Webバックエンドは**実験的な機能**です。デスクトップ版と挙動が異なる場合や、対応していない機能があります（[制約](#制約)）。また、今後のバージョンでAPIや挙動が予告なく変更される可能性があります。

Promete.Web パッケージは現在プレビュー版です。
:::

## 動作要件

- .NET 10 SDK
- `wasm-tools` ワークロード（後述）
- WebGL2 に対応したWebブラウザ

Promete.Web は、ビルド時にネイティブのコードを Emscripten でリンクします。そのため、`wasm-tools` ワークロードが必要です。

```sh
dotnet workload install wasm-tools
```

## プロジェクトを作る

Web版のプロジェクトは、デスクトップ版とは別のプロジェクトとして作ります。
SDKに `Microsoft.NET.Sdk.WebAssembly` を指定し、`Promete.Web` パッケージを参照します。

```xml title="MyGame.Web.csproj"
<Project Sdk="Microsoft.NET.Sdk.WebAssembly">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <RuntimeIdentifier>browser-wasm</RuntimeIdentifier>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Promete.Web" Version="2.1.0-preview.1" />
  </ItemGroup>

  <ItemGroup>
    <!-- ゲームで使うアセット。起動前にすべて読み込まれる -->
    <PrometeAsset Include="assets/**" />
  </ItemGroup>
</Project>
```

`Promete` 本体のパッケージは、`Promete.Web` が参照しているので、別に追加する必要はありません。
HTMLやJavaScriptのファイルも、パッケージが既定のものを用意するので、書く必要はありません。

### エントリーポイント

`Main` は `async` にして、最初に `PrometeWeb.InitializeAsync()` を呼びます。
そのあと、`BuildWithOpenGLDesktop()` の代わりに `BuildWithWeb()` でアプリケーションを構築します。

```csharp title="Program.cs"
using Promete;
using Promete.Input;
using Promete.Web;
using Promete.Windowing;

public static class Program
{
    public static async Task Main()
    {
        await PrometeWeb.InitializeAsync();

        var app = PrometeApp.Create()
            .Use<Keyboard>()
            .Use<Mouse>()
            .UseAssets(typeof(Program).Assembly)
            .BuildWithWeb(WindowOptions.Default with
            {
                Size = (320, 240),
                Scale = 2,
                Title = "My Game",
            });

        app.Run<MainScene>();
    }
}
```

`WindowOptions` の `Size` と `Scale` はページ上の描画領域（canvas）の大きさに、`Title` はページのタイトルに反映されます。
`Scale` で拡大するときは、ドットがぼやけないように表示されます。

`UseAssets` には、ゲームのアセンブリ（`typeof(Program).Assembly`）を指定します。Web では、エントリアセンブリを取得できないためです。アセットの詳しい扱いは、次の「アセット」で説明します。

:::note
ブラウザでは、`Run` はゲームの終了を待たずにすぐ戻ります。以降は、ブラウザの描画ループがゲームを進めます。
`Run` の後ろに、ゲームの終了後に実行したい処理を書いても、その時点では実行されないことに注意してください。
:::

### 実行する

```sh
dotnet run
```

ビルドが終わると、`App url: http://localhost:xxxx/` のようにURLが表示されます。このURLをブラウザで開くと、ゲームが起動します。
実行中のエラーは、ブラウザの開発者ツールのコンソールに表示されます。

ポートを固定したい場合は、`Properties/launchSettings.json` に指定します。

```json title="Properties/launchSettings.json"
{
  "profiles": {
    "MyGame.Web": {
      "commandName": "Project",
      "launchBrowser": true,
      "applicationUrl": "http://localhost:5000"
    }
  }
}
```

`dotnet watch` を使うと、コードの変更を、ゲームを再起動せずに反映できます（ホットリロード）。
ただし、`OnStart` のように一度しか呼ばれないメソッドの変更は、シーンを開き直すまで反映されません。

## アセット

ブラウザのゲームは、ディスク上のファイルを直接読むことができません。
そこで Promete.Web は、ビルドで出力したアセットを、ゲームの起動前にすべてダウンロードして、メモリ上のファイルシステムに置きます。

アセットの宣言と読み方は、デスクトップ版と同じです。`<PrometeAsset>` で宣言し、`UseAssets` で読めるようにします。

```xml
<ItemGroup>
  <PrometeAsset Include="assets/**" />
</ItemGroup>
```

シーンでは、`AssetManager` を受け取って読みます。

```csharp
public class MainScene(AssetManager assets) : Scene
{
    private readonly Texture2D _player = assets.LoadTexture("assets/player.png", AssetScope.Scene);
    private readonly Font _font = assets.LoadFont("assets/fonts/MyFont.ttf", 16, AssetScope.Global);
}
```

ファイルのパスは、プロジェクトのフォルダーからの相対パスになります。
プロジェクトの外にあるファイル（デスクトップ版と共有しているアセットなど）を使う場合は、`TargetPath` でゲームから見えるパスを指定します。

```xml
<ItemGroup>
  <PrometeAsset Include="../MyGame/assets/**">
    <TargetPath>assets/%(RecursiveDir)%(Filename)%(Extension)</TargetPath>
  </PrometeAsset>
</ItemGroup>
```

:::caution
`<PrometeAsset>` で宣言していないファイルは、ゲームから読み込めません。
また、ファイルへの書き込みはメモリ上で行われるため、ページを再読み込みすると消えます。
:::

### Folder と Package

アセットは、次のどちらかの形で配られます。宣言の書き方は、デスクトップ版の「[csproj でアセットを宣言する](/guide/manual/assets/)」と同じです。

- **Folder**（既定）: ファイルを、論理パスと同じ場所に1つずつ配ります。Web では、Release でも Folder が既定です。
- **Package**: ファイルを1つのパッケージにまとめて配ります。ブラウザがダウンロードするファイルの数が減ります。

```xml
<PropertyGroup>
  <PrometeAssetMode>Package</PrometeAssetMode>
</PropertyGroup>
```

パッケージを実行ファイル（アセンブリ）に埋め込むこともできます。`<PrometeAssetEmbed>true</PrometeAssetEmbed>` を指定すると、Package モードのときだけ埋め込みます。埋め込んだパッケージの中のフォントも、起動前に読み込まれます。

Package モードでは、`Obfuscate="true"` で中身を暗号化できます（Folder モードでは無視されます）。ただし、鍵はブラウザがダウンロードするアセンブリに入るため、見えにくくする程度の効果しかありません。詳しくは、デスクトップ版の「[難読化 (Obfuscate)](/guide/manual/assets/)」を参照してください。

:::caution
パスを直接渡す API（`App.TextureFactory.Load("assets/player.png")` や `Font.FromFile` など）は、Folder モードでだけ読めます。Package モードでも読めるように、`AssetManager` を使ってください。
:::

Promete.Web の版が古く、アセットの仕組みに対応していない場合は、ビルドが警告（PROMETE1013）を出し、`PrometeAsset` を処理しません。Promete.Web を 2.4 以降に更新してください。

## 公開する

```sh
dotnet publish -c Release -o publish
```

`publish/wwwroot` フォルダーに、公開に必要なファイル一式（HTML、JavaScript、アセンブリ、アセット）が出力されます。
このフォルダーを、静的ファイルを配信できる任意のWebサーバーに置けば、ゲームを公開できます。

Webサーバーには、次の設定が必要です。

- `.wasm` ファイルを `application/wasm` として配信する
- 圧縮済みのファイル（`.br`、`.gz`）を配信できると、ダウンロードのサイズを大きく減らせる

### AOTコンパイル

Releaseビルドでは、C# のコードを事前に WebAssembly へコンパイルする**AOTコンパイル**が既定で有効になります。
AOTを使わない場合（インタプリタ）と比べて、描画性能が大きく向上します（スプライトを大量に表示する計測で、10倍以上）。

その代わり、公開にかかる時間が数分に延び、配信するファイルのサイズも増えます。
配信サイズのうち、.NET のランタイム（`dotnet.native.wasm` と `System.Private.CoreLib`）は、インタプリタの場合、brotli圧縮後で約1.5MBです。これに、ゲームと Promete のアセンブリ、アセットが加わります。
AOTでは、コンパイルしたコードが `dotnet.native.wasm` に入るため、ゲームの規模に応じてさらに大きくなります。

AOTを無効にしたい場合は、プロジェクトファイルに次のように指定します。

```xml
<PropertyGroup>
  <RunAOTCompilation>false</RunAOTCompilation>
</PropertyGroup>
```

`dotnet run`（Debugビルド）は、デバッガーを使えるように、常にインタプリタで動きます。
そのため、`dotnet run` での動作は、公開したゲームより遅くなります。

:::tip
ゲームが多言語の書式（日付や数値の地域ごとの表記など）を必要としない場合は、`InvariantGlobalization` を有効にすると、配信サイズを減らせます。

```xml
<PropertyGroup>
  <InvariantGlobalization>true</InvariantGlobalization>
</PropertyGroup>
```
:::

## ページをカスタマイズする

Promete.Web は、既定のHTML（`index.html`）とJavaScript（`main.js`）を用意しています。既定のページは、読み込み中に、画面の中央にプログレスバーを表示します。
プロジェクトの `wwwroot` フォルダーに同じ名前のファイルを置くと、そちらが使われます。片方だけを置くこともできます。

### HTML

自分の `index.html` を使う場合は、ゲームを描画する `<canvas>` と、`main.js` の読み込みを書きます。

```html title="wwwroot/index.html"
<!doctype html>
<html lang="ja">
<head>
    <meta charset="utf-8" />
    <title>My Game</title>
    <script type="module" src="./main.js"></script>
</head>
<body>
    <canvas id="canvas"></canvas>
</body>
</html>
```

canvas の大きさは、ゲームの `WindowOptions` から実行時に設定されるので、HTML に書く必要はありません。

canvas の `id` を変えたい場合は、`BuildWithWeb()` の `WebOptions` で、canvas を指す CSS セレクタを指定します。

```csharp
var app = PrometeApp.Create()
    .BuildWithWeb(web: new WebOptions { CanvasSelector = "#game" });
```

### JavaScript

自分の `main.js` を使う場合は、`startPromete()` を呼んでゲームを起動します。
読み込みの進み具合や、ゲームの開始、エラーを受け取ることができます。自分で読み込み画面を作る場合に使います。

```js title="wwwroot/main.js"
import { startPromete } from './_content/Promete.Web/promete.js';

await startPromete({
    onProgress: ({ phase, loaded, total }) => {
        // 起動の進み具合
        console.log(`${phase}: ${loaded}/${total}`);
    },
    onReady: () => {
        // 最初のフレームを描画し終えた。読み込み画面を消す
    },
    onError: error => {
        // 起動時、または実行中に起きたエラー
        console.error(error);
    },
});
```

`onProgress` の `phase` は、次の順に進みます。

- `'runtime'`: .NET のランタイムとアセンブリの読み込み。`loaded` / `total` はファイルの数です
- `'assets'`: `<PrometeAsset>` で宣言したアセットの読み込み。`loaded` / `total` は、読み込むファイルとパッケージの数です（埋め込んだパッケージは含みません）
- `'starting'`: `Main` と、最初のシーンの `OnStart` の実行。`loaded` / `total` は 0 です

## デスクトップ版とコードを共有する

デスクトップ版とWeb版の両方でゲームを公開する場合は、シーンやアセットを共有のプロジェクト（クラスライブラリ）にまとめ、起動部分だけをそれぞれのプロジェクトに分けるのがおすすめです。

```
MyGame/            共有のプロジェクト（シーン、ノード、アセット）
MyGame.Desktop/    デスクトップ版の起動部分
MyGame.Web/        Web版の起動部分
```

### 共有のプロジェクト

通常のクラスライブラリとして作り、`Promete` パッケージを参照します。
バージョンは、`Promete.Web` が必要とする `Promete` のバージョン以上にしてください。

```xml title="MyGame/MyGame.csproj"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Promete" Version="2.1.0-preview.1" />
  </ItemGroup>
</Project>
```

シーンは、これまでどおりこのプロジェクトに書きます。

### デスクトップ版

共有のプロジェクトを参照し、アセットを実行プロジェクトで `<PrometeAsset>` として宣言します。
共有のプロジェクト（ライブラリ）の `<PrometeAsset>` は無視されるので、アセットは起動するプロジェクトで宣言してください。

```xml title="MyGame.Desktop/MyGame.Desktop.csproj"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>

  <ItemGroup>
    <ProjectReference Include="../MyGame/MyGame.csproj" />
  </ItemGroup>

  <ItemGroup>
    <PrometeAsset Include="../MyGame/assets/**">
      <TargetPath>assets/%(RecursiveDir)%(Filename)%(Extension)</TargetPath>
    </PrometeAsset>
  </ItemGroup>
</Project>
```

シーンが起動するプロジェクトとは別のプロジェクトにあるので、`UseScenesFrom` で、シーンのあるプロジェクトを指定します。

```csharp title="MyGame.Desktop/Program.cs"
using MyGame.Scenes;
using Promete;
using Promete.GLDesktop;
using Promete.Input;

var app = PrometeApp.Create()
    .Use<Keyboard>()
    .UseScenesFrom<MainScene>()
    .UseAssets()
    .BuildWithOpenGLDesktop();

return app.Run<MainScene>();
```

### Web版

共有のプロジェクトを参照し、アセットを `<PrometeAsset>` で指定します。
`TargetPath` を指定して、デスクトップ版と同じ `assets/...` というパスで読めるようにします。

```xml title="MyGame.Web/MyGame.Web.csproj"
<Project Sdk="Microsoft.NET.Sdk.WebAssembly">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <RuntimeIdentifier>browser-wasm</RuntimeIdentifier>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Promete.Web" Version="2.1.0-preview.1" />
    <ProjectReference Include="../MyGame/MyGame.csproj" />
  </ItemGroup>

  <ItemGroup>
    <PrometeAsset Include="../MyGame/assets/**">
      <TargetPath>assets/%(RecursiveDir)%(Filename)%(Extension)</TargetPath>
    </PrometeAsset>
  </ItemGroup>
</Project>
```

```csharp title="MyGame.Web/Program.cs"
using MyGame.Scenes;
using Promete;
using Promete.Input;
using Promete.Web;

public static class Program
{
    public static async Task Main()
    {
        await PrometeWeb.InitializeAsync();

        var app = PrometeApp.Create()
            .Use<Keyboard>()
            .UseScenesFrom<MainScene>()
            .UseAssets(typeof(Program).Assembly)
            .BuildWithWeb();

        app.Run<MainScene>();
    }
}
```

Web版は、デスクトップ版の実行プロジェクトで宣言したアセットを受け取りません。`<PrometeAsset>` は、Web版の実行プロジェクト（上の `MyGame.Web.csproj`）で宣言してください。

プラグインの登録（`Use<Keyboard>()` など）は、両方の起動部分で同じにしておきます。
シーンが必要とするプラグインが片方で登録されていないと、そのシーンを開いたときにエラーになります。

### ブラウザで動いているかを調べる

ブラウザで動いているかどうかは、`OperatingSystem.IsBrowser()` で調べられます。
共有のプロジェクトで、一部の処理だけを切り替えたい場合に使えます。

```csharp
if (!OperatingSystem.IsBrowser())
{
    // デスクトップ版だけで行う処理
    App.View.IsFullScreen = true;
}
```

## 制約

Webバックエンドでは、次の機能に対応していません。
対応していないプロパティを設定しても、エラーにはならず、無視されます。

### ゲーム画面

- ウィンドウの位置（`Location`、`X`、`Y`）、`TopMost`、`IsFullScreen`、`Mode`、`IsVisible` は、設定しても画面に反映されません
- `IsFocused` は常に `true` を返します
- ファイルのドロップ（`FileDropped`）は発生しません
- スクリーンショット（`TakeScreenshot`、`SaveScreenshotAsync`）は、`NotSupportedException` をスローします
- ブラウザのタブが非表示になっている間は、ゲームの進行が止まるか、大きく遅くなります

### 入力

- キーボードとマウスに対応しています。ゲームパッドには対応していません
- タッチ操作は、最初の1本の指を、左ボタンを押しているマウスとして扱います (`v2.2~`)。2本目以降の指は無視します。ピンチやスワイプなどのジェスチャーには対応していません
- マウスカーソルの見た目の変更や、カーソルの非表示・固定には対応していません
- クリップボードには対応していません

### フォント

- フォントは `AssetManager.LoadFont` で読んでください。`<PrometeAsset>` で宣言したフォントは、Folder と Package のどちらでも読めます。`Font.FromFile` にパスを直接渡す方法は、Package モードのフォントを読めません
- `Font.FromStream` には対応していません（`NotSupportedException` をスローします）
- 文字はブラウザの機能で描画するため、アンチエイリアスの無効化やカーニングの設定は効きません。デスクトップ版と見た目が少し異なる場合があります
- `Font.GetDefault` は、ブラウザの既定のゴシック体（`sans-serif`）を使います。実際のフォントは、閲覧する環境によって異なります

### オーディオ

- ブラウザの制限により、ユーザーがページをクリックするかキーを押すまで、音は鳴りません
- Ogg Vorbis ファイルの読み込み中は、ゲームが一時的に止まります（長い曲では数秒）

### その他

- [ImGui連携](/guide/plugins/imgui)プラグインには対応していません
- カスタムシェーダー（GLSL 3.30）は、WebGL2 向け（GLSL ES 3.00）に自動で変換されます。ただし、GLSL ES 3.00 にない機能は使えません

## デバッグ

`dotnet run` で起動したゲームは、ブラウザの開発者ツールでエラーやログを確認できます。

Visual Studio Code でブレークポイントやステップ実行を使う場合は、[Prometeのリポジトリ](https://github.com/prometeapp/Promete)の `.vscode/launch.json` と `.vscode/tasks.json`、`Promete.Web.Example/Properties/launchSettings.json` を参考にしてください。

## ノート

- Webバックエンドは実験的な機能です。不具合を見つけた場合は、デスクトップ版で同じ問題が起きるかどうかを確認してみてください
- Prometeのリポジトリにある `Promete.Web.Example` は、Web版のサンプルです。`dotnet run --project Promete.Web.Example` で動かせます

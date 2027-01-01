## Unreleased

### Promete

#### Features

- ゲーム画面の表示方法を選べる `IGameView.DisplayMode` を追加しました
    - `DisplayAttachmentMode.Normal` / `Centered` / `CenteredAdaptive` / `Detached` から選べます。既定は `Normal` で、従来と同じ動作です
    - `Normal` 以外では、`IGameView.Size` がウィンドウの大きさと連動しなくなります。ウィンドウの大きさは、追加した `IGameView.WindowSize` で取得・設定できます
    - ウィンドウ内の表示先を表す `IGameView.DisplayRect` を追加しました。`Mouse` の座標は、これを基準に変換されます
    - `Normal` 以外は、OpenGL デスクトップバックエンドで動作します。Vulkan デスクトップと Web では、設定しても無視されます
- ポストプロセスを適用し終えた描画結果を取得できる `IScreenBlitter.OutputTexture` を追加しました
- 子ノードの型を `T` に固定できる `Container<T>` を追加しました (#167)
    - `Container` と同じ描画・トリム・`AutoSize` の動作です。`T` 以外のノードを追加するとコンパイルエラーになります
    - Setup API の `.Children(...)` でも使えます
- 子ノードの追加・削除を知らせる `ChildAdded` / `ChildRemoved` イベントを、`Container` と `Container<T>` に追加しました (#168)
    - 別のコンテナへの付け替えや、破棄された子ノードの片付けでも発生します
    - `ContainableNode` の派生クラスでは、`OnChildAdded` / `OnChildRemoved` をオーバーライドして処理できます
    - 購読者が 2 つ以上いるイベントの発生中に、同じコンテナの子ノードを増減すると、`InvalidOperationException` が発生します
- コルーチンの最初の処理をいつ実行するかを選べる `CoroutineStartTiming` を追加しました (#169)
    - `Immediate` を指定すると、`Start` を呼んだその場で、最初の `yield return` まで進みます。既定は `NextFrame` で、従来と同じ動作です
    - `coroutines.Start(MyCoroutine(), CoroutineStartTiming.Immediate)` のように 1 回ごとに指定できます。アプリ全体の既定は、`CoroutineManager.DefaultStartTiming` で変えられます
- DI に登録していないクラスを、コンストラクタ注入で生成する `PrometeApp.Instantiate` を追加しました (#181)
    - プラグイン以外のコンストラクタ引数は、`app.Instantiate<Foo>("bar")` のように渡せます
- スプライト用のカスタムシェーダーを、フラグメント側の処理だけで書ける `SpriteShaderProgram` を追加しました
    - `SpriteShaderProgram.Create().Effect(source).Compile()` のように作ります。`ShaderProgram` の派生クラスなので、`Material` にそのまま渡せます
    - 色を返す `effect` 関数と、自分の uniform だけを書きます。頂点シェーダーや入出力の宣言、`TintColor` の適用、premultiplied alpha への変換は不要です
    - 元の絵の色は `source(uv)` で読みます。スプライトシートのコマでも、隣のコマの色は混ざりません
    - `WithPadding` を指定すると、縁取りのように元の絵の外側へはみ出すエフェクトを描けます
    - OpenGL デスクトップと Web で使えます。Vulkan デスクトップでは、`Compile` で `NotSupportedException` が発生します
    - `Sprite` と `NineSliceSprite` で使えます (`NineSliceSprite` は `WithPadding` なしのみ)。`PieSprite`・`DeformedSprite`・`Shape`・ポストプロセスで使うと、`NotSupportedException` が発生します
- `Material` の uniform に、`System.Drawing.Color` をそのまま渡せるようになりました

#### Enhancements

- `VorbisAudioSource` が、曲全体を前もってデコードせず、再生しながら必要な分だけをデコードするようになりました (#121)
    - 読み込みがすぐに終わり、メモリもファイルの大きさ程度しか使いません。Web バックエンドで、読み込みの間ゲームが止まることもなくなります
    - `IsLoadingFinished` は常に `true`、`LoadedSize` は常に全体のサンプル数を返します。読み込みの完了を待つコードは、そのままでも動きますが、不要になりました
    - `Stream` から作る場合は、コンストラクターの中でストリームを最後まで読み、閉じます
    - 再生中に `Dispose` すると、そこで再生が終わります
    - 再生位置を前に戻すと、曲の先頭からデコードし直すため、長い曲では時間がかかることがあります。ループ再生では起きません
- `ContainableNode.IsTrimmable` を非推奨にしました。`Container` と `Container<T>` の `IsTrimmable` は、これまでどおり使えます (#167)
- `Material` の uniform が無視されたとき (シェーダーに同名の uniform がない、値の型に対応していない) に、警告を 1 度だけ出すようになりました

#### Bug Fixes

- macOS で、コルーチンなどの更新処理の中から `IGameView.IsFullScreen` や `Size` などを変えると、実行中のコルーチンが壊れることがある不具合を修正しました
    - 更新や描画の最中に OS が再描画を求めても、更新を入れ子で実行しなくなりました
    - 描画の最中に再描画を求められたとき、描きかけの画面を表示しないようにしました
- `PlayOneShot` の再生中にアプリを終了すると、`AudioPlayer` を破棄していても Windows で異常終了する不具合を修正しました (#170)
    - `AudioPlayer.Dispose` が、再生中の単発再生を止めるようになりました。止まった `PlayOneShotAsync` の待機は、例外にならず正常に完了します
    - 破棄した後に `PlayOneShotAsync` を呼ぶと、`ObjectDisposedException` が発生するようになりました。`PlayOneShot` は例外を出さず、何も再生しません
    - Web バックエンドでは、破棄した後も単発再生が鳴り終わるまで続きます
    - 独自の `IAudioProvider` で単発再生を止められるようにするには、追加した `CancellationToken` つきの `PlayOneShotAsync` を実装してください
- `PlayAsync` の再生中に `AudioPlayer` を破棄すると、待機が完了しない不具合を修正しました
- 終了したコルーチンに `Stop` を呼ぶと、`IEnumerator` の `Dispose` が再び呼ばれる不具合を修正しました
- 破棄された子ノードがコンテナから外れても、`Parent` が元のコンテナを指したままになる不具合を修正しました
- コンテナの `Remove` に子ではないノードを渡すと、そのノードの `Parent` が外れる不具合を修正しました (#177)
- `Use<TPlugin, TImpl>()` や `Use<TPlugin>(instance)` で実装とは別の型として登録したプラグインの、`IInitializable.OnStart` と `IUpdatable.OnUpdate` が呼ばれない不具合を修正しました
    - `Use<TPlugin>(instance)` で渡したインスタンスの `Dispose` も、アプリの終了時に呼ばれるようになります
- `Use(instance)` で渡したインスタンスが、それを使うほかのプラグインより先に `Dispose` されることがある不具合を修正しました
- 同じプラグインを重ねて `Use` すると、`OnStart` や `OnUpdate` が登録した回数だけ呼ばれる不具合を修正しました

### Promete.ImGui

#### Features

- ゲーム画面を ImGui のウィンドウの中に表示する `ImGuiGameView` を追加しました
    - OpenGL デスクトップバックエンドで動作します

### Promete.Vulkan.Validation

#### Bug Fixes

- Promete 2.5 と組み合わせたとき、終了時にデバッグメッセンジャーが破棄されずに残らないようにしました

## Promete 2.4.0

レイアウト用のコンテナ (`StackContainer`、`Container.AutoSize`)、自由に変形できる `DeformedSprite`、ノードの合成モード (`BlendMode`)、実行中に切り替えられる VSync などを追加しました。

### Features

- ノードに合成モード `Node.BlendMode` を追加しました
    - ノードを描画先に重ねる方法を、`BlendMode.Normal` / `Add` / `Multiply` / `Screen` / `Subtract` から選べます。既定は `Normal` で、従来と同じ見た目です
    - `BlendMode` は、係数 (`BlendFactor`) と演算 (`BlendOperation`) を持つレコードです。独自の合成モードも作れます
    - 標準のシェーダーは、premultiplied alpha で出力します。カスタムシェーダーは `ShaderProgram.WithPremultipliedOutput()` で、出力の形式を宣言できます。宣言しなければ、従来どおりストレートアルファとして扱うため、既存のシェーダーはそのまま動きます
    - `Texture2D.IsPremultiplied` を追加しました。`RenderTexture` のテクスチャは `true` になります
    - 合成モードが異なるノードは、同じバッチにまとめられません
    - 一部の組み合わせには制約があります。詳しくはガイドを参照してください
- 4 つの頂点を自由に指定できる `DeformedSprite` を追加しました (#68)
    - `TopLeft` / `TopRight` / `BottomLeft` / `BottomRight` で、頂点を `Location` からの相対座標として指定します。`SetVertices` でまとめて設定することもできます
    - 台形や平行四辺形のように変形しても、テクスチャが継ぎ目なく貼られます (凸四角形)。凹んだ四角形や辺が交差する四角形も描画できます
    - `Size` と `Pivot` は頂点から自動で決まります
- 実行中に VSync を切り替えられる `ITimeProvider.IsVsyncMode` を追加しました
    - v1にあり、v2で対応が漏れていた機能です
    - 垂直同期に対応しないバックエンドでは、設定しても無視されます
    - Vulkan デスクトップバックエンドでも、切り替えがスワップチェーンに反映されます
    - 切り替わったことを知らせる `SilkNetCommonTimeProvider.VsyncModeChanged` を公開しました
- `Container.AutoSize` を追加しました
    - 有効にすると、子ノードの位置・サイズ (回転・スケール・ピボットを含む外接矩形) に応じて `Size` が自動で決まります
    - 子ノードの追加・削除や、位置・サイズなどの変更に追従します。入れ子の `AutoSize` コンテナも連鎖して更新されます
    - `AutoSize` が有効な間、`Size` / `Width` / `Height` への代入は無視されます
- `StackContainer` を追加しました
    - 子ノードを縦または横に自動で積み重ねるコンテナです。`new StackContainer(StackDirection.Vertical, gap: 3) { ... }` のように使います
    - 周囲の余白 `Padding`、並べる方向と直交する方向の揃え位置 `Align` (`Start` / `Center` / `End`) を指定できます
    - `Size` は常に自動で決まります
- `Node.NotifyLayoutChanged()` を追加しました
    - カスタムノードが、サイズや描画範囲に影響するプロパティを独自に持つ場合に、値が変わったときに呼び出します
    - `Location` / `Size` / `Scale` / `Angle` / `Pivot` や、`Sprite`・`Text` は自動で通知されます
- 任意の矩形で画像を切り抜く `LoadSpriteSheet` / `LoadSpriteSheetAsync` を追加しました
    - サイズがバラバラの画像を詰め込んだアトラスのように、格子状ではない画像を、`RectInt` で直接指定して切り抜けます
    - 矩形は `params` で渡します。戻り値は、渡した矩形と同じ順序・同じ長さです。矩形同士が重なっていても構いません
    - パスを受け取る版と `Stream` を受け取る版があります。`TextureOptions` を渡す場合は、矩形より前に置きます
    - 画像の範囲外にはみ出す矩形や、幅・高さが 0 以下の矩形を渡すと `ArgumentException` が発生します
    - 得られたテクスチャが 1 枚の画像を共有する点は、格子状に切り抜く版と同じです
- 画像のピクセルを読み書きできる `RgbaImage` を公開しました (#157)
    - `RgbaImage.Load` で PNG / BMP を読み込み、`GetPixel` / `SetPixel` でピクセルの色を読み書きできます
    - `Pixels` (読み取り専用) や `ToArray` で、RGBA8888 のバイト列として取得できます
    - `new RgbaImage(width, height)` などで画像を作り、`SaveAsPng` で PNG として保存できます

### Bug Fixes

- `PieSprite` の `Percent` が 100 のとき、何も描画されなかった不具合を修正しました (OpenGL・Vulkan)
- `FrameBuffer` をスプライトで描画すると、アルファが二重に掛かっていた不具合を修正しました
    - 合成モードの追加に伴い、`RenderTexture` を premultiplied alpha として扱うようになったためです
- `RenderTexture` のクリア色を、premultiply してからクリアするようにしました
    - `Color.Transparent` (白・アルファ 0) でクリアしたとき、白く浮いていた問題が直ります
    - 画面用の `RenderTexture` は、これまでどおり `App.BackgroundColor` をそのままクリアします。半透明の背景色でも、色は変わりません

### Compatibility

- GL の標準ランナーは、描画の最後でブレンド設定を v2.3 までの状態に戻します。前の状態に頼る独自のランナーでも、直前のノードの合成モードの影響を受けません
- `GLDrawPrimitiveCommandRunner` と `GLDrawPieTextureCommandRunner` の `public` な `Draw` は、旧シグネチャのオーバーロードを残しています

## Promete.Web 2.4.0

`Promete` 2.4.0 に合わせて、`ITimeProvider.IsVsyncMode` に対応し、タッチ操作を改善しました。

### Enhancements

- `ITimeProvider.IsVsyncMode` に対応しました
    - ブラウザの描画ループはディスプレイのリフレッシュに同期するため、常に `true` で、変更はできません
- タッチ操作で、最初の 1 本の指だけをマウスとして扱うようにしました
    - canvas の `touch-action` を無効にし、ブラウザのスクロールやズームに操作を取られないようにしました
    - 指が複数あっても、2 本目以降の指はマウスの操作になりません
    - `pointercancel` のときも、ボタンを離した扱いにします。ボタンが押されたままになりません

## Promete 2.3.1

回転・反転したノードまわりの不具合を中心に、描画と座標の不具合を修正しました。API の追加・破壊的変更はありません。

### Enhancements

- `TilemapRenderingMode.Auto` の判定基準を、画面に映る範囲のマス数と、登録済みのタイル数の比較に変更しました
    - 従来はタイルマップ全体の幅・高さで判定していたため、タイルがまばらで広い範囲に散らばっているマップで、無駄に `Scan` が選ばれていました
    - 登録済みのタイル数が画面に映る範囲のマス数以下なら `RenderAll`、多ければ `Scan` を選びます

### Bug Fixes

- `Node.AbsoluteLocation` / `AbsoluteScale` / `AbsoluteAngle` が、親ノードの回転・ピボット・反転 (負のスケール) を反映していなかった不具合を修正しました
    - ワールド行列から求めるようになり、描画前でも最新の値を返します
    - `AbsoluteLocation` は、ピボット点の画面上の座標を返します。ピクセルスナップは適用されません
    - `AbsoluteAngle` は -180° 〜 180° に正規化されます
- `Tilemap` の `Scan` が、タイルマップや親ノードが回転・反転していると、画面内のタイルを正しく判定できなかった不具合を修正しました
    - タイルが描画されなかったり、画面端で欠けたりすることがありました
    - 入れ子の変形や、`FrameBuffer` の中に置いた場合にも対応しました。回転時は、画面外のタイルを多少含めて描画します
- `Container` のトリム (`Size` による切り抜き) が、`Pivot` や負のスケールを考慮していなかった不具合を修正しました
    - 切り抜く範囲は、`Size` の矩形を画面上の座標へ変換した外接矩形になります
- `FrameBuffer` の子ノードを描画するときの `RenderContext` が、ゲーム画面のサイズのままになっていた不具合を修正しました
    - `WindowSize` / `ActualWidth` / `ActualHeight` が `FrameBuffer.Size` に、`WindowScale` が `1` になります
    - ゲーム画面と違うサイズの `FrameBuffer` で、`Tilemap` の画面内判定やトリムのクランプがずれていました
- `PieSprite` に `LoadSpriteSheet` で切り出したセルを指定すると、セルではなくアトラス全体を基準に描画していた不具合を修正しました (OpenGL・Vulkan)

## Promete 2.3.0

タイルマップのタイルが、テクスチャ以外のものも描画できるようになりました。また、シーンの登録漏れをビルド時に警告で知らせるようになりました。

### Features

- `ITile` に、タイルの描画コマンドを直接キューに積む `Collect` を追加しました
    - オーバーライドすると、図形やテキストなど、テクスチャ以外のものをタイルとして描画できます
    - 既定の実装は、従来どおり `GetTexture` が返すテクスチャを描画します。既存の `ITile` の実装は、変更しなくてもそのまま動きます
    - `GetTexture` にも既定の実装 (`NotSupportedException` をスローする) を追加しました。`Collect` をオーバーライドするタイルでは、`GetTexture` を実装する必要はありません
- 実行時に「シーンが登録されていない」エラーになる使い方を、ビルド時に知らせるようになりました
    - `PROMETE0003` (警告): `UseScenesFrom` で指定していないプロジェクトのシーンを、`LoadScene` / `PushScene` / `Run` で読み込んでいます
    - `PROMETE0004` (情報): 参照しているプロジェクトにシーンがありますが、`UseScenesFrom` で指定されていません
    - `PROMETE0005` (警告): 自動登録されないシーン (`[IgnoredScene]` が付いている、抽象クラス、公開コンストラクタが無いなど) を読み込んでいます。理由はメッセージに表示されます
    - `UseScenesFrom` に渡すアセンブリを静的に特定できない場合 (`UseScenesFrom<T>()` / `UseScenesFrom(typeof(T).Assembly)` 以外の書き方) は、誤検知を避けるため `PROMETE0003` / `PROMETE0004` を出しません
    - `Use<T>()` で手動で登録したシーンには、`PROMETE0005` を出しません

## Promete 2.2.0

テクスチャの補間方法・アドレスモードを指定できるようになり、テクスチャの非同期読み込みにも対応しました。

あわせて `TextureFactoryBase` の設計を見直し、独自のバックエンドを実装する際の負担を大きく減らしました。

ゲームを作る側のAPIに、破壊的変更はありません。ただし、ヘッドレスバックエンドでの `Load` の挙動が変わります (Enhancements を参照)。独自のバックエンドを実装している場合は、対応が必要です (Breaking Changes を参照)。

### Features

- テクスチャの生成時に、補間方法とアドレスモードを指定できるようになりました
    - `TextureOptions` に、補間方法 `TextureFilterMode` (`Nearest` / `Linear`) と、アドレスモード `TextureAddressMode` (`Clamp` / `Repeat` / `Mirror`) を指定します。既定値は従来どおり `Nearest` と `Clamp` です
    - `Load`、`LoadSpriteSheet`、`Load9Sliced`、`Create`、`CreateSolid` に、`TextureOptions` を受け取るオーバーロードを追加しました。既存のオーバーロードの挙動は変わりません
    - `Linear` を `LoadSpriteSheet` で読み込んだテクスチャに用いると、隣り合うセルのピクセルが滲んで見えることがあります。ピクセルパーフェクトな描画が必要なスプライトシートには、既定の `Nearest` を用いてください
    - `Silk.NET.OpenGL` の `TextureWrapMode` との衝突を避けるため、アドレスモードの型名は `TextureAddressMode` としています
- テクスチャを非同期に読み込む `LoadAsync` / `LoadSpriteSheetAsync` / `Load9SlicedAsync` を追加しました
    - 画像のデコードはスレッドプールで行い、GPU への転送は OpenGL・Vulkan バックエンドではメインスレッドで行います。ゲームのメインループを止めずに、読み込みを進められます
    - メインスレッドでの転送は、次のフレームの開始時に実行されます。メインループが動作していない間は完了しません
    - `await` の後の処理は、メインスレッドとは限りません。シーンやノードを操作する場合は、コルーチンの `WaitForTask` や `App.NextFrame` を用いてください
    - `CancellationToken` で、転送の開始前までキャンセルできます。転送を開始した後のキャンセルは無視され、テクスチャが返されます
- `Texture2D.IsSubTexture` を追加しました。`LoadSpriteSheet` で切り抜かれたテクスチャなど、テクスチャの一部の領域のみを指している場合に `true` になります
    - サブテクスチャを `TextureFactoryBase.Update` に渡すと、`InvalidOperationException` が発生します

### Breaking Changes (バックエンド開発者向け)

`TextureFactoryBase` を継承した独自のテクスチャファクトリを実装している場合のみ、対応が必要です。

- `TextureFactoryBase` の abstract メンバーを、次の 3 つに置き換えました
    - `protected abstract int UploadTexture(in TextureUploadRequest request)`: ビットマップ (RGBA8888)、サイズ、サンプリング設定を受け取り、GPU に転送してハンドルを返します
    - `protected abstract void UpdateTexture(int handle, VectorInt offset, VectorInt size, ReadOnlySpan<byte> rgba)`: GPU 上のテクスチャの一部を書き換えます
    - `protected abstract void DestroyTexture(int handle)`: GPU 上のテクスチャを破棄します
- `Load` / `LoadSpriteSheet` / `Load9Sliced` / `Create` / `CreateSolid` / `Update` は、abstract から virtual になり、基底クラスが共通の実装を提供します
    - 画像のデコード、スプライトシートの切り抜き、9スライスの分割、`Texture2D` の生成は、基底クラスが行います。バックエンドで実装する必要はありません
    - これらを `override` していた場合は、削除することをお勧めします。残した場合もコンパイルは通りますが、`TextureOptions` を受け取るオーバーロード経由では呼ばれません (`Update` を除く)。独自の実装が必要な場合は、`TextureOptions` を受け取る側をオーバーライドしてください
- 移行の手順
    1. 旧 `Load` / `Create` / `CreateSolid` / `LoadSpriteSheet` / `Update` の `override` を削除する
    2. `Create` の中身 (GPU への転送) を `UploadTexture` に、`Update` の中身を `UpdateTexture` に、`Texture2D` の `onDispose` で行っていた破棄を `DestroyTexture` に移す
    3. `Texture2D` を `new` する処理は不要になる (基底クラスが行う)

### Enhancements

- ヘッドレスバックエンドのテクスチャファクトリが、画像を実際にデコードするようになりました
    - **挙動が変わります**: 存在しないファイルや不正な画像を `Load` すると、他のバックエンドと同様に例外が発生します。ヘッドレスのテストで、実在しないパスを `Load` していた場合は、実在するファイルに差し替えてください
- テクスチャの生成・更新時の引数検証を、基底クラスで行うようにしました
    - `Create` に、サイズに対して不足したビットマップを渡すと、`ArgumentException` が発生します
    - `Update` に、テクスチャの範囲外の領域や、サイズに対して不足したビットマップを渡すと、`ArgumentOutOfRangeException` / `ArgumentException` が発生します
- バックエンド向けに、`protected virtual Task<int> UploadTextureAsync(byte[], VectorInt, TextureOptions)` を追加しました
    - 既定の実装は、`UploadTexture` を呼び出されたスレッドで同期的に実行するため、実装は必須ではありません
    - `UploadTexture` を特定のスレッドで実行する必要があるバックエンドは、オーバーライドして、そのスレッドへ処理を委譲してください

### Bug Fixes

- `LoadSpriteSheet` で返されたテクスチャを、セルごとに `Dispose` すると、全セルが共有する 1 枚のテクスチャを何度も破棄していた不具合を修正しました
    - いずれかのセルを `Dispose` した時点で一度だけ解放され、以降の `Dispose` は何もしません。「1 つでも `Dispose` すると全セルが使えなくなる」という従来の仕様は変わりません
- `LoadSpriteSheet` で指定した分割数が画像からはみ出す場合に、例外の前にテクスチャが GPU に残ってしまう不具合を修正しました

## Promete 2.1.0

Promete v2.1では、ゲームをWebブラウザ上で動かせる `Promete.Web` パッケージを追加しました（実験的）。

コアには、ブラウザ対応のための拡張点を追加しています。破壊的変更はありません。

### Features

- `Promete.Web` パッケージを追加しました (実験的)
    - .NET の WebAssembly と WebGL2 を用いて、ゲームをWebブラウザ上で動かせます
    - `BuildWithOpenGLDesktop()` の代わりに `BuildWithWeb()` で使用します
    - `<PrometeAsset>` で指定したアセットを起動前に読み込むため、デスクトップ版と同じコードでアセットを読み込めます
    - 既定のHTML・JavaScriptを同梱しており、プロジェクトに置いたファイルで差し替えることもできます
    - Releaseビルドでは、AOTコンパイルが既定で有効になります
    - 対応していない機能や制約は、ドキュメントの「Webブラウザ対応」を参照してください
- フォントの生成方法を、バックエンドが差し替えられるようになりました
    - `IFontProvider` を実装し、`BackendBase.SetupFontProvider()` をオーバーライドして提供します
    - 既定はこれまでどおり FreeType を用います
- 音声の出力先を、バックエンドが差し替えられるようになりました
    - `IAudioProvider` を実装し、`BackendBase.SetupAudioProvider()` をオーバーライドして提供します
    - `AudioPlayer` と `PlayOneShot` は、バックエンドが提供する出力を用います。既定はこれまでどおり OpenAL を用います
- OpenGLバックエンドをリファクタリングしました
    - 複数のOpenGL系バックエンドが存在するため、共通となるベースクラス `GLBackendBase` を追加しました
    - テクスチャ・RenderTexture・シェーダー・画面転送などのGLの部品の組み立てを共通化します
    - `IGLGameView` を実装したゲーム画面と組み合わせ、`BuildWithGLBackend<TBackend>()` でアプリケーションを構築できます
    - `OpenGLDesktopBackend` も `GLBackendBase` を用いるようになりました。挙動は変わりません

### Enhancements

- OpenGL ES (WebGL2) のコンテキストでは、シェーダー (GLSL 3.30) を GLSL ES 3.00 へ自動的に変換するようにしました
- エントリアセンブリを取得できない環境でも、`UseScenesFrom` で指定したアセンブリからシーンを登録できるようにしました
- `PrometeApp.Run` や `OnStart`、`OnUpdate` などのライフサイクルの契約を、XMLドキュメントに明記しました

### Bug Fixes

- シーンのコンストラクタで例外が発生すると、以降のシーン遷移がすべて失敗する不具合を修正しました
    - `LoadScene` では現在のシーンを破棄済みとして扱い、`PushScene` では元のシーンを再開してから例外を再スローします
- `CompatibleWindow.RawInputContext` が常に `null` を返す不具合を修正しました
- `Mouse` の `Click` / `ButtonDown` / `ButtonUp` / `Move` イベントの座標が、`PixelRatio` が 1 でない環境で `Mouse.Position` とずれる不具合を修正しました
- 参照先ライブラリの `internal` なシーンに対して、実際には登録されているのに `PROMETE0001` の警告が出てしまう不具合を修正しました

## Promete 2.0.0

Promete v2では、より高速な描画を実現する新たなレンダリングシステムと、フレームバッファやシェーダーに対する高度なサポートを追加しました。

また、必要なランタイムを .NET 10 へ更新しました。

破壊的変更を伴う、APIの全体的な整理・書き直しを実施しているため、既存プロジェクトには慎重なマイグレーションが必要です。

### Breaking Changes

- `IWindow` インターフェイスを廃止し、`BackendBase` ベースの新しいバックエンドアーキテクチャに移行しました
    - `IWindow` が担っていた複合責務（ウィンドウ管理・時間情報・テクスチャ・イベント）を以下のように分離しました
    - `IGameView`: 画面表示に関するインターフェイス
    - `ITimeProvider`: 時間情報（DeltaTime, TotalTime等）に関するインターフェイス
    - `BackendBase`: バックエンド実装の抽象基底クラス
    - `IWindow` は後方互換のため `[Obsolete]` として残してありますが、新規コードでは `IGameView` / `ITimeProvider` を直接使用してください
- `TextureFactory` を `TextureFactoryBase`（基底クラス）に名称変更しました
- `PrometeApp` にライフサイクルイベント（`PreUpdate`, `PostUpdate`, `PreRender`, `PostRender` 等）を移動しました
- グラフィック描画の仕組みとして、コマンドキューシステムに移行しました
    - テクスチャ・プリミティブ描画、マスクモード有効化など、GPUへの命令を「コマンド」としてカプセル化して扱うレイヤーを新たに導入しました
    - 従来のNode Rendererを廃止しました。Nodeは描画コマンドを直接発行するようになりました
- 角度をfloat値として要求または戻り値とする箇所を `Angle` 構造体に置き換えました
- .NET 10へ移行し、.NET 8のサポートを削除しました。
- ノードの描画位置をデフォルトでピクセル単位にスナップするようになりました
    - `Node.IsPixelSnapEnabled` プロパティ（デフォルト `true`）で制御できます
    - ピボットや位置の端数（例: 奇数サイズ + `Pivot(0.5, 0.5)`）による描画のにじみを防ぎます
    - サブピクセル単位の滑らかな移動・回転・ズーム演出を行うノードでは、`.PixelSnap(false)` で無効化してください
- フォント機能を完全に作り直しました
    - 以前はImageSharpの機能を用いて文字列画像を生成したものを表示していましたが、レイアウトとラスタライズを 直接 Promete が行うようになりました
    - `Font` は、グリフソースとサイズ・スタイルを束ねた不変の値オブジェクトになりました
    - ImageSharp によるテキスト描画を廃止し、FreeType でグリフを供給してグリフアトラスへ集約する方式に変更しました
    - `Text` はレイアウト結果のグリフを個別に発行します。同一アトラスページのグリフは1回の描画命令にまとめられるため、内容を毎フレーム書き換えてもテクスチャの再生成は発生しません
- SixLabors.ImageSharp への依存を廃止し、PNG / BMP の読み込みと PNG の書き出しを Promete 自身で実装しました
    - 画像の読み込みで対応する形式は PNG と BMP のみになりました。JPEG・GIF などを読み込んでいた場合は PNG へ変換するか、別途ライブラリを用いてください
    - PNG は全カラータイプ・ビット深度 (1〜16bit)・Adam7 インターレース・tRNS に、BMP は 1〜32bit・BITFIELDS・トップダウンに対応します。RLE 圧縮の BMP は非対応です
    - `TextureFactoryBase.LoadFromImageSharpImage` と、ImageSharp の `Image` を受け取る `Load9Sliced` オーバーロードを削除しました。独自のテクスチャファクトリでの実装は不要になります
    - `SixLabors.ImageSharp` は推移的にも入らなくなります。利用側で使っている場合は自分で `PackageReference` を追加してください
- `TextureFactoryBase` に抽象メンバー `Update(Texture2D, VectorInt, VectorInt, byte[])` を追加しました
    - グリフアトラスへの部分書き込みに使用します
    - 独自のバックエンドを実装している場合は、このメンバーの実装が必要です
- オーディオシステムを再設計しました
    - `IAudioSource` をfloat32・フレーム単位の契約に変更しました
        - `int? Frames`（総フレーム数。未確定・無限ストリームの場合は`null`）、`Channels`、`SampleRate`、`FillSamples(Span<float> buffer, int offsetFrames)` を実装します
        - `Bits` プロパティを廃止しました
    - `AudioPlayer` は常駐のレンダーループ（pull型）で動作するようになりました。常に音声出力を続け、停止中は無音を出力します
    - 再生はステレオ出力に固定されます
- シーンの自動登録を、実行時のリフレクションからコンパイル時のソースジェネレータ (`Promete.SceneGen`) に移行しました
    - シーンは `internal` 以上の可視性が必要です。生成コードは同一アセンブリのトップレベルクラスに置かれるため、`private` なネスト型は参照できず自動登録の対象外になります (`PROMETE0001` の警告が出ます)
    - コンパイル時に参照が存在しないアセンブリ (実行時に読み込むプラグイン等) のシーンは、原理的に列挙できません
    - エントリアセンブリ以外にシーンを置く場合は、新たに追加した `UseScenesFrom` でそのアセンブリを指定してください
- 内部的に依存するグラフィックスライブラリ Silk.NET を net10.0 および NativeAOT に対応させるため、専用のフォーク (`prometeapp/Silk.NET`) に差し替えました
    - パッケージ ID は `Promete.Silk.*` です。upstream の `Silk.NET.*` は nuget.org でプレフィックスが予約されているため、別 ID で配布しています
    - 推移的依存で使用している場合、 **アセンブリ名と名前空間は `Silk.NET.*` のまま**なので、`using Silk.NET.OpenGL;` のようなコードは変更不要です
    - Silk.NET を直接参照しているプロジェクトは、`PackageReference` の ID を `Promete.Silk.*` に揃えてください。upstream のものと併用すると、同じアセンブリ名が二重に持ち込まれます

### Features

- シェーダーAPIを追加しました
    - `ShaderProgram` クラスを用いて、シェーダーの読み込み・コンパイルを行えるように
    - 生成したシェーダーとユニフォーム値の組み合わせを `Material` クラスで保持できるように
        - `Node.Material` プロパティおよび `PrometeApp.PostProcessMaterials` プロパティで用います
- スクリーン全体に対し、シェーダーを用いてポストプロセスできるようになりました
- `Angle` 構造体を新規追加しました
- `Texture2D`: UV座標を追加しました
- `OpenGLTextureFactory`: `LoadSpriteSheet` で、同じハンドルのUV違いの `Texture2D` を生成するように
- `AudioPlayer`: シーク機能を追加しました
    - `Time` / `TimeInSamples` プロパティに値を設定すると、その位置へシークします
    - 再生していないときに設定した値は、次回再生時の開始位置になります（`Stop()` で 0 にリセット）
    - 範囲外の値は音源の長さの範囲内にクランプされます
- `AudioPlayer`: DSPフィルター機能を追加しました
    - `Filters`（`ObservableCollection<IAudioFilter>`）に追加することで、出力段にDSPエフェクトを適用できます
    - 標準フィルターとして `DelayFilter`（Time/Feedback/Mix）、`LowPassFilter`（CutoffFrequency/Resonance）、`DistortionFilter`（Drive/Level）を `Promete.Audio.Filters` 名前空間に追加しました
    - フィルターは再生停止中・無音中も毎バッファ呼び出され続けるため、ディレイの残響などが自然に鳴り切ります。パイプラインが自動的に `Reset()` を呼ぶことはありません
    - `IAudioFilter` インターフェースを実装することで、独自のDSPフィルターを追加できます
- `AudioPlayer.PlayOneShot` / `PlayOneShotAsync` に `followsMasterGain` 引数を追加しました（デフォルト`false`。`true`にするとプレイヤーの`Gain`を乗算します）
- `WaveAudioSource`: 8/16/24/32bit PCM に加え、32bit float WAV の読み込みに対応しました
- `AudioPlayer` のパンをconstant-powerのソフトウェア実装に変更し、ステレオ音源に対してもパンが効くようになりました
- 複数の `AudioPlayer` を同時に使用できるようになりました（BGM用・SE用など）。内部で `AudioDevice` がALCコンテキストを共有します
- `AudioPlayer.BufferSize` のデフォルト値は1024フレーム（実効レイテンシ約70ms）です
- Trim と NativeAOT に対応しました
    - シーンの自動登録をソースジェネレータに移行し、バックエンドの探索を明示登録に変更したことで、リフレクションに依存しなくなりました
    - `PublishAot` / `PublishTrimmed` は**コマンドラインではなく csproj に記述してください**。グローバルプロパティとして渡すと、netstandard2.0 の `Promete.SceneGen` にも伝播して `NETSDK1207` になります
- Vulkan バックエンドを追加しました (実験的)
    - `BuildWithVulkanDesktop()` で使用します
    - macOS では MoltenVK を同梱しているため、Vulkan SDK の事前インストールは不要です
    - シェーダーの仕様はバックエンド依存です。Vulkan では Vulkan 方言の GLSL が必要で、OpenGL 向けに書いたシェーダーはそのままでは使えません
- フォント周りの機能を追加しました
    - `IGlyphSource`: コードポイントからグリフを供給する抽象。ベクターフォント・ビットマップフォント・外字を同一の枠組みで扱えます
    - `FreeTypeGlyphSource`: 埋め込みビットマップストライクを自動的に利用するため、ドット絵フォントもピクセルパーフェクトに描画できます
    - `BitmapGlyphSource`: 画像ベースのビットマップフォントおよび外字。フォントサイズは元の大きさに対する整数倍として解決し、ドットを保ちます
    - `CompositeGlyphSource`: フォールバックチェーン。外字の差し込みと、収録されていない文字の補完を同じ仕組みで解決します
    - `GlyphAtlas`: ラスタライズ済みグリフを1枚のテクスチャへ集約します
    - `TextLayoutEngine`: 行分割・整列・カーニング・文字間を解決します
- `Font.FromFile` に `faceIndex` 引数を追加し、TTC などのフォントコレクションに対応しました
- 外字に対応しました
    - PTML に終了タグを持たない単独タグを導入し、`<tex=名前>` で外字を差し込めます
    - `INamedGlyphSource` により名前からグリフを引けます。`BitmapGlyphSource` は名前付き登録時に私用領域のコードポイントを自動採番します
- テキストの縁取りに対応しました
    - ラスタライズ後のアルファを膨張させて生成するため、ビットマップフォントや外字にも同じように適用できます
- 禁則処理に対応しました (`KinsokuMode.Standard`)。句読点や閉じ括弧を行頭に、開き括弧を行末に置かないようにします
- `MaxLines` と `Ellipsis` を追加しました。行が溢れた場合は省略記号を末尾に挿入します
- `PrometeApp.PrometeAppBuilder.Use<TPlugin>(TPlugin instance)` を追加し、生成済みのプラグインを登録できるようになりました
    - インスタンス登録はサービスプロバイダ構築前でも解決できるため、バックエンドの初期化中に参照されるプラグインはこの形式で登録します

### Enhancements

- フレームバッファシステムをリファクタリングしました
    - `FrameBuffer` に `AutoRender` / `AutoClear` プロパティと手動レンダリング用の `Render()` メソッドを追加
        - `AutoRender = false` にすると毎フレームの自動レンダリングを抑止し、任意のタイミングで `Render()` を呼び出せます
        - `AutoClear = false` にすると前フレームの内容を保持したままレンダリングできます
- スクリーン全体をFBOでオフスクリーンレンダリングするよう変更しました
- `ConsoleLayer` の行数計算を、二分探索的な測定からメトリクス参照へ変更しました
- 外部のアセンブリからカスタムノードやバックエンドを実装できるよう、次の API を公開しました
    - `Node.ModelMatrix`
    - `Texture2D` と `RenderTexture` のコンストラクタ、`RenderTexture.Texture` の setter
    - `ShaderProgram.SetCompiledData`、`Material.Uniforms`
    - `DrawTextureBatchedCommand`
    - `TextureFactoryBase.LoadFromImageSharpImage` (`protected internal`)

### Bug Fixes

- `Rect.Intersect` / `RectInt.Intersect`: 幅または高さが0の矩形が、隣接する矩形と重なっていると誤判定される不具合を修正しました


## Promete 1.3.2

- fix(Node): Sizeプロパティを変更しても内部のジオメトリマトリックスが変化しない問題を修正
- fix(OpenGLDesktopWindow): TakeScreenshotAsImage()の戻り値を修正し、警告を抑制
- fix(Rect, RectInt): Centerプロパティを追加し、矩形の中心座標を取得できるように

## Promete 1.3.1

- Windowのレンダリングスケールを2以上にしているときに、Containerのトリムモードが正常に動作しない不具合を修正
- Container: トリムモードを有効化したコンテナが入れ子になっていると、親の範囲外に子がはみ出てしまうことがある不具合を修正

## Promete 1.3.0

- PieSprite ノードを追加
    - Spriteノードの亜種
    - 円グラフのように、画像を扇状に描画可能なスプライトです
    - 指定したパーセンテージの分だけ、上から時計回りに切り抜きます
    - 円状のプログレスバーの実装などにご利用いただけます
- MaskedContainer ノードを追加
    - Container ノードの亜種
    - 指定したマスク画像を用いて子要素を切り抜いて描画できます
    - 複雑なUI要素や、スポットライト表現などに利用できます
- 特別なインターフェイスを実装したプラグインの初期化が、ゲーム開始後に行われるように改善
- `Random` クラスの拡張メソッド `NextVector` などに、便利なオーバーロードをいくつか追加しました

## Promete 1.2.2

- 特別なインターフェイス（IInitializable, IUpdatable, IDisposable）を複数実装していても、そのうち1つしかメソッドが呼ばれない不具合を修正

## Promete 1.2.1

- Keyboard.ClipboardText プロパティを追加
    - 現在のクリップボード上の値を取得/設定できます
    - Silk.NET の不具合により、一部環境で非ASCII文字が文字化けします
- 特定のインターフェイスを実装したプラグインが、ゲーム開始やゲームループなどのイベントを購読できるように
    - IInitializable: ゲーム起動時に行う処理を定義可能に
    - IUpdatable: ゲームループ処理を定義可能に
    - IDisposable: 破棄処理を定義可能に
- Promete: Silk.NET, ImageSharp等の依存関係を更新
- Promete.ImGui: ImGui の依存関係を更新

## Promete 1.2.0

本バージョンには起動できない重大な不具合があるため、リリースを停止しました。1.2.1をご利用ください。

## Promete 1.1.0

- シーン無しで起動する機能を追加
- ノードの子要素に自分自身を追加しようとした際に `ArgumentException` 例外をスローするように
- NextFrame に渡したコールバックが次のフレームではなく現在のフレームで実行される問題を修正

## Promete 1.0.1

### :tada: 正式リリース！

- 内容は1.0.1-rc.6 と同一です。
- AudioPlayerにいくつかの状態変化を起点に発生する、イベントハンドラーを追加しました。
    - StartPlaying - 音声が再生されたときに発生します。
    - StopPlaying - 音声が停止されたときに発生します。
    - FinishPlaying - ソースが最後まで再生されたときに発生します。
    - Loop - ソースが最後まで再生され、ループされたときに発生します。
- **Feat(Rect, RectInt):** 平行移動した結果を返す `Translate` メソッドを追加しました。
- **Feat(Rect, RectInt):** お互いへのキャストおよび、タプルからのキャストができるようになりました。
- **Enhance(ContainableNode):** レンダリング前に、必要に応じて内部の子要素配列をソートするように改善しました。
- **Fix:** CoroutineManager プラグインが利用できなくなっていた重大な不具合を修正しました。
- **Fix(AudioPlayer):** Timeプロパティが極稀におかしな値を返す不具合を修正しました。
- **Fix(AudioPlayer):** 稀に再生が終わらず終端で短いループが発生する不具合を修正しました。
- **Fix(Node):** 破棄されているノードの更新・描画を行わないよう対策しました。

## Promete 1.0.1-rc.6

### Promete v1 正式リリース！

- AudioPlayerにいくつかの状態変化を起点に発生する、イベントハンドラーを追加しました。
    - StartPlaying - 音声が再生されたときに発生します。
    - StopPlaying - 音声が停止されたときに発生します。
    - FinishPlaying - ソースが最後まで再生されたときに発生します。
    - Loop - ソースが最後まで再生され、ループされたときに発生します。
- **Feat(Rect, RectInt):** 平行移動した結果を返す `Translate` メソッドを追加しました。
- **Feat(Rect, RectInt):** お互いへのキャストおよび、タプルからのキャストができるようになりました。
- **Enhance(ContainableNode):** レンダリング前に、必要に応じて内部の子要素配列をソートするように改善しました。
- **Fix:** CoroutineManager プラグインが利用できなくなっていた重大な不具合を修正しました。
- **Fix(AudioPlayer):** Timeプロパティが極稀におかしな値を返す不具合を修正しました。
- **Fix(AudioPlayer):** 稀に再生が終わらず終端で短いループが発生する不具合を修正しました。
- **Fix(Node):** 破棄されているノードの更新・描画を行わないよう対策しました。

## Promete 1.0.1-rc.5

- Promete v1 正式リリース！
- AudioPlayerにいくつかの状態変化を起点に発生する、イベントハンドラーを追加しました。
    - StartPlaying - 音声が再生されたときに発生します。
    - StopPlaying - 音声が停止されたときに発生します。
    - FinishPlaying - ソースが最後まで再生されたときに発生します。
    - Loop - ソースが最後まで再生され、ループされたときに発生します。
- **Fix:** CoroutineManager プラグインが利用できなくなっていた重大な不具合を修正しました。
- **Fix(AudioPlayer):** Timeプロパティが極稀におかしな値を返す不具合を修正
- **Fix(AudioPlayer):** 稀に再生が終わらず終端で短いループが発生する不具合を修正
- **Fix(Node):** 破棄されているノードの更新・描画を行わないよう対策

## Promete 1.0.1-rc.4

- Promete v1 正式リリース！
- AudioPlayerにいくつかの状態変化を起点に発生する、イベントハンドラーを追加しました。
    - StartPlaying - 音声が再生されたときに発生します。
    - StopPlaying - 音声が停止されたときに発生します。
    - FinishPlaying - ソースが最後まで再生されたときに発生します。
    - Loop - ソースが最後まで再生され、ループされたときに発生します。
- **Fix:** CoroutineManager プラグインが利用できなくなっていた重大な不具合を修正しました。
- **Fix(AudioPlayer):** Timeプロパティが極稀におかしな値を返す不具合を修正
- **Fix(AudioPlayer):** 稀に再生が終わらず終端で短いループが発生する不具合を修正

## Promete 1.0.1-rc.3

- Promete v1 正式リリース！
- AudioPlayerにいくつかの状態変化を起点に発生する、イベントハンドラーを追加しました。
    - StartPlaying - 音声が再生されたときに発生します。
    - StopPlaying - 音声が停止されたときに発生します。
    - FinishPlaying - ソースが最後まで再生されたときに発生します。
    - Loop - ソースが最後まで再生され、ループされたときに発生します。
- **Fix:** CoroutineManager プラグインが利用できなくなっていた重大な不具合を修正しました。
- **Fix(AudioPlayer):** Timeプロパティが極稀におかしな値を返す不具合を修正
- **Fix(AudioPlayer):** 稀に再生が終わらず終端で短いループが発生する不具合を修正

## Promete 1.0.1-rc.2

- Promete v1 正式リリース！
- AudioPlayerにいくつかの状態変化を起点に発生する、イベントハンドラーを追加しました。
    - StartPlaying - 音声が再生されたときに発生します。
    - StopPlaying - 音声が停止されたときに発生します。
    - FinishPlaying - ソースが最後まで再生されたときに発生します。
    - Loop - ソースが最後まで再生され、ループされたときに発生します。
- **Fix:** CoroutineManager プラグインが利用できなくなっていた重大な不具合を修正しました。

## Promete 1.0.1-rc.1

- Promete v1 正式リリース！
- AudioPlayerにいくつかの状態変化を起点に発生する、イベントハンドラーを追加しました。
    - StartPlaying - 音声が再生されたときに発生します。
    - StopPlaying - 音声が停止されたときに発生します。
    - FinishPlaying - ソースが最後まで再生されたときに発生します。
    - Loop - ソースが最後まで再生され、ループされたときに発生します。

## Promete 0.29.0

- **New Feature: フレームバッファ**
    - 子要素をフレームバッファに描画し、テクスチャとして取り出せるようになりました。
    - Prometeのノードの描画内容をそのまま `Sprite` として使えるので、様々な方法に使えそうです
    - Promete.ImGUI と組み合わせると、ImGUI ウィンドウに Promete ノードの描画ができるようになります
    - ゆくゆくは PostProcessing などに応用できるようにする予定です

## Promete 0.28.0

- **BREAKING CHANGE:** `IWIndow` インターフェイスに `TimeScale` `TotalTimeWithoutScale` プロパティを追加しました
    - `TimeScale` は、アプリケーションの時間の進み方を変更するためのプロパティです。ポーズ機能、スローモーション、早送りなどに利用できます。
    - `TotalTimeWithoutScale` は、アプリケーションの時間の進み方を変更せずに、経過した時間を取得するためのプロパティです。アプリケーションの実行時間を取得するために利用できます。

## Promete 0.27.2

- **Fix(Sprite):** ピボットを設定した状態でテクスチャを変更すると、描画位置がおかしくなる不具合を修正

## Promete 0.27.1

- **Fix(AudioPlayer):** `Play` を2回呼び出すと、やっぱり `IsPlaying == false` となる不具合が治っていなかったので、今度こそ、きっと、多分、直した（はず）

## Promete 0.27.0

- **BREAKING CHANGE**: Rect, RectIntそれぞれのRight, Bottomプロパティの挙動が変わりました。
    - 元々、座標にサイズを加算した値を返していましたが、これは矩形の外側を指しており、不正確でした。
    - **このバージョンから、座標にサイズを加算した値から、(1, 1)を引くようにし、内側の右と下を指すようになりました**
    - つまり、以前の挙動よりも1ピクセル左上を指すようになりました。
    - 既存のRect.Right, Rect.Bottomの挙動を維持するためには、Rect.Right + 1, Rect.Bottom + 1 としてください。
    - **また、Vector.In メソッドの判定も1px変わっています。**
- **Fix(AudioPlayer):** `Play` を2回呼び出すと、`IsPlaying == false` となる不具合を修正
- **Fix(AudioPlayer):** `Pause` の後に `Stop` すると、`IsPausing == true` となる不具合を修正
- **Fix(StringExtension)**: ReplaceAt で、文字列の長さを超えるインデックスを指定したときに例外が発生する不具合を修正

## Promete 0.26.1

- **Enhance(Node/Text):** 内部的なテクスチャ生成を、レンダリングの直前に行うよう改善
- **Fix(Node/Text):** テキストを変更したときにPivotの変更が反映されない不具合を修正
- **Feat(Node):** Node.OnPreRender フック
    - ノードがレンダリングされる直前に呼び出されるイベントフックです。描画の下準備などに利用できます。

## Promete 0.26.0

**BREAKING CHANGE**: `IWindow` インターフェイスに `TopMost` プロパティを追加しました。<br/>
本リリースに更新する場合、`IWindow` インターフェイスを実装しているクラスに `TopMost` プロパティを追加する必要があります。
未対応のバックエンドは利用できません。

- **Feature(Node):** Node.Pivot
    - 移動・回転・拡大縮小操作の中心点を設定できるようになります。
- **Feature(Node):** Node.IsVisible
    - 描画の表示・非表示を切り替えることができるようになります。
- **Feature(Windowing):** TopMost プロパティを追加
    - ウィンドウを常に最前面に表示できます。
- **Enhance(Node):** `ZIndex` をSetup APIに追加
    - `node.ZIndex(0)` のように書けるようになります。
- **Fix(VorbisAudioSource):** VorbisAudioSourceのデータ読み込みを高速化
- **Fix(AudioPlayer):** Pan設定が反映されない不具合を修正
    - ただし、OpenALの仕様上、ステレオ音源のPan設定は無視されます

## Promete 0.25.2

- **Fix(AudioPlayer):** macOSで、1024回を超える音声の再生ができない問題を修正
    - この問題を解決するため、一時的にOpenAL Softを強制的に使用しています
    - OpenAL Softによる問題が他のプラットフォームで確認された場合、追加の対応を検討します
- **Fix(Font):** 描画したテキストの右1px、下1pxが見切れる不具合を修正
- **Fix(Font):** `Font.GetTextBounds()` メソッドが実際よりも小さいサイズを返す問題を修正

## Promete 0.25.1

- **Enhance:** マウスボタン系イベントで、MouseButtonTypeを取得できるように改善

## Promete 0.25.0

プラグイン取得メソッドの仕様を変更しました。
また、[シーンスタックAPI](https://github.com/prometeapp/Promete/issues/37)を実装しました。

- **BREAKING CHANGE:** `PrometeApp.GetPlugin()` メソッドをnull非許容にし、存在しないプラグインを読もうとすると例外をスローするように
- **Feat:** プラグインの取得を試みる `PrometeApp.TryGetPlugin()` メソッドを追加
- **Feat:** シーンスタックAPIを追加
- **Fix:** VorbisAudioSourceがデータを読み終わると例外をスローする不具合を修正

## Promete 0.24.3

- **Fix:** アプリケーションを終了するまで `VorbisAudioSource` がファイルを開放しない不具合を修正

## Promete 0.24.2

- **Fix:** macOSのHiDPI環境で描画が小さくなる不具合を修正
- **Fix:** macOSのHiDPI環境で画面サイズを切り替えるとおかしくなる不具合を修正

## Promete 0.24.1

- **Fix:** 一部のVorbis音源が正常に読み込まれず、最後まで再生しようとしたときに内部で例外が発生する不具合を修正

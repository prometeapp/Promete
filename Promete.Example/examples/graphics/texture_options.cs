using System.Collections;
using System.Diagnostics;
using Promete.Assets;
using Promete.Coroutines;
using Promete.Example.Kernel;
using Promete.Graphics;
using Promete.Input;
using Promete.Nodes;

namespace Promete.Example.examples.graphics;

[Demo("/graphics/texture_options.demo", "TextureOptions と非同期読み込みの例")]
public class Texture_options(
    ConsoleLayer console,
    Keyboard keyboard,
    CoroutineManager coroutine,
    AssetManager assets
) : Scene
{
    private const int AsyncLoadCount = 64;
    private const string AsyncLoadPath = "assets/ichigo.png";

    private readonly List<Node> _asyncNodes = [];

    /// <summary>
    /// ストリームから読み込んだテクスチャ。追加と破棄はメインスレッドからだけ行うので、通常の List のまま使う。
    /// </summary>
    private readonly List<Texture2D> _streamTextures = [];

    private readonly CancellationTokenSource _destroyCts = new();

    /// <summary>
    /// 読み込み中のテクスチャのタスク (1 件ずつ)。結果の所有者 (コルーチンか OnDestroy) が決まるまで保持する。メインスレッドからだけ触る。
    /// </summary>
    private Task<Texture2D>[]? _pendingTextures;

    private Sprite _spinner = null!;
    private Text _status = null!;
    private Text _sheetStatus = null!;
    private int _frame;
    private bool _loading;
    private bool _destroyed;

    public override void OnStart()
    {
        console.Print("TextureOptions / Async Load");
        console.Print("[SPACE] Load asynchronously");
        console.Print("[ESC] Return");

        BuildFilterRow();
        BuildAddressRow();
        BuildAsyncRow();
    }

    public override void OnUpdate()
    {
        _frame++;
        _spinner.Angle += (180 * Time.DeltaTime).Degrees;

        if (keyboard.Space.IsKeyDown && !_loading)
            coroutine.Start(LoadAsync());

        if (keyboard.Escape.IsKeyUp)
            App.LoadScene<MainScene>();
    }

    public override void OnDestroy()
    {
        _destroyed = true;
        _destroyCts.Cancel();
        ClearAsyncNodes();
        ReleasePendingTextures();
        _destroyCts.Dispose();
    }

    /// <summary>
    /// テクスチャを破棄する。メインスレッドから呼ぶこと。
    /// </summary>
    private static void DisposeTextures(IEnumerable<Texture2D> textures)
    {
        foreach (var texture in textures)
            texture.Dispose();
    }

    private void BuildFilterRow()
    {
        var nearest = assets.LoadTexture(
            AsyncLoadPath,
            new TextureOptions(TextureFilterMode.Nearest),
            AssetScope.Scene
        );
        var linear = assets.LoadTexture(
            AsyncLoadPath,
            new TextureOptions(TextureFilterMode.Linear),
            AssetScope.Scene
        );

        Root.AddRange(
            new Text("Filter: Nearest").Location(16, 64),
            new Sprite(nearest).Location(16, 88).Scale(6, 6),
            new Text("Filter: Linear").Location(144, 64),
            new Sprite(linear).Location(144, 88).Scale(6, 6)
        );
    }

    /// <summary>
    /// UV を 0～3 に広げた「見かけ上のテクスチャ」を作り、アドレスモードの違いを確かめる。
    /// ハンドルは元のテクスチャと共有するので、解放は AssetManager (Scene スコープ) に任せる。
    /// </summary>
    private void BuildAddressRow()
    {
        var modes = new[]
        {
            TextureAddressMode.Clamp,
            TextureAddressMode.Repeat,
            TextureAddressMode.Mirror,
        };

        for (var i = 0; i < modes.Length; i++)
        {
            var source = assets.LoadTexture(
                AsyncLoadPath,
                new TextureOptions(TextureFilterMode.Nearest, modes[i]),
                AssetScope.Scene
            );

            var tiled = new Texture2D(
                source.Handle,
                (source.Size.X * 3, source.Size.Y * 3),
                _ => { },
                (0, 0),
                (3, 3)
            );

            var x = 16 + (i * 120);
            Root.AddRange(
                new Text($"Address: {modes[i]}").Location(x, 216),
                new Sprite(tiled).Location(x, 240).Scale(2, 2)
            );
        }
    }

    private void BuildAsyncRow()
    {
        var spinnerTexture = assets.LoadTexture(
            AsyncLoadPath,
            new TextureOptions(TextureFilterMode.Nearest),
            AssetScope.Scene
        );
        _spinner = new Sprite(spinnerTexture).Location(40, 400).Pivot(0.5f, 0.5f).Scale(2, 2);
        _status = new Text("[SPACE] to load").Location(80, 384);
        _sheetStatus = new Text(string.Empty).Location(80, 408);
        Root.AddRange(_spinner, _status, _sheetStatus);
    }

    /// <summary>
    /// 同じ画像を 64 回、ストリームから非同期に読み込む。スプライトシートは AssetManager で非同期に読み込む。
    /// 読み込み中も、スピナーが回り続けることを確認できる。
    /// </summary>
    /// <remarks>
    /// ストリームの読み込み (デコード) はスレッドプールで走るが、テクスチャの一覧への追加と破棄はメインスレッドで行う。
    /// コルーチンは <see cref="CoroutineManager"/> が <c>App.Update</c> で回すので、ここから再開した後の処理はメインスレッドで動く。
    /// 64 個は個別のタスクとして保持する。1 件が失敗・キャンセルされても、他のタスクの結果は失われない。
    /// 読み込み中にシーンを抜けた場合は、<see cref="OnDestroy"/> が各タスクに継続を付けて引き受ける。
    /// 完了したものはメインスレッドで破棄され、キャンセル・失敗したものはテクスチャを持たないので何もしない。
    /// ストリームの読み込みは AssetManager のキャッシュを通さず、毎回デコードします。
    /// そのため 64 回ぶんのデコードが実際に走り、読み込み中の時間が見えます。
    /// 同期の読み込み (BuildFilterRow) は AssetManager のキャッシュを使うので、こちらとは別に 1 回だけデコードされます。
    /// </remarks>
    private IEnumerator LoadAsync()
    {
        _loading = true;
        ClearAsyncNodes();
        _status.Content = "Loading...";
        _sheetStatus.Content = string.Empty;

        var startFrame = _frame;
        var stopwatch = Stopwatch.StartNew();

        var textureTasks = Enumerable
            .Range(0, AsyncLoadCount)
            .Select(_ => DecodeFromStreamAsync())
            .ToArray();
        _pendingTextures = textureTasks;
        var sheetTask = assets.LoadSpriteSheetAsync(
            "assets/icons.png",
            3,
            1,
            (32, 32),
            AssetScope.Scene
        );

        // WhenAll は全件が終わるまで待つ。WaitForTask はキャンセル・失敗でも待ち終わるので、結果は個別のタスクから取る。
        yield return new WaitForTask(Task.WhenAll(textureTasks));
        yield return new WaitForTask(sheetTask);

        if (_destroyed)
            yield break;

        _pendingTextures = null;
        stopwatch.Stop();
        var textures = textureTasks
            .Where(t => t.IsCompletedSuccessfully)
            .Select(t => t.Result)
            .ToArray();
        _streamTextures.AddRange(textures);
        var sheet = sheetTask.Result;

        for (var i = 0; i < textures.Length; i++)
        {
            var sprite = new Sprite(textures[i]).Location(
                400 + ((i % 8) * 20),
                64 + ((i / 8) * 20)
            );
            _asyncNodes.Add(sprite);
            Root.Add(sprite);
        }

        for (var i = 0; i < sheet.Length; i++)
        {
            var sprite = new Sprite(sheet[i]).Location(400 + (i * 40), 240);
            _asyncNodes.Add(sprite);
            Root.Add(sprite);
        }

        _status.Content =
            $"Loaded {textures.Length} textures: {stopwatch.ElapsedMilliseconds} ms, {_frame - startFrame} frames";
        _sheetStatus.Content =
            $"Sprite sheet: {sheet.Length} cells, IsSubTexture = {sheet[0].IsSubTexture}";
        _loading = false;
    }

    /// <summary>
    /// ストリームから画像を 1 つ読み込み、作ったテクスチャを返す。スレッドプールで実行されるため、
    /// <c>_streamTextures</c> への追加や破棄はここでは行わない (呼び出し元がメインスレッドで行う)。
    /// </summary>
    private async Task<Texture2D> DecodeFromStreamAsync()
    {
        await using var stream = assets.FileSystem.OpenRead(AsyncLoadPath);
        return await App.TextureFactory.LoadAsync(
            stream,
            new TextureOptions(TextureFilterMode.Linear),
            _destroyCts.Token
        );
    }

    /// <summary>
    /// 読み込み中のテクスチャの所有権を OnDestroy が引き受ける。各タスクに継続を付け、
    /// 成功したもの (RanToCompletion) だけ次のフレーム (メインスレッド) で破棄する。
    /// キャンセル・失敗したものはテクスチャを作っていないので何もしない。
    /// </summary>
    /// <remarks>
    /// 継続はスレッドプールで走り、破棄は <c>App.NextFrame</c> でメインスレッドに回す。
    /// コルーチンはこの後 <c>_destroyed</c> を見て <c>yield break</c> し、結果を一覧に入れない。そのため各テクスチャは 1 回だけ破棄される。
    /// </remarks>
    private void ReleasePendingTextures()
    {
        if (_pendingTextures is not { } pending)
            return;

        _pendingTextures = null;
        foreach (var task in pending)
        {
            task.ContinueWith(
                t => App.NextFrame(() => t.Result.Dispose()),
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnRanToCompletion,
                TaskScheduler.Default
            );
        }
    }

    /// <summary>
    /// 非同期の読み込みで追加したノードを外し、ストリームから作ったテクスチャを破棄する。
    /// メインスレッドからだけ呼ぶこと (コルーチンと OnDestroy)。
    /// AssetManager のテクスチャは、ここでは破棄しない (シーンのスコープで AssetManager が解放する)。
    /// </summary>
    private void ClearAsyncNodes()
    {
        foreach (var node in _asyncNodes)
            node.Destroy();
        _asyncNodes.Clear();

        DisposeTextures(_streamTextures);
        _streamTextures.Clear();
    }
}

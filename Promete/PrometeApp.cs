using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Promete.Assets.Infrastructure;
using Promete.Audio;
using Promete.Backends;
using Promete.Graphics;
using Promete.Graphics.Fonts;
using Promete.Graphics.Rendering;
using Promete.Nodes;
using Promete.Windowing;

namespace Promete;

/// <summary>
/// Promete のアプリケーションを表します。
/// </summary>
public sealed class PrometeApp : IDisposable
{
    private readonly List<IDisposable> _disposablePlugins = [];
    private readonly List<IInitializable> _initializablePlugins = [];

    private readonly Thread _mainThread;
    private readonly ConcurrentQueue<Action> _nextFrameQueue = new();
    private static PrometeApp? _current;

    private readonly List<Type> _pluginTypes;
    private readonly Stack<Scene> _sceneStack = new();
    private readonly List<ISceneLifecycleHook> _sceneLifecycleHooks = [];

    private readonly ServiceCollection _services;
    private readonly List<IUpdatable> _updatablePlugins = [];
    private BackendBase _backend = null!;

    private Scene? _currentScene;
    private Type? _initialSceneType;
    private ServiceProvider _provider = null!;
    private RenderCommandQueue? _renderCommandQueue;

    private IScreenBlitter _screenBlitter;
    private int _statusCode;

    private PrometeApp(
        ServiceCollection services,
        List<Type> pluginTypes,
        List<Assembly> sceneAssemblies
    )
    {
        _mainThread = Thread.CurrentThread;

        _services = services;
        _pluginTypes = pluginTypes;
        RegisterAllScenes(sceneAssemblies);
        services.AddSingleton(this);
        services.AddSingleton<FrameBufferManager>();
#pragma warning disable CS0618 // 型またはメンバーが旧型式です
        Window = new CompatibleWindow(this);
        services.AddSingleton(Window);
#pragma warning restore CS0618 // 型またはメンバーが旧型式です
    }

    /// <summary>
    /// ゲームが開始されたときに発生します。
    /// </summary>
    public event Action? Start;

    /// <summary>
    /// ゲームがフレームを更新するときに発生します。
    /// </summary>
    public event Action? Update;

    /// <summary>
    /// ゲームがフレームをレンダリングするときに発生します。
    /// </summary>
    public event Action? Render;

    /// <summary>
    /// ゲームが終了したときに発生します。
    /// </summary>
    public event Action? Destroy;

    /// <summary>
    /// ゲームがフレームを更新する前に発生します。
    /// </summary>
    public event Action? PreUpdate;

    /// <summary>
    /// ゲームがフレームを更新した後に発生します。
    /// </summary>
    public event Action? PostUpdate;

    /// <summary>
    /// ゲームがフレームをレンダリングする前に発生します。
    /// </summary>
    public event Action? PreRender;

    /// <summary>
    /// ゲームがフレームをレンダリングした後に発生します。
    /// </summary>
    public event Action? PostRender;

    /// <summary>
    /// シーンが変更される直前に呼び出されるイベントです。
    /// </summary>
    public event Action<SceneTransitionEventArgs>? SceneWillChange;

    /// <summary>
    /// 実行中の <see cref="PrometeApp" /> を取得します。
    /// <exception cref="InvalidOperationException">Prometeが初期化されていない。</exception>
    /// </summary>
    public static PrometeApp Current
    {
        get => _current ?? throw new InvalidOperationException("Promete is not initialized.");
        private set => _current = value;
    }

    /// <summary>
    /// 現在読み込まれているシーンのルートコンテナを取得します。
    /// </summary>
    public Container? Root => _currentScene?.Root;

    /// <summary>
    /// シーンのルートコンテナよりも背面に描画されるコンテナを取得します。
    /// このコンテナに登録されたノードは、シーンが切り替わっても破棄されません。
    /// </summary>
    public Container GlobalBackground { get; } = [];

    /// <summary>
    /// シーンのルートコンテナよりも前面に描画されるコンテナを取得します。
    /// このコンテナに登録されたノードは、シーンが切り替わっても破棄されません。
    /// </summary>
    public Container GlobalForeground { get; } = [];

    /// <summary>
    /// 現在の背景色を取得または設定します。
    /// </summary>
    public Color BackgroundColor { get; set; } = Color.Black;

    /// <summary>
    /// 実行中のPromete ウィンドウを取得します。
    /// </summary>
    [Obsolete("IWindow is obsoleted and will be removed in Promete v3.")]
    public IWindow Window { get; }

    public ITimeProvider Time { get; private set; } = null!;
    public IGameView View { get; private set; } = null!;
    public TextureFactoryBase TextureFactory { get; private set; } = null!;

    /// <summary>
    /// テキスト描画に使用されるグリフアトラスを取得します。
    /// </summary>
    public GlyphAtlas GlyphAtlas { get; private set; } = null!;

    /// <summary>
    /// フレームバッファがサポートされているかどうかを取得します。
    /// </summary>
    public bool IsFrameBufferSupported =>
        _provider.GetService<IRenderTextureProvider>() is not null;

    /// <summary>
    /// スクリーン全体に適用するポストプロセスマテリアルのリストを取得します。
    /// GL 環境では、リストの順番にエフェクトがチェーン適用されます。
    /// 各マテリアルのシェーダーは <c>uScreenTexture</c>（sampler2D, slot 0）で前パスの結果を参照できます。
    /// </summary>
    public List<Material> PostProcessMaterials { get; } = [];

    /// <summary>
    /// 実行中の <see cref="PrometeApp" /> を取得します。初期化されていない場合は <see langword="null"/> を返します。
    /// </summary>
    internal static PrometeApp? CurrentOrNull => _current;

    /// <summary>
    /// バックエンドが提供する <see cref="IFontProvider"/> を取得します。
    /// </summary>
    internal IFontProvider FontProvider { get; private set; } = null!;

    /// <summary>
    /// バックエンドが提供する <see cref="IAudioProvider"/> を取得します。
    /// </summary>
    internal IAudioProvider AudioProvider { get; private set; } = null!;

    /// <summary>
    /// 現在のシーンを取得します。シーンが無い場合は <see langword="null"/> を返します。
    /// </summary>
    /// <remarks>
    /// 遷移の途中では、<c>OnDestroy</c> を呼んだ後のシーンや、<c>OnStart</c> を呼ぶ前のシーンを返すことがあります。
    /// </remarks>
    internal Scene? CurrentScene => _currentScene;

    /// <summary>
    /// Promete アプリケーションを作成します。
    /// </summary>
    /// <returns></returns>
    public static PrometeAppBuilder Create()
    {
        return new PrometeAppBuilder();
    }

    /// <summary>
    /// アプリケーションのリソースを破棄します。
    /// </summary>
    public void Dispose()
    {
        var errors = new List<Exception>();
        try
        {
            // 1 つの破棄で例外が出ても、残りのプラグインとサービスプロバイダの破棄は続ける
            foreach (var plugin in _disposablePlugins)
                CollectErrors(errors, plugin.Dispose);
            CollectErrors(errors, _provider.Dispose);
        }
        finally
        {
            // 破棄済みのインスタンスが Current として参照され続けないようにする。
            // getter は null のとき例外を投げるため、フィールドを直接比べる
            if (_current == this)
                _current = null;
        }

        ThrowCollected(errors);
    }

    /// <summary>
    /// Promete アプリケーションを実行します。
    /// </summary>
    /// <typeparam name="TScene">実行時に呼び出されるシーン。</typeparam>
    /// <returns>終了ステータスコード。</returns>
    /// <remarks>
    /// 多くのバックエンドでは、ゲームが終了するまで制御を返しません。
    /// ただし、ゲームループを外部に委ねるバックエンド (ブラウザなど) では、ゲームの実行中にすぐ制御を返します。
    /// その場合の戻り値は、<see cref="Exit"/> に渡したステータスコードではありません。
    /// </remarks>
    public int Run<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TScene
    >()
        where TScene : Scene
    {
        _initialSceneType = typeof(TScene);
        _backend.OnStart(this);
        return _statusCode;
    }

    /// <summary>
    /// Promete アプリケーションをシーンなしで実行します。
    /// </summary>
    /// <returns>終了ステータスコード。</returns>
    public int Run()
    {
        return Run<DefaultScene>();
    }

    /// <summary>
    /// 指定したステータスコードで Promete アプリケーションを終了します。
    /// </summary>
    /// <param name="status">ステータスコード。</param>
    public void Exit(int status = 0)
    {
        _statusCode = status;
        _backend.OnExit(this);
    }

    /// <summary>
    /// 次のフレームに、指定した処理を実行するように予約します。
    /// </summary>
    /// <param name="action">次のフレームに実行する処理。</param>
    public void NextFrame(Action action)
    {
        _nextFrameQueue.Enqueue(action);
    }

    /// <summary>
    /// 指定した処理をメインスレッドで実行し、その結果を非同期に返します。
    /// 呼び出し元がメインスレッドの場合は、その場で実行します。
    /// </summary>
    /// <remarks>
    /// それ以外のスレッドからの場合は、次のフレームの開始時に実行されます。
    /// メインループが動作していない間は、完了しません。
    /// </remarks>
    /// <param name="func">メインスレッドで実行する処理。</param>
    internal Task<T> InvokeOnMainThreadAsync<T>(Func<T> func)
    {
        if (IsMainThread())
        {
            try
            {
                return Task.FromResult(func());
            }
            catch (Exception e)
            {
                return Task.FromException<T>(e);
            }
        }

        var completion = new TaskCompletionSource<T>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        NextFrame(() =>
        {
            try
            {
                completion.SetResult(func());
            }
            catch (Exception e)
            {
                completion.SetException(e);
            }
        });
        return completion.Task;
    }

    /// <summary>
    /// シーンの生成と破棄を知らせるフックを登録します。登録した順に呼ばれます。
    /// </summary>
    /// <param name="hook">登録するフック。</param>
    /// <exception cref="ArgumentNullException"><paramref name="hook"/> が <see langword="null"/> の場合。</exception>
    internal void AddSceneLifecycleHook(ISceneLifecycleHook hook)
    {
        ArgumentNullException.ThrowIfNull(hook);
        _sceneLifecycleHooks.Add(hook);
    }

    /// <summary>
    /// 指定した型のプラグインを取得します。
    /// </summary>
    /// <typeparam name="T">指定対象のプラグインを表す型。</typeparam>
    /// <returns>プラグインのインスタンス。</returns>
    /// <exception cref="ArgumentException">指定したプラグインが登録されていない。</exception>
    public T GetPlugin<T>()
        where T : class
    {
        return _provider.GetService<T>()
            ?? throw new ArgumentException($"The plugin \"{typeof(T)}\" is not registered.");
    }

    /// <summary>
    /// 指定した型のプラグインを取得します。
    /// </summary>
    /// <param name="type">指定対象のプラグインを表す型。</param>
    /// <returns>プラグインのインスタンス。</returns>
    /// <exception cref="ArgumentException">指定したプラグインが登録されていない。</exception>
    public object GetPlugin(Type type)
    {
        return TryGetPlugin(type, out var plugin)
            ? plugin
            : throw new ArgumentException($"The plugin \"{type}\" is not registered.");
    }

    /// <summary>
    /// サービスコレクションからインスタンス登録されたプラグインを探します。
    /// プロバイダ構築前でも解決できる唯一の登録形式。
    /// </summary>
    private bool TryGetRegisteredInstance<T>([NotNullWhen(true)] out T? plugin)
        where T : class
    {
        foreach (var descriptor in _services)
        {
            if (descriptor.ServiceType == typeof(T) && descriptor.ImplementationInstance is T found)
            {
                plugin = found;
                return true;
            }
        }

        plugin = null;
        return false;
    }

    /// <summary>
    /// 指定した型のプラグインを取得を試みます。
    /// </summary>
    /// <typeparam name="T">指定対象のプラグインを表す型。</typeparam>
    /// <param name="plugin">取得したプラグインのインスタンス。</param>
    /// <returns>プラグインが取得できた場合は <see langword="true" />、それ以外の場合は <see langword="false" />。</returns>
    public bool TryGetPlugin<T>([NotNullWhen(true)] out T? plugin)
        where T : class
    {
        // バックエンドの OnInitialize はサービスプロバイダ構築前に走る。その時点では
        // インスタンスとして登録されたプラグインだけを解決できる。
        if (_provider is null)
        {
            return TryGetRegisteredInstance(out plugin);
        }

        plugin = _provider.GetService<T>();
        return plugin is not null;
    }

    /// <summary>
    /// 指定した型のプラグインを取得を試みます。
    /// </summary>
    /// <param name="type">指定対象のプラグインを表す型。</param>
    /// <param name="plugin">取得したプラグインのインスタンス。</param>
    /// <returns>プラグインが取得できた場合は <see langword="true" />、それ以外の場合は <see langword="false" />。</returns>
    public bool TryGetPlugin(Type type, [NotNullWhen(true)] out object? plugin)
    {
        plugin = _provider.GetService(type);
        return plugin is not null;
    }

    /// <summary>
    /// シーンを読み込みます。現在読み込まれているシーンがある場合、そのシーンは破棄されます。
    /// </summary>
    /// <typeparam name="TScene">読み込むシーン。</typeparam>
    /// <exception cref="ArgumentException">指定したシーンが存在しない。</exception>
    public void LoadScene<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TScene
    >()
        where TScene : Scene
    {
        LoadScene(typeof(TScene));
    }

    /// <summary>
    /// シーンを読み込みます。現在読み込まれているシーンがある場合、そのシーンは破棄されます。
    /// </summary>
    /// <param name="typeScene">読み込むシーン。</param>
    /// <exception cref="ArgumentException">指定したシーンが存在しない。</exception>
    public void LoadScene(Type typeScene)
    {
        var previous = _currentScene;
        _currentScene?.OnDestroy();
        try
        {
            _currentScene = CreateScene(typeScene);
        }
        catch
        {
            // 破棄済みのシーンを現在のシーンとして残すと、次の遷移で二重に破棄してしまう
            _currentScene = null;
            ReleaseSceneQuietly(previous);
            throw;
        }

        // 新しいシーンの OnStart の後に、前のシーンを解放する
        try
        {
            SceneWillChange?.Invoke(
                new SceneTransitionEventArgs(SceneTransitionType.Load, previous, _currentScene)
            );
            _currentScene.OnStart();
        }
        catch
        {
            // 元の例外を優先し、解放の例外は捨てる
            ReleaseSceneQuietly(previous);
            throw;
        }

        ReleaseScene(previous);
    }

    /// <summary>
    /// 現在のシーンをプッシュし、新たなシーンを読み込みます。
    /// </summary>
    /// <typeparam name="TScene">読み込むシーン。</typeparam>
    public void PushScene<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TScene
    >()
    {
        PushScene(typeof(TScene));
    }

    /// <summary>
    /// 現在のシーンをプッシュし、新たなシーンを読み込みます。
    /// </summary>
    /// <param name="typeScene">読み込むシーン。</param>
    public void PushScene(Type typeScene)
    {
        var previous = _currentScene;
        if (_currentScene != null)
        {
            _sceneStack.Push(_currentScene);
            _currentScene.OnPause();
        }

        try
        {
            _currentScene = CreateScene(typeScene);
        }
        catch
        {
            // プッシュ前の状態に戻す。戻さないと、現在のシーンがスタックにも残ったままになる
            if (previous != null)
            {
                _sceneStack.Pop();
                previous.OnResume();
            }

            throw;
        }

        SceneWillChange?.Invoke(
            new SceneTransitionEventArgs(SceneTransitionType.Push, previous, _currentScene)
        );
        _currentScene.OnStart();
    }

    /// <summary>
    /// 現在のシーンを破棄し、スタックからシーンを1つポップし、復帰させます。
    /// </summary>
    /// <returns>スタックからシーンをポップできた場合は <see langword="true" />。それ以外の場合は <see langword="false" />。</returns>
    public bool PopScene()
    {
        if (_sceneStack.Count == 0)
            return false;

        var previous = _currentScene;
        _currentScene?.OnDestroy();
        _currentScene = _sceneStack.Pop();

        // 下のシーンの OnResume の後に、破棄したシーンを解放する
        try
        {
            SceneWillChange?.Invoke(
                new SceneTransitionEventArgs(SceneTransitionType.Pop, previous, _currentScene)
            );
            _currentScene.OnResume();
        }
        catch
        {
            // 元の例外を優先し、解放の例外は捨てる
            ReleaseSceneQuietly(previous);
            throw;
        }

        ReleaseScene(previous);
        return true;
    }

    /// <summary>
    /// スタックにある全てのシーンを破棄します。1 つのシーンで例外が出ても残りを処理し、最後に例外をまとめて投げます。
    /// </summary>
    public void ClearSceneStack()
    {
        List<Exception> errors = [];
        while (_sceneStack.TryPop(out var scene))
        {
            CollectErrors(errors, scene.OnDestroy);
            CollectErrors(errors, () => ReleaseScene(scene));
        }

        ThrowCollected(errors);
    }

    /// <summary>
    /// 指定した <see cref="Node" /> のレンダリングコマンドをキューに収集します。
    /// </summary>
    /// <param name="node">収集対象のノード。</param>
    /// <param name="queue">コマンドの収集先キュー。</param>
    /// <param name="ctx">レンダリングコンテキスト。</param>
    public void CollectNode(Node node, RenderCommandQueue queue, RenderContext ctx)
    {
        if (!node.IsVisible || node.IsDestroyed)
            return;
        node.BeforeRender();
        node.Collect(queue, ctx);
    }

    /// <summary>
    /// 指定した <see cref="Node" /> を更新します。
    /// </summary>
    /// <param name="node">更新対象のノード。</param>
    public void UpdateNode(Node node)
    {
        node.Update();
    }

    /// <summary>
    /// このメソッドが呼び出されたスレッドがメインスレッドであるかどうかを取得します。
    /// </summary>
    /// <returns>メインスレッドの場合は <see langword="true" />、それ以外の場合は <see langword="false" />。</returns>
    public bool IsMainThread()
    {
        return Thread.CurrentThread == _mainThread;
    }

    /// <summary>
    /// このメソッドが呼び出されたスレッドがメインスレッドでない場合、<see cref="InvalidOperationException" /> をスローします。
    /// </summary>
    /// <exception cref="InvalidOperationException">メインスレッド以外から呼び出された場合。</exception>
    public void ThrowIfNotMainThread()
    {
        if (IsMainThread())
            return;
        throw new InvalidOperationException("This method must be called from the main thread.");
    }

    /// <summary>
    /// ゲームを開始します。バックエンドから、<see cref="OnUpdate"/> と <see cref="OnRender"/> より前に 1 度だけ呼び出されます。
    /// </summary>
    /// <remarks>アプリケーションから直接呼び出さないでください。</remarks>
    public void OnStart()
    {
        // プラグインのインスタンスを取得し、インターフェース実装によって分類
        foreach (
            var instance in _pluginTypes.Select(type => _provider.GetService(type)).OfType<object>()
        )
        {
            if (instance is IInitializable initializable)
                _initializablePlugins.Add(initializable);
            if (instance is IUpdatable updatable)
                _updatablePlugins.Add(updatable);
            if (instance is IDisposable disposable)
                _disposablePlugins.Add(disposable);
        }

        // レンダリングキューをキャッシュ
        _renderCommandQueue = _provider.GetService<RenderCommandQueue>();

        // プラグインの初期化
        foreach (var plugin in _initializablePlugins)
            plugin.OnStart();

        if (_initialSceneType != null)
            LoadScene(_initialSceneType);
        Start?.Invoke();
    }

    /// <summary>
    /// フレームを更新します。バックエンドから、<see cref="OnStart"/> が完了したあとにフレームごとに呼び出されます。
    /// </summary>
    /// <remarks>アプリケーションから直接呼び出さないでください。</remarks>
    public void OnUpdate()
    {
        PreUpdate?.Invoke();

        // 前のフレームでエンキューされたアクションを実行
        ProcessNextFrameQueue();

        // プラグインの更新
        foreach (var plugin in _updatablePlugins)
            plugin.OnUpdate();

        UpdateNode(GlobalBackground);
        if (Root != null)
            UpdateNode(Root);
        UpdateNode(GlobalForeground);
        _currentScene?.OnUpdate();
        Update?.Invoke();

        PostUpdate?.Invoke();
    }

    /// <summary>
    /// フレームをレンダリングします。バックエンドから、<see cref="OnStart"/> が完了したあとにフレームごとに呼び出されます。
    /// </summary>
    /// <remarks>アプリケーションから直接呼び出さないでください。</remarks>
    public void OnRender()
    {
        if (_renderCommandQueue == null)
        {
            throw new InvalidOperationException("コマンドキューが登録されていません。");
        }

        // 前フレームの描画命令はすべて処理済みのため、ここでアトラスを整理できる
        GlyphAtlas.TrimIfNeeded();

        var queue = _renderCommandQueue;
        var ctx = new RenderContext
        {
            WindowSize = View.Size,
            WindowScale = View.Scale,
            ActualWidth = View.ActualWidth,
            ActualHeight = View.ActualHeight,
        };

        using (
            _screenBlitter.ScreenRenderTexture.BeginCaptureWithStraightClearColor(BackgroundColor)
        )
        {
            queue.Clear();
            PreRender?.Invoke();
            CollectNode(GlobalBackground, queue, ctx);
            if (Root != null)
                CollectNode(Root, queue, ctx);
            CollectNode(GlobalForeground, queue, ctx);
            Render?.Invoke();

            queue.ProcessAndFlush();
        }

        _screenBlitter.BlitToScreen(PostProcessMaterials);
        PostRender?.Invoke();
    }

    /// <summary>
    /// ゲームを終了し、シーンとリソースを破棄します。バックエンドから、ゲームの終了時に呼び出されます。
    /// </summary>
    /// <remarks>アプリケーションから直接呼び出さないでください。</remarks>
    public void OnDestroy()
    {
        // 途中の例外で後続の終了処理を止めず、最後に例外をまとめて投げる
        List<Exception> errors = [];
        var current = _currentScene;
        CollectErrors(errors, () => current?.OnDestroy());
        CollectErrors(errors, () => ReleaseScene(current));
        CollectErrors(errors, ClearSceneStack);
        CollectErrors(errors, Dispose);
        CollectErrors(errors, () => Destroy?.Invoke());

        ThrowCollected(errors);
    }

    private void RegisterBackend(BackendBase backend, WindowOptions opts)
    {
        _backend = backend;
        backend.OnInitialize(this, opts);
        Time = backend.SetupTimeProvider();
        View = backend.SetupGameView();
        TextureFactory = backend.SetupTextureFactory();
        GlyphAtlas = new GlyphAtlas(TextureFactory);
        var shaderFactory = backend.SetupShaderFactory();
        var inputContext = backend.SetupInputProvider();
        var renderTextureProvider = backend.SetupRenderTextureProvider();
        _screenBlitter = backend.SetupScreenBlitter();
        FontProvider = backend.SetupFontProvider();
        AudioProvider = backend.SetupAudioProvider();

        _services.AddSingleton(Time);
        _services.AddSingleton(View);
        _services.AddSingleton(TextureFactory);
        _services.AddSingleton(GlyphAtlas);
        _services.AddSingleton(shaderFactory);
        _services.AddSingleton(inputContext);
        _services.AddSingleton(renderTextureProvider);
        _services.AddSingleton(_screenBlitter);
        _services.AddSingleton(FontProvider);
        _services.AddSingleton(AudioProvider);
        _provider = _services.BuildServiceProvider();
        Current = this;
    }

    private void ProcessNextFrameQueue()
    {
        while (!_nextFrameQueue.IsEmpty)
        {
            if (!_nextFrameQueue.TryDequeue(out var task))
                return;
            task();
        }
    }

    private void RegisterAllScenes(List<Assembly> additionalAssemblies)
    {
        // DefaultScene を明示的に登録
        _services.AddTransient<DefaultScene>();

        // エントリアセンブリに加え、UseScenesFrom で指定されたアセンブリも探索する。
        // ブラウザ (WebAssembly) などエントリアセンブリを取得できない環境では、UseScenesFrom だけを使う。
        var assemblies = new List<Assembly>();
        if (Assembly.GetEntryAssembly() is { } entryAsm)
        {
            assemblies.Add(entryAsm);
        }

        foreach (var asm in additionalAssemblies.Where(asm => !assemblies.Contains(asm)))
        {
            assemblies.Add(asm);
        }

        if (assemblies.Count == 0)
        {
            throw new InvalidOperationException(
                "There is no entry assembly. Specify the assembly containing scenes with UseScenesFrom."
            );
        }

        foreach (var asm in assemblies)
        {
            RegisterScenesIn(asm);
        }
    }

    /// <summary>
    /// 指定したアセンブリの <see cref="Scene"/> 派生クラスを DI に登録する。
    /// </summary>
    private void RegisterScenesIn(Assembly assembly)
    {
        foreach (var (type, factory) in SceneRegistry.GetScenesIn(assembly))
        {
            // ファクトリを渡すので DI 側がコンストラクタをリフレクションで探す必要がない。
            _services.AddTransient(type, factory);
        }
    }

    private Scene GetScene(Type scene)
    {
        return _provider.GetService(scene) as Scene
            ?? throw new ArgumentException($"The scene \"{scene.Name}\" is not registered.");
    }

    /// <summary>
    /// シーンを生成し、フックに生成の開始・成功・失敗を知らせます。
    /// </summary>
    /// <param name="typeScene">生成するシーンの型。</param>
    /// <returns>生成されたシーン。</returns>
    private Scene CreateScene(Type typeScene)
    {
        foreach (var hook in _sceneLifecycleHooks)
        {
            hook.OnSceneConstructing();
        }

        Scene scene;
        try
        {
            scene = GetScene(typeScene);
        }
        catch
        {
            // 元の生成の例外を優先し、フックの例外は捨てる
            InvokeHooksQuietly(hook => hook.OnSceneConstructionFailed());
            throw;
        }

        foreach (var hook in _sceneLifecycleHooks)
        {
            hook.OnSceneConstructed(scene);
        }

        return scene;
    }

    /// <summary>
    /// フックに、シーンが使われなくなったことを知らせます。<see langword="null"/> の場合は何もしません。
    /// </summary>
    /// <param name="scene">使われなくなったシーン。</param>
    private void ReleaseScene(Scene? scene)
    {
        if (scene is null)
            return;

        InvokeHooks(hook => hook.OnSceneReleased(scene));
    }

    /// <summary>
    /// 元の例外を優先する場面で、フックに解放を知らせ、フックの例外は捨てます。<see langword="null"/> の場合は何もしません。
    /// </summary>
    /// <param name="scene">使われなくなったシーン。</param>
    private void ReleaseSceneQuietly(Scene? scene)
    {
        if (scene is null)
            return;

        InvokeHooksQuietly(hook => hook.OnSceneReleased(scene));
    }

    /// <summary>
    /// 全てのフックに通知します。1 つのフックが例外を投げても残りのフックを呼び、最後に例外をまとめて投げます。
    /// </summary>
    /// <param name="call">各フックに対して行う通知。</param>
    private void InvokeHooks(Action<ISceneLifecycleHook> call)
    {
        List<Exception> errors = [];
        foreach (var hook in _sceneLifecycleHooks)
        {
            CollectErrors(errors, () => call(hook));
        }

        ThrowCollected(errors);
    }

    /// <summary>
    /// <see cref="InvokeHooks"/> を行い、そこで投げられた例外を捨てます。元の例外を優先する場面でだけ使います。
    /// </summary>
    /// <param name="call">各フックに対して行う通知。</param>
    private void InvokeHooksQuietly(Action<ISceneLifecycleHook> call)
    {
        try
        {
            InvokeHooks(call);
        }
        catch
        {
            // 呼び出し元が投げる元の例外を優先するため、ここでは何もしない
        }
    }

    /// <summary>
    /// 処理を実行し、投げられた例外を <paramref name="errors"/> に追加します。
    /// </summary>
    /// <param name="errors">集めた例外の一覧。</param>
    /// <param name="action">実行する処理。</param>
    private void CollectErrors(List<Exception> errors, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            errors.Add(ex);
        }
    }

    /// <summary>
    /// 集めた例外を投げます。1 つで <see cref="AggregateException"/> でなければそのまま、それ以外は <see cref="AggregateException"/> にまとめて平らにします。何も無ければ何もしません。
    /// </summary>
    /// <param name="errors">集めた例外の一覧。</param>
    private void ThrowCollected(List<Exception> errors)
    {
        if (errors.Count == 1 && errors[0] is not AggregateException)
            ExceptionDispatchInfo.Capture(errors[0]).Throw();
        else if (errors.Count > 0)
            throw new AggregateException(errors).Flatten();
    }

    /// <summary>
    /// シーンを使用せずにアプリケーションを実行する際に使用されるデフォルトの空のシーン。
    /// </summary>
    [IgnoredScene]
    private sealed class DefaultScene : Scene { }

    /// <summary>
    /// Promete アプリケーションを構築するためのビルダークラスです。
    /// </summary>
    public sealed class PrometeAppBuilder
    {
        private static readonly List<Type> SpecializedPluginInterfaceTypes =
        [
            typeof(IInitializable),
            typeof(IUpdatable),
            typeof(IDisposable),
        ];

        private readonly List<Type> _pluginTypes = [];
        private readonly List<Assembly> _sceneAssemblies = [];
        private readonly ServiceCollection _services;

        internal PrometeAppBuilder()
        {
            _services = [];
        }

        /// <summary>
        /// 指定したアセンブリに含まれる <see cref="Scene"/> 派生クラスを登録対象に追加します。
        ///
        /// 既定ではエントリアセンブリのシーンだけが自動登録されます。
        /// ゲームをエンジン層とコンテンツ層に分割している場合など、
        /// エントリアセンブリ以外にシーンを置いているときに使用してください。
        /// </summary>
        /// <param name="assembly">シーンを探索するアセンブリ。</param>
        /// <returns>このビルダーインスタンス。</returns>
        public PrometeAppBuilder UseScenesFrom(Assembly assembly)
        {
            ArgumentNullException.ThrowIfNull(assembly);

            // ライブラリ内の internal なシーンは、そのアセンブリに触れるまで登録されない。
            SceneRegistry.EnsureRegistered(assembly);

            if (!_sceneAssemblies.Contains(assembly))
            {
                _sceneAssemblies.Add(assembly);
            }

            return this;
        }

        /// <summary>
        /// 指定した型が属するアセンブリに含まれる <see cref="Scene"/> 派生クラスを登録対象に追加します。
        /// </summary>
        /// <typeparam name="T">登録したいアセンブリに含まれる任意の型。</typeparam>
        /// <returns>このビルダーインスタンス。</returns>
        public PrometeAppBuilder UseScenesFrom<T>() => UseScenesFrom(typeof(T).Assembly);

        /// <summary>
        /// 指定した型のプラグインを追加します。
        /// </summary>
        /// <typeparam name="T">追加するプラグインの型。</typeparam>
        /// <returns>このビルダーインスタンス。</returns>
        /// <remarks>
        /// 型引数の注釈は必須。これがないとトリマーにコンストラクタの要求が伝わらず、
        /// トリム時や NativeAOT でプラグインの生成に失敗する。
        /// </remarks>
        public PrometeAppBuilder Use<
            [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T
        >()
            where T : class
        {
            _services.AddSingleton<T>();
            CheckAndAddPluginTypes(typeof(T));
            return this;
        }

        /// <summary>
        /// 生成済みのプラグインを追加します。
        /// </summary>
        /// <typeparam name="TPlugin">プラグインとして公開する型。</typeparam>
        /// <param name="instance">登録するインスタンス。</param>
        /// <returns>このビルダーインスタンス。</returns>
        /// <remarks>
        /// インスタンス登録はサービスプロバイダ構築前でも解決できるため、バックエンドの
        /// 初期化中に参照されるプラグイン (<c>IVulkanInstanceHook</c> 等) はこの形式で
        /// 登録する必要があります。
        /// </remarks>
        public PrometeAppBuilder Use<TPlugin>(TPlugin instance)
            where TPlugin : class
        {
            ArgumentNullException.ThrowIfNull(instance);

            _services.AddSingleton(instance);
            CheckAndAddPluginTypes(instance.GetType());
            return this;
        }

        /// <summary>
        /// 指定したインターフェースと実装型のプラグインを追加します。
        /// </summary>
        /// <typeparam name="TPlugin">プラグインのインターフェース型。</typeparam>
        /// <typeparam name="TImpl">プラグインの実装型。</typeparam>
        /// <returns>このビルダーインスタンス。</returns>
        /// <remarks>
        /// <inheritdoc cref="Use{T}()" path="/remarks" />
        /// </remarks>
        public PrometeAppBuilder Use<
            TPlugin,
            [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TImpl
        >()
            where TPlugin : class
            where TImpl : class, TPlugin
        {
            _services.AddSingleton<TPlugin, TImpl>();
            CheckAndAddPluginTypes(typeof(TImpl));
            return this;
        }

        public PrometeApp Build<T>(WindowOptions? opts)
            where T : BackendBase, new()
        {
            // 描画ループはコマンドキューを前提とするため、バックエンドを問わず登録する
            _services.TryAddSingleton<RenderCommandQueue>();

            // 利用者の IAudioDecoder は Build より前に登録されるため、列挙では標準のものより先に並ぶ
            _services.AddSingleton<IAudioDecoder, WaveAudioDecoder>();
            _services.AddSingleton<IAudioDecoder, VorbisAudioDecoder>();

            // 単一の解決で使うので TryAdd にする。バックエンド (Web) が Build より前に登録した実装を上書きしないため
            _services.TryAddSingleton<IAssetManifestLoader, DesktopAssetManifestLoader>();
            var app = new PrometeApp(_services, _pluginTypes, _sceneAssemblies);
            app.RegisterBackend(new T(), opts ?? WindowOptions.Default);
            return app;
        }

        /// <summary>
        /// ファクトリを使ってプラグインを追加します。アセンブリ内部の拡張メソッドから使います。
        /// </summary>
        /// <typeparam name="T">プラグインの型。<see cref="IDisposable"/> などを実装していれば、アプリの開始・破棄の対象になります。</typeparam>
        /// <param name="factory">インスタンスを作る処理。</param>
        /// <returns>このビルダーインスタンス。</returns>
        internal PrometeAppBuilder UseFactory<T>(Func<IServiceProvider, T> factory)
            where T : class
        {
            ArgumentNullException.ThrowIfNull(factory);

            _services.AddSingleton(factory);
            CheckAndAddPluginTypes(typeof(T));
            return this;
        }

        /// <summary>
        /// 指定した型のサービスが既に登録されているかどうかを返します。
        /// </summary>
        /// <typeparam name="T">確認する型。</typeparam>
        /// <returns>登録されていれば <see langword="true"/>。</returns>
        internal bool IsRegistered<T>()
        {
            return _services.Any(descriptor => descriptor.ServiceType == typeof(T));
        }

        /// <summary>
        /// プラグインが特殊なインターフェイスを実装しているかどうかを確認し、そうであればリストに追加します。
        /// </summary>
        private void CheckAndAddPluginTypes(Type t)
        {
            if (SpecializedPluginInterfaceTypes.Any(t.IsAssignableTo))
            {
                _pluginTypes.Add(t);
            }
        }
    }
}

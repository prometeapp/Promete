using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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
    private readonly List<IDisposable> _disposableInstances = [];
    private readonly List<IInitializable> _initializablePlugins = [];

    private readonly Thread _mainThread;
    private readonly ConcurrentQueue<Action> _nextFrameQueue = new();
    private static PrometeApp? _current;

    private readonly List<PluginRegistration> _plugins;
    private readonly Stack<Scene> _sceneStack = new();

    private readonly ServiceCollection _services;
    private readonly List<IUpdatable> _updatablePlugins = [];
    private BackendBase _backend = null!;

    private Scene? _currentScene;
    private Type? _initialSceneType;
    private ServiceProvider _provider = null!;
    private RenderCommandQueue? _renderCommandQueue;

    private IScreenBlitter _screenBlitter;
    private int _statusCode;
    private bool _isUpdating;

    private PrometeApp(
        ServiceCollection services,
        List<PluginRegistration> plugins,
        List<Assembly> sceneAssemblies
    )
    {
        _mainThread = Thread.CurrentThread;

        _services = services;
        _plugins = plugins;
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
    /// プラグインの登録の形式。
    /// </summary>
    private enum PluginRegistrationForm
    {
        /// <summary>
        /// <c>Use&lt;T&gt;()</c>
        /// </summary>
        Class,

        /// <summary>
        /// <c>Use&lt;TPlugin, TImpl&gt;()</c>
        /// </summary>
        InterfaceAndImplementation,

        /// <summary>
        /// <c>Use&lt;TPlugin&gt;(instance)</c>
        /// </summary>
        Instance,
    }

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
    /// 現在のフレームの通し番号を取得します。フレームを更新するたびに 1 増えます。
    /// </summary>
    internal long FrameIndex { get; private set; }

    /// <summary>
    /// フレームをレンダリングしている最中かどうかを取得します。
    /// </summary>
    internal bool IsRendering { get; private set; }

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
        foreach (var plugin in _disposablePlugins)
            plugin.Dispose();
        _provider.Dispose();

        // 渡されたインスタンスは、ほかのプラグインの Dispose から使われることがある
        foreach (var instance in _disposableInstances)
            instance.Dispose();

        if (Current == this)
            Current = null!;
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
    /// 登録していないクラスのインスタンスを、コンストラクタにプラグインを注入して生成します。
    /// </summary>
    /// <typeparam name="T">生成するクラス。</typeparam>
    /// <param name="args">プラグイン以外のコンストラクタ引数。</param>
    /// <returns>新しいインスタンス。</returns>
    /// <exception cref="InvalidOperationException">アプリケーションの構築が完了していない。または、必要なプラグインが登録されていない。</exception>
    public T Instantiate<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T
    >(params object[] args)
        where T : class
    {
        ThrowIfProviderNotBuilt();
        return ActivatorUtilities.CreateInstance<T>(_provider, args);
    }

    /// <summary>
    /// 登録していないクラスのインスタンスを、コンストラクタにプラグインを注入して生成します。
    /// </summary>
    /// <param name="type">生成するクラスを表す型。</param>
    /// <param name="args">プラグイン以外のコンストラクタ引数。</param>
    /// <returns>新しいインスタンス。</returns>
    /// <exception cref="InvalidOperationException">アプリケーションの構築が完了していない。または、必要なプラグインが登録されていない。</exception>
    public object Instantiate(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] Type type,
        params object[] args
    )
    {
        ThrowIfProviderNotBuilt();
        return ActivatorUtilities.CreateInstance(_provider, type, args);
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
            _currentScene = GetScene(typeScene);
        }
        catch
        {
            _currentScene = null;
            throw;
        }

        SceneWillChange?.Invoke(
            new SceneTransitionEventArgs(SceneTransitionType.Load, previous, _currentScene)
        );
        _currentScene.OnStart();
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
            _currentScene = GetScene(typeScene);
        }
        catch
        {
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
        SceneWillChange?.Invoke(
            new SceneTransitionEventArgs(SceneTransitionType.Pop, previous, _currentScene)
        );
        _currentScene.OnResume();
        return true;
    }

    /// <summary>
    /// スタックにある全てのシーンを破棄します。
    /// </summary>
    public void ClearSceneStack()
    {
        while (_sceneStack.TryPop(out var scene))
        {
            scene.OnDestroy();
        }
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
        var classified = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var (serviceType, form) in _plugins)
        {
            // 同じインスタンスが複数の型で登録されていることがある
            if (_provider.GetService(serviceType) is not { } instance || !classified.Add(instance))
                continue;

            if (instance is IInitializable initializable)
                _initializablePlugins.Add(initializable);
            if (instance is IUpdatable updatable)
                _updatablePlugins.Add(updatable);
            if (instance is not IDisposable disposable)
                continue;

            // InterfaceAndImplementation の破棄は、サービスプロバイダだけに任せる
            if (form == PluginRegistrationForm.Class)
                _disposablePlugins.Add(disposable);
            else if (form == PluginRegistrationForm.Instance)
                _disposableInstances.Add(disposable);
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
    /// <remarks>
    /// アプリケーションから直接呼び出さないでください。
    /// 更新または描画の最中に呼び出した場合は、何もしません。
    /// </remarks>
    public void OnUpdate()
    {
        // GLFW は、更新や描画の最中でも OS の再描画要求を受けて次のフレームを呼び出すことがある
        // (macOS で WindowState を変えたときなど)
        if (_isUpdating || IsRendering)
            return;

        _isUpdating = true;
        try
        {
            FrameIndex++;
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
        finally
        {
            _isUpdating = false;
        }
    }

    /// <summary>
    /// フレームをレンダリングします。バックエンドから、<see cref="OnStart"/> が完了したあとにフレームごとに呼び出されます。
    /// </summary>
    /// <remarks>
    /// アプリケーションから直接呼び出さないでください。
    /// 描画の最中に呼び出した場合は、何もしません。
    /// </remarks>
    public void OnRender()
    {
        if (_renderCommandQueue == null)
        {
            throw new InvalidOperationException("コマンドキューが登録されていません。");
        }

        if (IsRendering)
            return;

        IsRendering = true;
        try
        {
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
                _screenBlitter.ScreenRenderTexture.BeginCaptureWithStraightClearColor(
                    BackgroundColor
                )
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
        finally
        {
            IsRendering = false;
        }
    }

    /// <summary>
    /// ゲームを終了し、シーンとリソースを破棄します。バックエンドから、ゲームの終了時に呼び出されます。
    /// </summary>
    /// <remarks>アプリケーションから直接呼び出さないでください。</remarks>
    public void OnDestroy()
    {
        _currentScene?.OnDestroy();
        ClearSceneStack();

        Dispose();
        Destroy?.Invoke();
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

    private void ThrowIfProviderNotBuilt()
    {
        if (_provider is null)
        {
            throw new InvalidOperationException(
                "Instantiate cannot be called until the application has been built."
            );
        }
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
            _services.AddTransient(type, factory);
        }
    }

    private Scene GetScene(Type scene)
    {
        return _provider.GetService(scene) as Scene
            ?? throw new ArgumentException($"The scene \"{scene.Name}\" is not registered.");
    }

    /// <summary>
    /// 特別なインターフェイスを実装したプラグインの登録情報。
    /// </summary>
    /// <param name="ServiceType">DI に登録した型。</param>
    /// <param name="Form">登録の形式。</param>
    private readonly record struct PluginRegistration(
        Type ServiceType,
        PluginRegistrationForm Form
    );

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

        private readonly List<PluginRegistration> _plugins = [];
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
            CheckAndAddPlugin(typeof(T), typeof(T), PluginRegistrationForm.Class);
            return this;
        }

        /// <summary>
        /// 指定したインターフェースと実装型のプラグインを追加します。
        /// </summary>
        /// <typeparam name="TPlugin">プラグインのインターフェース型。</typeparam>
        /// <typeparam name="TImpl">プラグインの実装型。</typeparam>
        /// <returns>このビルダーインスタンス。</returns>
        /// <remarks>
        /// <inheritdoc cref="Use{T}" path="/remarks" />
        /// </remarks>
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
            CheckAndAddPlugin(typeof(TPlugin), instance.GetType(), PluginRegistrationForm.Instance);
            return this;
        }

        public PrometeAppBuilder Use<
            TPlugin,
            [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TImpl
        >()
            where TPlugin : class
            where TImpl : class, TPlugin
        {
            _services.AddSingleton<TPlugin, TImpl>();
            CheckAndAddPlugin(
                typeof(TPlugin),
                typeof(TImpl),
                PluginRegistrationForm.InterfaceAndImplementation
            );
            return this;
        }

        public PrometeApp Build<T>(WindowOptions? opts)
            where T : BackendBase, new()
        {
            _services.TryAddSingleton<RenderCommandQueue>();
            var app = new PrometeApp(_services, _plugins, _sceneAssemblies);
            app.RegisterBackend(new T(), opts ?? WindowOptions.Default);
            return app;
        }

        /// <summary>
        /// プラグインが特殊なインターフェイスを実装しているかどうかを確認し、そうであればリストに追加します。
        /// </summary>
        private void CheckAndAddPlugin(
            Type serviceType,
            Type implementationType,
            PluginRegistrationForm form
        )
        {
            // 同じ型で登録し直した場合、GetPlugin で取り出せるのは最後の登録だけになる
            var index = _plugins.FindIndex(plugin => plugin.ServiceType == serviceType);

            if (!SpecializedPluginInterfaceTypes.Any(implementationType.IsAssignableTo))
            {
                if (index >= 0)
                    _plugins.RemoveAt(index);
                return;
            }

            var registration = new PluginRegistration(serviceType, form);
            if (index >= 0)
                _plugins[index] = registration;
            else
                _plugins.Add(registration);
        }
    }
}

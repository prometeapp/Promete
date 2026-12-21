using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Promete.Graphics;
using Promete.Graphics.Imaging;
using Promete.Platforms;
using Promete.Windowing;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.Windowing;
using IWindow = Silk.NET.Windowing.IWindow;

namespace Promete.Backends.GL;

public class OpenGLDesktopGameView : IGLGameView
{
    private readonly PrometeApp _app;
    private readonly TextureFactoryBase _textureFactory;

    public OpenGLDesktopGameView(PrometeApp app, IWindow window, TextureFactoryBase textureFactory)
    {
        NativeWindow = window;
        _textureFactory = textureFactory;
        _app = app;
        NativeWindow.Load += OnLoad;
        NativeWindow.Resize += OnResize;
        NativeWindow.FileDrop += OnFileDrop;
        window.FocusChanged += v => IsFocused = v;
    }

    public event Action<FileDroppedEventArgs>? FileDropped;
    public event Action? Resize;

    public Silk.NET.OpenGL.GL GL { get; set; } = null!;

    public IWindow NativeWindow { get; }

    public VectorInt FramebufferSize =>
        new(NativeWindow.FramebufferSize.X, NativeWindow.FramebufferSize.Y);

    public VectorInt Location
    {
        get => (NativeWindow.Position.X, NativeWindow.Position.Y);
        set => NativeWindow.Position = new Vector2D<int>(value.X, value.Y);
    }

    public VectorInt Size
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            if (DisplayMode == DisplayAttachmentMode.Normal)
                UpdateWindowSize();
            else
                Resize?.Invoke();
        }
    } = (640, 480);

    public VectorInt ActualSize =>
        new VectorInt(NativeWindow.FramebufferSize.X, NativeWindow.FramebufferSize.Y) / Scale;

    public int Scale
    {
        get;
        set
        {
            if (value is not 1 and not 2 and not 4 and not 8)
                throw new ArgumentOutOfRangeException(
                    nameof(value),
                    "Scale must be 1, 2, 4, or 8."
                );
            field = value;
            if (DisplayMode == DisplayAttachmentMode.Normal)
                UpdateWindowSize();
        }
    } = 1;

    public int X
    {
        get => Location.X;
        set => Location = (value, Y);
    }

    public int Y
    {
        get => Location.Y;
        set => Location = (X, value);
    }

    public int Width
    {
        get => Size.X;
        set => Size = (value, Height);
    }

    public int Height
    {
        get => Size.Y;
        set => Size = (Width, value);
    }

    public int ActualWidth => ActualSize.X;

    public int ActualHeight => ActualSize.Y;

    public bool IsVisible
    {
        get => NativeWindow.IsVisible;
        set => NativeWindow.IsVisible = value;
    }

    public bool IsFocused { get; private set; }

    public bool IsFullScreen
    {
        get => NativeWindow.WindowState == WindowState.Fullscreen;
        set => NativeWindow.WindowState = value ? WindowState.Fullscreen : WindowState.Normal;
    }

    public bool TopMost
    {
        get => NativeWindow.TopMost;
        set => NativeWindow.TopMost = value;
    }

    public float PixelRatio =>
        NativeWindow.Size.X == 0 ? 1 : NativeWindow.FramebufferSize.X / NativeWindow.Size.X;

    public string Title
    {
        get => NativeWindow.Title;
        set
        {
            if (NativeWindow.Title == value)
                return;
            NativeWindow.Title = value;
            MacNativeHelper.SetMenuBarTitle(value);
        }
    }

    public WindowMode Mode
    {
        get =>
            NativeWindow.WindowBorder switch
            {
                WindowBorder.Fixed => WindowMode.Fixed,
                WindowBorder.Hidden => WindowMode.NoFrame,
                WindowBorder.Resizable => WindowMode.Resizable,
                _ => throw new InvalidOperationException("unexpected window state"),
            };
        set =>
            NativeWindow.WindowBorder = value switch
            {
                WindowMode.Fixed => WindowBorder.Fixed,
                WindowMode.NoFrame => WindowBorder.Hidden,
                WindowMode.Resizable => WindowBorder.Resizable,
                _ => throw new ArgumentException(null, nameof(value)),
            };
    }

    public DisplayAttachmentMode DisplayMode
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            if (value == DisplayAttachmentMode.Normal)
                UpdateWindowSize();
        }
    }

    public VectorInt WindowSize
    {
        get => (NativeWindow.Size.X, NativeWindow.Size.Y);
        set
        {
            if (DisplayMode == DisplayAttachmentMode.Normal)
                Size = value / Scale;
            else
                NativeWindow.Size = new Vector2D<int>(value.X, value.Y);
        }
    }

    public RectInt DisplayRect
    {
        get =>
            DisplayMode switch
            {
                DisplayAttachmentMode.Centered => DisplayLayout.CalculateCentered(
                    WindowSize,
                    Size,
                    isAdaptive: false
                ),
                DisplayAttachmentMode.CenteredAdaptive => DisplayLayout.CalculateCentered(
                    WindowSize,
                    Size,
                    isAdaptive: true
                ),
                DisplayAttachmentMode.Detached => field,
                _ => new RectInt(VectorInt.Zero, Size * Scale),
            };
        set;
    }

    public Texture2D TakeScreenshot()
    {
        return _textureFactory.LoadFromImage(TakeScreenshotAsImage());
    }

    public async Task SaveScreenshotAsync(string path, CancellationToken ct = default)
    {
        var img = TakeScreenshotAsImage();
        await using var stream = File.Create(path);
        PngEncoder.Encode(img, stream);
        await stream.FlushAsync(ct);
    }

    public void UpdateWindowSize()
    {
        NativeWindow.Size = new Vector2D<int>(Size.X, Size.Y) * Scale;
    }

    private RgbaImage TakeScreenshotAsImage()
    {
        if (DisplayMode == DisplayAttachmentMode.Detached)
            return ReadTexture(_app.GetPlugin<IScreenBlitter>().OutputTexture);

        return ReadPixels(ActualSize * Scale);
    }

    private RgbaImage ReadTexture(Texture2D texture)
    {
        GL.GetInteger(GLEnum.FramebufferBinding, out var previousFramebuffer);
        var framebuffer = GL.GenFramebuffer();
        GL.BindFramebuffer(GLEnum.Framebuffer, framebuffer);
        GL.FramebufferTexture2D(
            GLEnum.Framebuffer,
            GLEnum.ColorAttachment0,
            GLEnum.Texture2D,
            (uint)texture.Handle,
            0
        );

        var image = ReadPixels(texture.Size);

        GL.BindFramebuffer(GLEnum.Framebuffer, (uint)previousFramebuffer);
        GL.DeleteFramebuffer(framebuffer);
        return image;
    }

    /// <summary>
    /// 現在のフレームバッファから、左下を原点とする範囲のピクセルを読み取ります。
    /// </summary>
    private unsafe RgbaImage ReadPixels(VectorInt size)
    {
        var pixels = new byte[size.X * size.Y * 4];
        fixed (byte* buffer = pixels)
        {
            GL.ReadPixels(
                0,
                0,
                (uint)size.X,
                (uint)size.Y,
                PixelFormat.Rgba,
                PixelType.UnsignedByte,
                buffer
            );
        }

        return RgbaImage.FromBuffer(size.X, size.Y, pixels).FlipVertical();
    }

    private void OnLoad()
    {
        UpdateWindowSize();

        _app.OnStart();
    }

    private void OnResize(Vector2D<int> vec)
    {
        GL?.Viewport(NativeWindow.FramebufferSize);
        if (DisplayMode == DisplayAttachmentMode.Normal)
            Size = (VectorInt)((Vector)ActualSize / PixelRatio);
        Resize?.Invoke();
    }

    private void OnFileDrop(string[] files)
    {
        FileDropped?.Invoke(new FileDroppedEventArgs(files));
    }
}

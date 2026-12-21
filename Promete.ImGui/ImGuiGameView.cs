using System.Numerics;
using ImGuiNET;
using Promete.Windowing;
using UI = ImGuiNET.ImGui;

namespace Promete.ImGui;

/// <summary>
/// ゲーム画面を ImGui のウィンドウの中に表示するプラグインです。
/// </summary>
/// <remarks>
/// <see cref="ImGuiPlugin.Render"/> の中で、フレームごとに <see cref="Draw"/> または <see cref="DrawContent"/> を呼び出してください。
/// ゲーム画面をウィンドウに直接表示する状態に戻すには、<see cref="Detach"/> を呼び出してください。
/// </remarks>
public class ImGuiGameView(PrometeApp app, IScreenBlitter blitter)
{
    private const ImGuiButtonFlags AllMouseButtons =
        ImGuiButtonFlags.MouseButtonLeft
        | ImGuiButtonFlags.MouseButtonRight
        | ImGuiButtonFlags.MouseButtonMiddle;

    private int _lastFrame = -1;
    private bool _isHovered;
    private bool _isFocused;
    private bool _isActive;
    private VectorInt? _requestedSize;

    /// <summary>
    /// ゲーム画面の大きさの決め方を取得または設定します。
    /// </summary>
    public ImGuiGameViewFit Fit { get; set; }

    /// <summary>
    /// <see cref="Fit"/> が <see cref="ImGuiGameViewFit.MatchRegion"/> のときの拡大率を取得または設定します。
    /// </summary>
    public int Scale { get; set; } = 1;

    /// <summary>
    /// ゲーム画面を ImGui の中に表示しているかどうかを取得します。
    /// </summary>
    public bool IsAttached => app.View.DisplayMode == DisplayAttachmentMode.Detached;

    /// <summary>
    /// マウスカーソルがゲーム画面の上にあるかどうかを取得します。
    /// ほかの ImGui のウィンドウに隠れている部分では <see langword="false"/> になります。
    /// </summary>
    public bool IsHovered => _isHovered && IsDrawn;

    /// <summary>
    /// ゲーム画面のウィンドウがフォーカスされているかどうかを取得します。
    /// </summary>
    public bool IsFocused => _isFocused && IsDrawn;

    /// <summary>
    /// マウスの操作をゲームが受け取るべきかどうかを取得します。
    /// ゲーム画面の上でボタンを押したときは、カーソルが画面の外に出ても、離すまで <see langword="true"/> になります。
    /// </summary>
    public bool WantsMouse => (_isHovered || _isActive) && IsDrawn;

    private bool IsDrawn => IsAttached && _lastFrame == UI.GetFrameCount();

    /// <summary>
    /// ゲーム画面を表示する ImGui のウィンドウを描画します。
    /// </summary>
    /// <param name="title">ウィンドウのタイトル。</param>
    /// <param name="flags">ウィンドウのフラグ。</param>
    public void Draw(string title, ImGuiWindowFlags flags = ImGuiWindowFlags.None)
    {
        Attach();
        UI.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        var isVisible = UI.Begin(
            title,
            flags | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse
        );
        UI.PopStyleVar();
        if (isVisible)
            DrawContent();
        UI.End();
    }

    /// <summary>
    /// 描画中の ImGui のウィンドウの残りの領域に、ゲーム画面を描画します。
    /// </summary>
    public void DrawContent()
    {
        Attach();

        var origin = UI.GetCursorScreenPos();
        var region = VectorInt.From(UI.GetContentRegionAvail());
        if (region.X <= 0 || region.Y <= 0)
            return;

        var size = app.View.Size;
        int scale;
        if (Fit == ImGuiGameViewFit.MatchRegion)
        {
            scale = Math.Max(1, Scale);
            RequestSize((Math.Max(1, region.X / scale), Math.Max(1, region.Y / scale)));
        }
        else
        {
            scale = Math.Max(1, Math.Min(region.X / size.X, region.Y / size.Y));
        }

        var displaySize = size * scale;
        var location = VectorInt.From(origin);
        if (Fit == ImGuiGameViewFit.IntegerScale)
            location += (region - displaySize) / 2;

        // InvisibleButton を置かないと、ゲーム画面のドラッグで ImGui のウィンドウが動く
        UI.InvisibleButton("##promete_game_view", region.ToNumerics(), AllMouseButtons);
        var isRegionHovered = UI.IsItemHovered();
        _isActive = UI.IsItemActive();

        var min = location.ToNumerics();
        var max = (location + displaySize).ToNumerics();
        var drawList = UI.GetWindowDrawList();
        drawList.PushClipRect(origin, origin + region.ToNumerics(), true);
        drawList.AddRectFilled(origin, origin + region.ToNumerics(), 0xff000000);

        // OpenGL のテクスチャは下が原点なので、上下を反転して貼る
        drawList.AddImage(
            blitter.OutputTexture.Handle,
            min,
            max,
            new Vector2(0, 1),
            new Vector2(1, 0)
        );
        drawList.PopClipRect();

        app.View.DisplayRect = new RectInt(location, displaySize);
        _isHovered = isRegionHovered && UI.IsMouseHoveringRect(min, max);
        _isFocused = UI.IsWindowFocused();
        _lastFrame = UI.GetFrameCount();
    }

    /// <summary>
    /// ゲーム画面を、ウィンドウに直接表示する状態に戻します。
    /// </summary>
    public void Detach()
    {
        if (IsAttached)
            app.View.DisplayMode = DisplayAttachmentMode.Normal;
    }

    private void Attach()
    {
        if (IsAttached)
            return;
        app.View.DisplayMode = DisplayAttachmentMode.Detached;
        if (!IsAttached)
            throw new NotSupportedException(
                "このバックエンドは DisplayAttachmentMode.Detached に対応していません。"
            );
    }

    /// <summary>
    /// ゲーム画面の解像度を、次のフレームで変更します。
    /// </summary>
    private void RequestSize(VectorInt size)
    {
        if (app.View.Size == size || _requestedSize == size)
            return;
        _requestedSize = size;

        // 描画中にサイズを変えると、OutputTexture の内容が失われる
        app.NextFrame(() =>
        {
            _requestedSize = null;
            if (IsAttached && Fit == ImGuiGameViewFit.MatchRegion)
                app.View.Size = size;
        });
    }
}

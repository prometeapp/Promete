using System.Drawing;
using ImGuiNET;
using Promete.Example.Kernel;
using Promete.ImGui;
using Promete.Input;
using Promete.Nodes;
using Promete.Windowing;
using UI = ImGuiNET.ImGui;

namespace Promete.Example.examples.plugins;

[Demo("/plugins/imgui_game_view.demo", "ゲーム画面の表示モードと、ImGui への埋め込み")]
public class ImGuiGameViewExampleScene(
    Keyboard keyboard,
    Mouse mouse,
    ImGuiPlugin imgui,
    ImGuiGameView gameView
) : Scene
{
    private static readonly VectorInt GameSize = (320, 240);

    private Sprite _ichigo = null!;
    private Shape _cursor = null!;
    private Text _info = null!;
    private VectorInt _previousWindowSize;
    private DisplayAttachmentMode _mode = DisplayAttachmentMode.Detached;

    public override void OnStart()
    {
        View.Mode = WindowMode.Resizable;
        _previousWindowSize = View.WindowSize;
        App.BackgroundColor = Color.SteelBlue;

        _ichigo = new Sprite(App.TextureFactory.Load("./assets/ichigo.png"));
        _cursor = Shape.CreateRect((0, 0), (4, 4), Color.Red);
        _info = new Text("") { Color = Color.White };
        Root.AddRange(_info, _ichigo, _cursor);

        View.DisplayMode = _mode;
        View.WindowSize = (1100, 700);
        View.Size = GameSize;
        imgui.Render += OnRender;
    }

    public override void OnUpdate()
    {
        _cursor.Location = mouse.Position;
        _ichigo.Location = View.Size - _ichigo.Size;
        _info.Content = $"{View.Size.X}x{View.Size.Y}\n{mouse.Position}";

        if (keyboard.Escape.IsKeyUp)
            App.LoadScene<MainScene>();
    }

    public override void OnDestroy()
    {
        imgui.Render -= OnRender;
        View.DisplayMode = DisplayAttachmentMode.Normal;
        View.Size = _previousWindowSize / View.Scale;
        App.BackgroundColor = Color.Black;
        _ichigo.Texture?.Dispose();
    }

    private void OnRender()
    {
        UI.SetNextWindowPos(new(780, 20), ImGuiCond.FirstUseEver);
        UI.Begin("Display mode");
        foreach (var mode in Enum.GetValues<DisplayAttachmentMode>())
        {
            if (UI.RadioButton(mode.ToString(), _mode == mode))
                ChangeMode(mode);
        }

        var isMatching = gameView.Fit == ImGuiGameViewFit.MatchRegion;
        if (UI.Checkbox("Match region", ref isMatching))
        {
            gameView.Fit = isMatching
                ? ImGuiGameViewFit.MatchRegion
                : ImGuiGameViewFit.IntegerScale;
            View.Size = GameSize;
        }

        UI.Text($"WindowSize: {View.WindowSize}  Size: {View.Size}");
        UI.Text($"DisplayRect: {View.DisplayRect.Location} {View.DisplayRect.Size}");
        UI.Text($"Hovered: {gameView.IsHovered}  Focused: {gameView.IsFocused}");
        UI.End();

        if (View.DisplayMode == DisplayAttachmentMode.Detached)
        {
            UI.SetNextWindowPos(new(20, 20), ImGuiCond.FirstUseEver);
            UI.SetNextWindowSize(new(740, 540), ImGuiCond.FirstUseEver);
            gameView.Draw("Game");
        }
    }

    private void ChangeMode(DisplayAttachmentMode mode)
    {
        _mode = mode;
        View.DisplayMode = mode;
        if (mode != DisplayAttachmentMode.Normal)
            View.Size = GameSize;
    }
}

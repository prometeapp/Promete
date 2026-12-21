namespace Promete.Windowing;

/// <summary>
/// ゲーム画面を、ウィンドウにどのように表示するかを列挙します。
/// </summary>
public enum DisplayAttachmentMode
{
    /// <summary>
    /// ゲーム画面の大きさをウィンドウの大きさに連動させ、ウィンドウ全体に表示します。
    /// </summary>
    Normal,

    /// <summary>
    /// ゲーム画面を、ウィンドウの中央に等倍で表示します。
    /// </summary>
    Centered,

    /// <summary>
    /// ゲーム画面を、ウィンドウに収まる最大の整数倍に拡大し、中央に表示します。
    /// </summary>
    CenteredAdaptive,

    /// <summary>
    /// ゲーム画面をウィンドウに表示しません。
    /// 描画結果は <see cref="IScreenBlitter.OutputTexture"/> で取得し、プログラムから自由に使用します。
    /// </summary>
    Detached,
}

namespace Promete.ImGui;

/// <summary>
/// ImGui のウィンドウの中に、ゲーム画面をどのような大きさで表示するかを列挙します。
/// </summary>
public enum ImGuiGameViewFit
{
    /// <summary>
    /// ゲーム画面の解像度を変えず、収まる最大の整数倍に拡大して中央に表示します。
    /// </summary>
    IntegerScale,

    /// <summary>
    /// ゲーム画面の解像度を、表示領域の大きさに合わせます。
    /// </summary>
    MatchRegion,
}

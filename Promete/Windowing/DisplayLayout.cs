using System;
using System.Numerics;

namespace Promete.Windowing;

/// <summary>
/// ゲーム画面の表示先を計算します。
/// </summary>
internal static class DisplayLayout
{
    /// <summary>
    /// ゲーム画面を中央に表示するモードでの表示先を、ウィンドウ内の座標で計算します。
    /// </summary>
    public static RectInt CalculateCentered(VectorInt windowSize, VectorInt size, bool isAdaptive)
    {
        var scale = 1;
        if (isAdaptive && size is { X: > 0, Y: > 0 })
            scale = Math.Max(1, Math.Min(windowSize.X / size.X, windowSize.Y / size.Y));

        var displaySize = size * scale;
        return new RectInt((windowSize - displaySize) / 2, displaySize);
    }

    /// <summary>
    /// ウィンドウ内の座標を、ゲーム画面の座標に変換します。
    /// </summary>
    public static Vector2 WindowToScreen(Vector2 position, RectInt displayRect, VectorInt size)
    {
        var scaleX = displayRect.Width > 0 && size.X > 0 ? (float)displayRect.Width / size.X : 1;
        var scaleY = displayRect.Height > 0 && size.Y > 0 ? (float)displayRect.Height / size.Y : 1;
        return new Vector2(
            (position.X - displayRect.Left) / scaleX,
            (position.Y - displayRect.Top) / scaleY
        );
    }
}

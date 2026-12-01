using System;
using System.Drawing;
using System.IO;

namespace Promete.Graphics.Imaging;

/// <summary>
/// RGBA8888 形式でピクセルを保持する、メモリ上の画像です。
/// </summary>
/// <remarks>
/// 画像ファイル (PNG / BMP) を読み込んでピクセルを調べたり、ピクセルを書き換えて PNG として保存したりできます。
/// テクスチャとして表示したい場合は、<see cref="ToArray" /> で得たバイト列を
/// <see cref="TextureFactoryBase.Create(byte[], VectorInt)" /> に渡してください。
/// </remarks>
public sealed class RgbaImage
{
    private readonly byte[] _pixels;

    /// <summary>
    /// Initializes a new instance of the <see cref="RgbaImage"/> class.
    /// 全ピクセルが透明な画像を生成します。
    /// </summary>
    /// <param name="width">画像の幅。</param>
    /// <param name="height">画像の高さ。</param>
    /// <exception cref="ArgumentOutOfRangeException">幅または高さが 0 以下、または大きすぎる場合。</exception>
    public RgbaImage(int width, int height)
        : this(width, height, new byte[GetBufferLength(width, height)]) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="RgbaImage"/> class.
    /// RGBA8888 形式のバイト列から画像を生成します。バイト列はコピーされます。
    /// </summary>
    /// <param name="width">画像の幅。</param>
    /// <param name="height">画像の高さ。</param>
    /// <param name="rgba">左上から右下の順に並んだ RGBA8888 のピクセルデータ。長さは <c>width * height * 4</c> である必要があります。</param>
    /// <exception cref="ArgumentOutOfRangeException">幅または高さが 0 以下、または大きすぎる場合。</exception>
    /// <exception cref="ArgumentException"><paramref name="rgba" /> の長さが画像サイズと一致しない場合。</exception>
    public RgbaImage(int width, int height, ReadOnlySpan<byte> rgba)
        : this(width, height, CopyPixels(width, height, rgba)) { }

    private RgbaImage(int width, int height, byte[] pixels)
    {
        Width = width;
        Height = height;
        _pixels = pixels;
    }

    /// <summary>
    /// 画像の幅を取得します。
    /// </summary>
    public int Width { get; }

    /// <summary>
    /// 画像の高さを取得します。
    /// </summary>
    public int Height { get; }

    /// <summary>
    /// 画像のサイズを取得します。
    /// </summary>
    public VectorInt Size => (Width, Height);

    /// <summary>
    /// 左上から右下の順に並んだ RGBA8888 のピクセルデータを取得します。
    /// </summary>
    public ReadOnlySpan<byte> Pixels => _pixels;

    /// <summary>
    /// ピクセルデータを内部で共有したまま参照します。エンジン内部でコピーを避けるために使います。
    /// </summary>
    internal byte[] Buffer => _pixels;

    /// <summary>
    /// 画像ファイルを読み込みます。対応形式は PNG と BMP です。
    /// </summary>
    /// <param name="path">画像ファイルのパス。</param>
    /// <returns>読み込んだ画像。</returns>
    /// <exception cref="NotSupportedException">PNG / BMP 以外、または未対応の形式の場合。</exception>
    /// <exception cref="InvalidDataException">データが壊れている場合。</exception>
    public static RgbaImage Load(string path)
    {
        return ImageDecoder.Decode(path);
    }

    /// <summary>
    /// ストリームから画像を読み込みます。対応形式は PNG と BMP です。
    /// </summary>
    /// <param name="stream">画像データを含むストリーム。</param>
    /// <returns>読み込んだ画像。</returns>
    /// <exception cref="NotSupportedException">PNG / BMP 以外、または未対応の形式の場合。</exception>
    /// <exception cref="InvalidDataException">データが壊れている場合。</exception>
    public static RgbaImage Load(Stream stream)
    {
        return ImageDecoder.Decode(stream);
    }

    /// <summary>
    /// バイト列から画像を読み込みます。対応形式は PNG と BMP で、形式はシグネチャから判別します。
    /// </summary>
    /// <param name="data">画像ファイルの中身。</param>
    /// <returns>読み込んだ画像。</returns>
    /// <exception cref="NotSupportedException">PNG / BMP 以外、または未対応の形式の場合。</exception>
    /// <exception cref="InvalidDataException">データが壊れている場合。</exception>
    public static RgbaImage Load(byte[] data)
    {
        return ImageDecoder.Decode(data);
    }

    /// <summary>
    /// 指定した位置のピクセルの色を取得します。
    /// </summary>
    /// <returns>ピクセルの色。</returns>
    /// <exception cref="ArgumentOutOfRangeException">位置が画像の範囲外の場合。</exception>
    public Color GetPixel(int x, int y)
    {
        var i = GetIndex(x, y);
        return Color.FromArgb(_pixels[i + 3], _pixels[i], _pixels[i + 1], _pixels[i + 2]);
    }

    /// <summary>
    /// 指定した位置のピクセルの色を設定します。
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">位置が画像の範囲外の場合。</exception>
    public void SetPixel(int x, int y, Color color)
    {
        var i = GetIndex(x, y);
        _pixels[i] = color.R;
        _pixels[i + 1] = color.G;
        _pixels[i + 2] = color.B;
        _pixels[i + 3] = color.A;
    }

    /// <summary>
    /// ピクセルデータを新しい配列にコピーして返します。
    /// </summary>
    /// <returns>RGBA8888 のピクセルデータのコピー。</returns>
    public byte[] ToArray()
    {
        return Pixels.ToArray();
    }

    /// <summary>
    /// 画像を PNG 形式でファイルに保存します。既存のファイルは上書きされます。
    /// </summary>
    /// <param name="path">保存先のパス。</param>
    public void SaveAsPng(string path)
    {
        using var stream = File.Create(path);
        SaveAsPng(stream);
    }

    /// <summary>
    /// 画像を PNG 形式でストリームへ書き出します。
    /// </summary>
    /// <param name="stream">書き出し先のストリーム。</param>
    public void SaveAsPng(Stream stream)
    {
        PngEncoder.Encode(this, stream);
    }

    /// <summary>
    /// 渡した配列をコピーせずに保持する画像を生成します。デコーダなどエンジン内部で使います。
    /// </summary>
    internal static RgbaImage FromBuffer(int width, int height, byte[] pixels)
    {
        return new RgbaImage(width, height, pixels);
    }

    /// <summary>
    /// 指定した領域を切り抜いた新しい画像を生成します。
    /// </summary>
    internal RgbaImage Crop(int x, int y, int cropWidth, int cropHeight)
    {
        if (x < 0 || y < 0 || cropWidth < 0 || cropHeight < 0)
            throw new ArgumentOutOfRangeException(nameof(x));
        if (x + cropWidth > Width || y + cropHeight > Height)
            throw new ArgumentOutOfRangeException(nameof(cropWidth));

        var result = new byte[cropWidth * cropHeight * 4];
        for (var row = 0; row < cropHeight; row++)
        {
            _pixels
                .AsSpan((((y + row) * Width) + x) * 4, cropWidth * 4)
                .CopyTo(result.AsSpan(row * cropWidth * 4));
        }

        return new RgbaImage(cropWidth, cropHeight, result);
    }

    /// <summary>
    /// 上下を反転した新しい画像を生成します。
    /// </summary>
    internal RgbaImage FlipVertical()
    {
        var stride = Width * 4;
        var result = new byte[_pixels.Length];
        for (var row = 0; row < Height; row++)
        {
            _pixels
                .AsSpan(row * stride, stride)
                .CopyTo(result.AsSpan((Height - 1 - row) * stride, stride));
        }

        return new RgbaImage(Width, Height, result);
    }

    private static int GetBufferLength(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var length = (long)width * height * 4;
        if (length > Array.MaxLength)
            throw new ArgumentOutOfRangeException(nameof(width), "画像サイズが大きすぎます。");
        return (int)length;
    }

    private static byte[] CopyPixels(int width, int height, ReadOnlySpan<byte> rgba)
    {
        var length = GetBufferLength(width, height);
        if (rgba.Length != length)
        {
            throw new ArgumentException(
                $"ピクセルデータの長さは {length} バイト (幅 × 高さ × 4) である必要があります。",
                nameof(rgba)
            );
        }

        return rgba.ToArray();
    }

    private int GetIndex(int x, int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(x, Width);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Height);
        return ((y * Width) + x) * 4;
    }
}

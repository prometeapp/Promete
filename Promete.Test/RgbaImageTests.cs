using System.Drawing;
using FluentAssertions;
using Promete.Graphics.Imaging;

namespace Promete.Test;

public class RgbaImageTests
{
    [Fact]
    public void サイズだけを指定すると透明な画像になる()
    {
        var image = new RgbaImage(2, 3);

        image.Size.Should().Be(new VectorInt(2, 3));
        image.ToArray().Should().HaveCount(2 * 3 * 4).And.OnlyContain(b => b == 0);
    }

    [Fact]
    public void バイト列から生成するとコピーして保持する()
    {
        byte[] rgba = [1, 2, 3, 4];

        var image = new RgbaImage(1, 1, rgba);
        rgba[0] = 99;

        image.GetPixel(0, 0).Should().Be(Color.FromArgb(4, 1, 2, 3));
    }

    [Fact]
    public void バイト列の長さが合わないと例外になる()
    {
        var act = () => new RgbaImage(2, 2, new byte[15]);

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(-1, 1)]
    public void 幅や高さが0以下だと例外になる(int width, int height)
    {
        var act = () => new RgbaImage(width, height);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void SetPixelで書き込んだ色をGetPixelとPixelsで読み出せる()
    {
        var image = new RgbaImage(2, 2);

        image.SetPixel(1, 1, Color.FromArgb(40, 10, 20, 30));

        image.GetPixel(1, 1).Should().Be(Color.FromArgb(40, 10, 20, 30));
        image.Pixels[12..16].ToArray().Should().Equal(10, 20, 30, 40);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(2, 0)]
    [InlineData(0, -1)]
    [InlineData(0, 2)]
    public void 範囲外の座標を指定すると例外になる(int x, int y)
    {
        var image = new RgbaImage(2, 2);

        var get = () => image.GetPixel(x, y);
        var set = () => image.SetPixel(x, y, Color.Red);

        get.Should().Throw<ArgumentOutOfRangeException>();
        set.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void ToArrayは内部データのコピーを返す()
    {
        var image = new RgbaImage(1, 1);

        var array = image.ToArray();
        array[0] = 255;

        image.GetPixel(0, 0).R.Should().Be(0);
    }

    [Fact]
    public void PNGとして保存した画像を読み込むと元に戻る()
    {
        var image = new RgbaImage(2, 1);
        image.SetPixel(0, 0, Color.FromArgb(128, 255, 0, 0));
        image.SetPixel(1, 0, Color.FromArgb(255, 0, 0, 255));

        using var stream = new MemoryStream();
        image.SaveAsPng(stream);
        stream.Position = 0;
        var loaded = RgbaImage.Load(stream);

        loaded.Size.Should().Be(image.Size);
        loaded.ToArray().Should().Equal(image.ToArray());
    }

    [Fact]
    public void ファイルに保存して読み込める()
    {
        var path = Path.Combine(Path.GetTempPath(), $"promete-rgbaimage-{Guid.NewGuid():N}.png");
        try
        {
            var image = new RgbaImage(1, 1, [10, 20, 30, 40]);

            image.SaveAsPng(path);
            var loaded = RgbaImage.Load(path);

            loaded.GetPixel(0, 0).Should().Be(Color.FromArgb(40, 10, 20, 30));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void 未対応の形式を読み込むと例外になる()
    {
        var act = () => RgbaImage.Load(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        act.Should().Throw<NotSupportedException>();
    }
}

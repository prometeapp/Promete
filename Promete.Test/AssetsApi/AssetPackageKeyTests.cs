using FluentAssertions;
using Promete.Assets;

namespace Promete.Test.AssetsApi;

/// <summary>
/// 難読化したパッケージの鍵 (<see cref="AssetPackageKey"/>) のテスト。
/// </summary>
public sealed class AssetPackageKeyTests
{
    [Fact]
    public void Parse_LowerAndUpperCase_ShouldGiveSameBytes()
    {
        var bytes = ObfuscationTestData.KeyBytes(1);
        var lower = Convert.ToHexString(bytes).ToLowerInvariant();
        var upper = lower.ToUpperInvariant();
        var mixed = string.Concat(
            lower.Select((c, i) => i % 2 == 0 ? char.ToUpperInvariant(c) : c)
        );

        AssetPackageKey.Parse(lower).Bytes.Should().Equal(bytes);
        AssetPackageKey.Parse(upper).Bytes.Should().Equal(bytes);
        AssetPackageKey.Parse(mixed).Bytes.Should().Equal(bytes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("00")]
    [InlineData("000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1")]
    [InlineData("000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f0")]
    [InlineData("000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1g")]
    [InlineData(" 000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f")]
    [InlineData("000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f\n")]
    [InlineData("0x000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e")]
    [InlineData("00-01-02-03-04-05-06-07-08-09-0a-0b-0c-0d-0e-0f-10-11-12-13-14-15")]
    public void Parse_Invalid_ShouldThrowFormatExceptionWithoutTheText(string hex)
    {
        var act = () => AssetPackageKey.Parse(hex);

        var exception = act.Should().Throw<FormatException>().Which;
        if (hex.Trim().Length > 0)
            exception.Message.Should().NotContain(hex.Trim(), "鍵の候補をメッセージに出さない");
        AssetPackageKey.TryParse(hex, out var key).Should().BeFalse();
        key.Should().BeNull();
    }

    [Fact]
    public void Parse_Null_ShouldThrowArgumentNull()
    {
        var act = () => AssetPackageKey.Parse(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void TryParse_ValidAndNull()
    {
        AssetPackageKey.TryParse(ObfuscationTestData.KeyHex(2), out var key).Should().BeTrue();
        key!.Bytes.Should().Equal(ObfuscationTestData.KeyBytes(2));

        AssetPackageKey.TryParse(null, out var none).Should().BeFalse();
        none.Should().BeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(16)]
    [InlineData(31)]
    [InlineData(33)]
    [InlineData(64)]
    public void Constructor_WrongLength_ShouldThrowArgument(int length)
    {
        var act = () => new AssetPackageKey(new byte[length]);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Constructor_ShouldCopyBytes()
    {
        var bytes = ObfuscationTestData.KeyBytes(3);
        var key = new AssetPackageKey(bytes);

        bytes[0] ^= 0xFF;

        key.Bytes.Should().Equal(ObfuscationTestData.KeyBytes(3));
    }

    [Fact]
    public void Bytes_ShouldReturnCopy()
    {
        var key = ObfuscationTestData.Key(4);

        key.Bytes[0] ^= 0xFF;

        key.Bytes.Should().Equal(ObfuscationTestData.KeyBytes(4));
        key.Bytes.Should().HaveCount(AssetPackageKey.Size);
    }

    [Fact]
    public void ToString_ShouldNotRevealTheKey()
    {
        var key = AssetPackageKey.Parse(ObfuscationTestData.KeyHex(5));

        var text = key.ToString() ?? string.Empty;

        text.Should().NotContain(ObfuscationTestData.KeyHex(5));
        text.ToLowerInvariant().Should().NotContain(ObfuscationTestData.KeyHex(5)[..16]);
    }
}

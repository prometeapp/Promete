using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Promete.AssetPacker.Tasks;
using Promete.Test.AssetsApi;

namespace Promete.Test.AssetsBuild;

/// <summary>
/// 難読化の鍵を決める MSBuild Task (<see cref="ResolvePrometeAssetKey"/>) と、鍵の文字列・指紋 (<see cref="AssetKeyFormat"/>) の単体テスト。
/// </summary>
public sealed class ResolvePrometeAssetKeyTests : IDisposable
{
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    private string KeyFile =>
        Path.Combine(_dir.Path, "obj", "Release", "net10.0", "Game.promete-assets.key");

    [Fact]
    public void FixedKey_ShouldBeNormalizedToLowerCaseAndNotTouchKeyFile()
    {
        var hex = ObfuscationTestData.KeyHex(1);

        var (task, engine) = Run("  " + hex.ToUpperInvariant() + "\n");

        task.Result.Should().BeTrue();
        engine.Errors.Should().BeEmpty();
        task.ResolvedKey.Should().Be(hex);
        task.IsFixed.Should().BeTrue();
        task.Generated.Should().BeFalse();
        task.KeyFingerprint.Should()
            .Be(AssetKeyFormat.ComputeFingerprint(ObfuscationTestData.KeyBytes(1)));
        File.Exists(KeyFile).Should().BeFalse("固定の鍵では obj/ に鍵を書かない");
    }

    [Theory]
    [InlineData("abcd")]
    [InlineData("000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1")]
    [InlineData("000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f00")]
    [InlineData("000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1x")]
    [InlineData("0x0102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f")]
    [InlineData("my-secret-passphrase")]
    public void FixedKey_Invalid_ShouldReportPROMETE1030WithoutTheValue(string key)
    {
        var (task, engine) = Run(key);

        task.Result.Should().BeFalse();
        engine.ErrorCodes.Should().Equal("PROMETE1030");
        engine.Errors[0].Message.Should().NotContain(key, "鍵の値をログに出さない");
        engine.Errors[0].Message.Should().Contain("PrometeAssetKey");
        engine.Messages.Should().NotContain(m => m.Message != null && m.Message.Contains(key));
        task.ResolvedKey.Should().BeEmpty();
    }

    [Fact]
    public void AutoKey_FirstBuild_ShouldGenerateAndSaveKey()
    {
        var (task, engine) = Run(string.Empty);

        task.Result.Should().BeTrue();
        engine.Errors.Should().BeEmpty();
        task.IsFixed.Should().BeFalse();
        task.Generated.Should().BeTrue();
        task.ResolvedKey.Should().MatchRegex("^[0-9a-f]{64}$");
        File.ReadAllText(KeyFile)
            .Should()
            .Be(task.ResolvedKey, "obj/ には小文字の 16 進数を改行なしで書く");
        task.KeyFingerprint.Should()
            .Be(AssetKeyFormat.ComputeFingerprint(Convert.FromHexString(task.ResolvedKey)));
    }

    [Fact]
    public void AutoKey_WhitespaceOnlyFixedKey_ShouldBeTreatedAsEmpty()
    {
        var (task, _) = Run("   ");

        task.Result.Should().BeTrue();
        task.IsFixed.Should().BeFalse();
        File.Exists(KeyFile).Should().BeTrue();
    }

    [Fact]
    public void AutoKey_SecondBuild_ShouldReuseSavedKeyWithoutRewriting()
    {
        var (first, _) = Run(string.Empty);
        var writtenAt = DateTime.UtcNow.AddMinutes(-10);
        File.SetLastWriteTimeUtc(KeyFile, writtenAt);

        var (second, engine) = Run(string.Empty);

        second.Result.Should().BeTrue();
        engine.Errors.Should().BeEmpty();
        second.Generated.Should().BeFalse();
        second.ResolvedKey.Should().Be(first.ResolvedKey);
        second.KeyFingerprint.Should().Be(first.KeyFingerprint);
        File.GetLastWriteTimeUtc(KeyFile)
            .Should()
            .Be(writtenAt, "使い回すときは書き直さない (インクリメンタルビルドを崩さない)");
    }

    [Fact]
    public void AutoKey_SavedKeyWithUpperCaseAndNewline_ShouldBeReused()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(KeyFile)!);
        File.WriteAllText(
            KeyFile,
            ObfuscationTestData.KeyHex(3).ToUpperInvariant() + Environment.NewLine
        );

        var (task, _) = Run(string.Empty);

        task.Generated.Should().BeFalse();
        task.ResolvedKey.Should().Be(ObfuscationTestData.KeyHex(3));
    }

    [Fact]
    public void AutoKey_CorruptSavedKey_ShouldBeRegenerated()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(KeyFile)!);
        File.WriteAllText(KeyFile, "broken");

        var (task, engine) = Run(string.Empty);

        task.Result.Should().BeTrue();
        engine.Errors.Should().BeEmpty();
        task.Generated.Should().BeTrue();
        task.ResolvedKey.Should().MatchRegex("^[0-9a-f]{64}$");
        File.ReadAllText(KeyFile).Should().Be(task.ResolvedKey);
    }

    [Fact]
    public void AutoKey_DeletedKeyFile_ShouldBeRegeneratedWithDifferentKey()
    {
        // dotnet clean で obj/ の鍵が消えたときに相当する
        var (first, _) = Run(string.Empty);
        File.Delete(KeyFile);

        var (second, _) = Run(string.Empty);

        second.Generated.Should().BeTrue();
        second.ResolvedKey.Should().NotBe(first.ResolvedKey, "乱数で作り直す");
        second.KeyFingerprint.Should().NotBe(first.KeyFingerprint);
    }

    [Fact]
    public void AutoKey_KeyFileIsADirectory_ShouldReportPROMETE1031()
    {
        Directory.CreateDirectory(KeyFile);

        var (task, engine) = Run(string.Empty);

        task.Result.Should().BeFalse();
        engine.ErrorCodes.Should().Equal("PROMETE1031");
        engine.Errors[0].Message.Should().Contain("Game.promete-assets.key");
    }

    [Fact]
    public void Fingerprint_ShouldFollowTheDefinitionAndNotRevealTheKey()
    {
        var key = ObfuscationTestData.KeyBytes(4);
        var input = Encoding
            .ASCII.GetBytes("promete-asset-key")
            .Append((byte)0)
            .Concat(key)
            .ToArray();
        var expected = Convert.ToHexString(SHA256.HashData(input)[..16]).ToLowerInvariant();

        var fingerprint = AssetKeyFormat.ComputeFingerprint(key);

        fingerprint.Should().Be(expected);
        fingerprint.Should().MatchRegex("^[0-9a-f]{32}$");
        fingerprint.Should().NotContain(ObfuscationTestData.KeyHex(4)[..16]);
        AssetKeyFormat
            .ComputeFingerprint(ObfuscationTestData.KeyBytes(5))
            .Should()
            .NotBe(fingerprint);
    }

    [Fact]
    public void Format_ParseAndToHex_ShouldRoundTrip()
    {
        var hex = ObfuscationTestData.KeyHex(6);

        AssetKeyFormat
            .TryParse(" " + hex.ToUpperInvariant() + "\r\n", out var key)
            .Should()
            .BeTrue();
        key.Should().Equal(ObfuscationTestData.KeyBytes(6));
        AssetKeyFormat.ToHex(key).Should().Be(hex);

        AssetKeyFormat.TryParse(null, out var none).Should().BeFalse();
        none.Should().BeEmpty();
        AssetKeyFormat.TryParse(hex[..63], out _).Should().BeFalse();
        AssetKeyFormat.TryParse(hex + "0", out _).Should().BeFalse();
        AssetKeyFormat.TryParse("g" + hex[1..], out _).Should().BeFalse();
        AssetKeyFormat
            .TryParse(hex[..32] + " " + hex[32..], out _)
            .Should()
            .BeFalse("途中の空白は許さない");
    }

    [Fact]
    public void Format_ToHexAndFingerprint_WrongLength_ShouldThrow()
    {
        var toHex = () => AssetKeyFormat.ToHex(new byte[31]);
        toHex.Should().Throw<ArgumentException>();
        var fingerprint = () => AssetKeyFormat.ComputeFingerprint(new byte[33]);
        fingerprint.Should().Throw<ArgumentException>();
        var nullKey = () => AssetKeyFormat.ToHex(null!);
        nullKey.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Format_Generate_ShouldBeRandom32Bytes()
    {
        var keys = Enumerable.Range(0, 20).Select(_ => AssetKeyFormat.Generate()).ToArray();

        keys.Should().OnlyContain(k => k.Length == 32);
        keys.Select(Convert.ToHexString).Should().OnlyHaveUniqueItems();
    }

    private (TaskResult Task, FakeBuildEngine Engine) Run(string key)
    {
        var engine = new FakeBuildEngine();
        var task = new ResolvePrometeAssetKey
        {
            BuildEngine = engine,
            Key = key,
            KeyFile = KeyFile,
        };
        var result = task.Execute();
        return (
            new TaskResult(
                result,
                task.ResolvedKey,
                task.KeyFingerprint,
                task.IsFixed,
                task.Generated
            ),
            engine
        );
    }

    private sealed record TaskResult(
        bool Result,
        string ResolvedKey,
        string KeyFingerprint,
        bool IsFixed,
        bool Generated
    );
}

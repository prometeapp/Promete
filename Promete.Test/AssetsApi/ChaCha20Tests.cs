using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using ReaderChaCha20 = Promete.Assets.Packaging.ChaCha20;
using WriterChaCha20 = Promete.AssetPacker.Packaging.ChaCha20;

namespace Promete.Test.AssetsApi;

/// <summary>
/// 難読化に使う ChaCha20 (RFC 8439) のテスト。リーダー (Promete) とライター (Promete.AssetPacker、netstandard2.0) は
/// 同じソースをリンクしてコンパイルしているので、両方のビルドを同じテストにかける。
/// </summary>
public sealed class ChaCha20Tests
{
    private const string Rfc8439Plaintext =
        "Ladies and Gentlemen of the class of '99: If I could offer you only one tip for the future, sunscreen would be it.";

    private const string Rfc8439Ciphertext =
        "6e2e359a2568f98041ba0728dd0d6981e97e7aec1d4360c20a27afccfd9fae0b"
        + "f91b65c5524733ab8f593dabcd62b3571639d624e65152ab8f530c359f0861d8"
        + "07ca0dbf500d6a6156a38e088a22b65e52bc514d16ccf806818ce91ab7793736"
        + "5af90bbf74a35be6b40b8eedf2785e42874d";

    /// <summary>
    /// RFC 8439 の多くのテストベクタで使う鍵 (00 01 02 ... 1f)。
    /// </summary>
    private static readonly byte[] SequentialKey = Enumerable
        .Range(0, 32)
        .Select(i => (byte)i)
        .ToArray();

    public static TheoryData<string> Implementations => new() { "reader", "writer" };

    [Theory]
    [MemberData(nameof(Implementations))]
    public void Rfc8439_2_3_2_BlockFunction(string implementation)
    {
        // 2.3.2: 鍵 00..1f、nonce 00:00:00:09:00:00:00:4a:00:00:00:00、カウンタ 1 のブロック (= 0 を変換した鍵ストリーム)
        var cipher = Create(implementation, SequentialKey, Hex("000000090000004a00000000"), 1);
        var block = new byte[64];

        cipher.Transform(0, block, 0, 64);

        block
            .Should()
            .Equal(
                Hex(
                    "10f1e7e4d13b5915500fdd1fa32071c4c7d1f4c733c068030422aa9ac3d46c4e"
                        + "d2826446079faa0914c2d705d98b02a2b5129cd1de164eb9cbd083e8a2503c4e"
                )
            );
    }

    [Theory]
    [MemberData(nameof(Implementations))]
    public void Rfc8439_2_4_2_Encryption(string implementation)
    {
        var nonce = Hex("000000000000004a00000000");
        var plaintext = Encoding.ASCII.GetBytes(Rfc8439Plaintext);
        var buffer = (byte[])plaintext.Clone();

        Create(implementation, SequentialKey, nonce, 1).Transform(0, buffer, 0, buffer.Length);

        buffer.Should().Equal(Hex(Rfc8439Ciphertext));

        // 同じ操作で復号できる
        Create(implementation, SequentialKey, nonce, 1).Transform(0, buffer, 0, buffer.Length);
        buffer.Should().Equal(plaintext);
    }

    [Theory]
    [MemberData(nameof(Implementations))]
    public void Rfc8439_A1_KeyStream_ZeroKeyCounter0(string implementation)
    {
        var keyStream = new byte[64];

        Create(implementation, new byte[32], new byte[12], 0).Transform(0, keyStream, 0, 64);

        keyStream
            .Should()
            .Equal(
                Hex(
                    "76b8e0ada0f13d90405d6ae55386bd28bdd219b8a08ded1aa836efcc8b770dc7"
                        + "da41597c5157488d7724e03fb8d84a376a43b8f41518a11cc387b669b2ee6586"
                )
            );
    }

    [Theory]
    [MemberData(nameof(Implementations))]
    public void Rfc8439_A1_KeyStream_ZeroKeyCounter1(string implementation)
    {
        var keyStream = new byte[64];

        Create(implementation, new byte[32], new byte[12], 1).Transform(0, keyStream, 0, 64);

        keyStream
            .Should()
            .Equal(
                Hex(
                    "9f07e7be5551387a98ba977c732d080dcb0f29a048e3656912c6533e32ee7aed"
                        + "29b721769ce64e43d57133b074d839d531ed1f28510afb45ace10a1f4b794d6f"
                )
            );
    }

    [Theory]
    [MemberData(nameof(Implementations))]
    public void Counter0AtPosition64_ShouldEqualCounter1AtPosition0(string implementation)
    {
        var key = RawPackageLayout.RandomBytes(32, 3);
        var nonce = RawPackageLayout.RandomBytes(12, 4);
        var fromCounter0 = new byte[200];
        var fromCounter1 = new byte[200];

        Create(implementation, key, nonce, 0).Transform(64, fromCounter0, 0, 200);
        Create(implementation, key, nonce, 1).Transform(0, fromCounter1, 0, 200);

        fromCounter0.Should().Equal(fromCounter1);
    }

    [Theory]
    [MemberData(nameof(Implementations))]
    public void TransformTwice_ShouldRestoreOriginal(string implementation)
    {
        var original = RawPackageLayout.RandomBytes(1000, 5);
        var buffer = (byte[])original.Clone();
        var cipher = Create(implementation, SequentialKey, new byte[12], 0);

        cipher.Transform(0, buffer, 0, buffer.Length);
        buffer.Should().NotEqual(original);
        cipher.Transform(0, buffer, 0, buffer.Length);

        buffer.Should().Equal(original);
    }

    [Theory]
    [MemberData(nameof(Implementations))]
    public void Transform_AnyPositionAndLength_ShouldMatchSliceOfWholeStream(string implementation)
    {
        var key = RawPackageLayout.RandomBytes(32, 6);
        var nonce = RawPackageLayout.RandomBytes(12, 7);
        var whole = new byte[1200];
        Create(implementation, key, nonce, 0).Transform(0, whole, 0, whole.Length);

        // ブロックの境界 (64 の倍数) の前後と、複数のブロックにまたがる長さ
        long[] positions = [0, 1, 31, 63, 64, 65, 127, 128, 129, 500, 1000];
        int[] counts = [0, 1, 2, 63, 64, 65, 128, 130, 199];
        foreach (var position in positions)
        {
            foreach (var count in counts)
            {
                if (position + count > whole.Length)
                    continue;

                // 毎回新しいインスタンスでも、使い回したインスタンスでも同じになること
                var fresh = new byte[count];
                Create(implementation, key, nonce, 0).Transform(position, fresh, 0, count);
                fresh
                    .Should()
                    .Equal(
                        whole.AsSpan((int)position, count).ToArray(),
                        $"位置 {position}、長さ {count}"
                    );
            }
        }
    }

    [Theory]
    [MemberData(nameof(Implementations))]
    public void Transform_ChunksInRandomOrderOnOneInstance_ShouldMatchWholeStream(
        string implementation
    )
    {
        var key = RawPackageLayout.RandomBytes(32, 8);
        var nonce = RawPackageLayout.RandomBytes(12, 9);
        var plaintext = RawPackageLayout.RandomBytes(3000, 10);
        var expected = (byte[])plaintext.Clone();
        Create(implementation, key, nonce, 0).Transform(0, expected, 0, expected.Length);

        // 1 つのインスタンスで、前後に飛びながら変換する (内部の鍵ストリームの使い回しが位置を取り違えないこと)
        var random = new Random(11);
        var chunks = new List<(int Start, int Length)>();
        for (var start = 0; start < plaintext.Length; )
        {
            var length = Math.Min(random.Next(1, 150), plaintext.Length - start);
            chunks.Add((start, length));
            start += length;
        }

        var actual = (byte[])plaintext.Clone();
        var cipher = Create(implementation, key, nonce, 0);
        foreach (var (start, length) in chunks.OrderBy(_ => random.Next()))
            cipher.Transform(start, actual, start, length);

        actual.Should().Equal(expected);
    }

    [Theory]
    [MemberData(nameof(Implementations))]
    public void Transform_ShouldOnlyTouchTheGivenRange(string implementation)
    {
        var buffer = new byte[100];
        Array.Fill(buffer, (byte)0xAA);

        Create(implementation, SequentialKey, new byte[12], 0).Transform(0, buffer, 10, 20);

        buffer.Take(10).Should().OnlyContain(b => b == 0xAA);
        buffer.Skip(30).Should().OnlyContain(b => b == 0xAA);
        buffer.Skip(10).Take(20).Should().NotEqual(Enumerable.Repeat((byte)0xAA, 20));
    }

    [Theory]
    [MemberData(nameof(Implementations))]
    public void MaxLength_ShouldDependOnInitialCounter(string implementation)
    {
        Create(implementation, SequentialKey, new byte[12], 0)
            .MaxLength.Should()
            .Be(4294967296L * 64);
        Create(implementation, SequentialKey, new byte[12], 1)
            .MaxLength.Should()
            .Be(4294967295L * 64);
        Create(implementation, SequentialKey, new byte[12], uint.MaxValue)
            .MaxLength.Should()
            .Be(64);
    }

    [Theory]
    [MemberData(nameof(Implementations))]
    public void CounterBoundary_LastBlockShouldWork_AndBeyondShouldThrow(string implementation)
    {
        var cipher = Create(implementation, SequentialKey, new byte[12], uint.MaxValue);

        // カウンタ 0xFFFFFFFF のブロックまでは変換できる
        var last = new byte[64];
        cipher.Transform(0, last, 0, 64);

        // その次のブロック (カウンタが桁あふれする) には入れない
        var beyond = () => cipher.Transform(0, new byte[65], 0, 65);
        beyond.Should().Throw<ArgumentOutOfRangeException>();
        var after = () => cipher.Transform(64, new byte[1], 0, 1);
        after.Should().Throw<ArgumentOutOfRangeException>();
        var straddle = () => cipher.Transform(63, new byte[2], 0, 2);
        straddle.Should().Throw<ArgumentOutOfRangeException>();

        // 長さ 0 は、末尾ちょうどの位置でも何もしない
        cipher.Transform(64, [], 0, 0);

        // 同じブロックを、1 つ前のカウンタから始めたインスタンスの位置 64 で求めても同じになる
        var viaPrevious = new byte[64];
        Create(implementation, SequentialKey, new byte[12], uint.MaxValue - 1)
            .Transform(64, viaPrevious, 0, 64);
        viaPrevious.Should().Equal(last);
    }

    [Theory]
    [MemberData(nameof(Implementations))]
    public void Constructor_InvalidArguments_ShouldThrow(string implementation)
    {
        var nullKey = () => Create(implementation, null!, new byte[12], 0);
        nullKey.Should().Throw<ArgumentNullException>();
        var nullNonce = () => Create(implementation, new byte[32], null!, 0);
        nullNonce.Should().Throw<ArgumentNullException>();

        foreach (var length in new[] { 0, 16, 31, 33 })
        {
            var badKey = () => Create(implementation, new byte[length], new byte[12], 0);
            badKey.Should().Throw<ArgumentException>($"鍵の長さ {length}");
        }

        foreach (var length in new[] { 0, 8, 11, 13, 16 })
        {
            var badNonce = () => Create(implementation, new byte[32], new byte[length], 0);
            badNonce.Should().Throw<ArgumentException>($"nonce の長さ {length}");
        }
    }

    [Theory]
    [MemberData(nameof(Implementations))]
    public void Transform_InvalidArguments_ShouldThrow(string implementation)
    {
        var cipher = Create(implementation, SequentialKey, new byte[12], 0);

        var nullBuffer = () => cipher.Transform(0, null!, 0, 0);
        nullBuffer.Should().Throw<ArgumentNullException>();
        var negativePosition = () => cipher.Transform(-1, new byte[4], 0, 4);
        negativePosition.Should().Throw<ArgumentOutOfRangeException>();
        var negativeOffset = () => cipher.Transform(0, new byte[4], -1, 2);
        negativeOffset.Should().Throw<ArgumentOutOfRangeException>();
        var negativeCount = () => cipher.Transform(0, new byte[4], 0, -1);
        negativeCount.Should().Throw<ArgumentOutOfRangeException>();
        var beyondBuffer = () => cipher.Transform(0, new byte[4], 2, 3);
        beyondBuffer.Should().Throw<ArgumentException>();
    }

    [Theory]
    [MemberData(nameof(Implementations))]
    public void KeyAndNonce_ShouldBeCopied(string implementation)
    {
        var key = RawPackageLayout.RandomBytes(32, 12);
        var nonce = RawPackageLayout.RandomBytes(12, 13);
        var expected = new byte[64];
        Create(implementation, key, nonce, 0).Transform(0, expected, 0, 64);

        var cipher = Create(implementation, key, nonce, 0);
        key[0] ^= 0xFF;
        nonce[0] ^= 0xFF;
        var actual = new byte[64];
        cipher.Transform(0, actual, 0, 64);

        actual.Should().Equal(expected);
    }

    [Fact]
    public void ReaderAndWriter_ShouldProduceTheSameKeyStream()
    {
        var random = new Random(14);
        for (var i = 0; i < 50; i++)
        {
            var key = new byte[32];
            var nonce = new byte[12];
            random.NextBytes(key);
            random.NextBytes(nonce);
            var position = random.Next(0, 5000);
            var length = random.Next(0, 700);

            var fromReader = new byte[length];
            var fromWriter = new byte[length];
            new ReaderChaCha20(key, nonce).Transform(position, fromReader, 0, length);
            new WriterChaCha20(key, nonce).Transform(position, fromWriter, 0, length);

            fromWriter.Should().Equal(fromReader);
        }
    }

    [Theory]
    [MemberData(nameof(Implementations))]
    public void ShouldMatchBclChaCha20Poly1305Ciphertext(string implementation)
    {
        // BCL の ChaCha20Poly1305 は、本文をカウンタ 1 から暗号化する (RFC 8439 の 2.8)。実装の比較にだけ使う (本体は BCL に依存しない)
        if (!ChaCha20Poly1305.IsSupported)
            return;

        var random = new Random(15);
        for (var i = 0; i < 50; i++)
        {
            var key = new byte[32];
            var nonce = new byte[12];
            var plaintext = new byte[random.Next(0, 1000)];
            random.NextBytes(key);
            random.NextBytes(nonce);
            random.NextBytes(plaintext);

            var expected = new byte[plaintext.Length];
            using (var aead = new ChaCha20Poly1305(key))
                aead.Encrypt(nonce, plaintext, expected, new byte[16]);

            var actual = (byte[])plaintext.Clone();
            Create(implementation, key, nonce, 1).Transform(0, actual, 0, actual.Length);

            actual.Should().Equal(expected);
        }
    }

    private static byte[] Hex(string hex) => Convert.FromHexString(hex);

    private static Cipher Create(string implementation, byte[] key, byte[] nonce, uint counter)
    {
        if (implementation == "reader")
        {
            var reader = new ReaderChaCha20(key, nonce, counter);
            return new Cipher(reader.Transform, () => reader.MaxLength);
        }

        var writer = new WriterChaCha20(key, nonce, counter);
        return new Cipher(writer.Transform, () => writer.MaxLength);
    }

    /// <summary>
    /// リーダーとライターのどちらの実装でも同じ形で呼ぶための包み。
    /// </summary>
    private sealed record Cipher(
        Action<long, byte[], int, int> TransformAction,
        Func<long> GetMaxLength
    )
    {
        public long MaxLength => GetMaxLength();

        public void Transform(long position, byte[] buffer, int offset, int count) =>
            TransformAction(position, buffer, offset, count);
    }
}

using FluentAssertions;
using Promete.Assets.Packaging;

namespace Promete.Test.AssetsApi;

/// <summary>
/// 暗号化したバイト列を seek したまま復号して読むストリーム (<see cref="DecryptingStream"/>) のテスト。
/// </summary>
public sealed class DecryptingStreamTests
{
    private static readonly byte[] Key = ObfuscationTestData.KeyBytes(1);
    private static readonly byte[] Nonce = RawPackageLayout.RandomBytes(12, 77);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(63)]
    [InlineData(64)]
    [InlineData(65)]
    [InlineData(5000)]
    public void ReadToEnd_ShouldReturnPlaintext(int length)
    {
        var plaintext = RawPackageLayout.RandomBytes(length, 1);
        using var stream = Open(plaintext);

        stream.ReadAllBytes().Should().Equal(plaintext);
        stream.Length.Should().Be(length);
    }

    [Fact]
    public void SeekThenPartialRead_ShouldDecryptFromThatPosition()
    {
        var plaintext = RawPackageLayout.RandomBytes(1000, 2);
        using var stream = Open(plaintext);

        // ブロックの境界 (64 の倍数) の前後を含む、ばらばらの位置と長さ
        (int Position, int Count)[] reads =
        [
            (500, 10),
            (0, 1),
            (63, 2),
            (64, 64),
            (127, 3),
            (900, 100),
            (1, 200),
            (640, 1),
        ];
        foreach (var (position, count) in reads)
        {
            stream.Position = position;
            var buffer = new byte[count];
            stream.ReadExactly(buffer);
            buffer
                .Should()
                .Equal(
                    plaintext.AsSpan(position, count).ToArray(),
                    $"位置 {position}、長さ {count}"
                );
            stream.Position.Should().Be(position + count);
        }
    }

    [Fact]
    public void SmallSequentialReads_ShouldCrossBlockBoundaries()
    {
        var plaintext = RawPackageLayout.RandomBytes(500, 3);
        using var stream = Open(plaintext);
        var result = new List<byte>();
        var buffer = new byte[7];

        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            result.AddRange(buffer.Take(read));

        result.Should().Equal(plaintext);
    }

    [Fact]
    public void ReadIntoBufferOffset_ShouldWriteOnlyThatRange()
    {
        var plaintext = RawPackageLayout.RandomBytes(100, 4);
        using var stream = Open(plaintext);
        var buffer = new byte[30];
        Array.Fill(buffer, (byte)0xEE);

        stream.Position = 50;
        var read = stream.Read(buffer, 5, 20);

        read.Should().Be(20);
        buffer.Take(5).Should().OnlyContain(b => b == 0xEE);
        buffer.Skip(25).Should().OnlyContain(b => b == 0xEE);
        buffer.Skip(5).Take(20).Should().Equal(plaintext.Skip(50).Take(20));
    }

    [Fact]
    public void ReadSpanAndReadByte_ShouldDecrypt()
    {
        var plaintext = RawPackageLayout.RandomBytes(200, 5);
        using var stream = Open(plaintext);

        stream.Position = 60;
        Span<byte> span = stackalloc byte[10];
        stream.ReadExactly(span);
        span.ToArray().Should().Equal(plaintext.Skip(60).Take(10));

        stream.Position = 130;
        stream.ReadByte().Should().Be(plaintext[130]);
        stream.ReadByte().Should().Be(plaintext[131]);
    }

    [Fact]
    public void Seek_AllOrigins_ShouldMoveLikeInnerStream()
    {
        var plaintext = RawPackageLayout.RandomBytes(300, 6);
        using var stream = Open(plaintext);

        stream.Seek(100, SeekOrigin.Begin).Should().Be(100);
        stream.Seek(-36, SeekOrigin.Current).Should().Be(64);
        stream.ReadByte().Should().Be(plaintext[64]);
        stream.Seek(-1, SeekOrigin.End).Should().Be(299);
        stream.ReadByte().Should().Be(plaintext[299]);
    }

    [Fact]
    public void SeekPastEnd_ShouldReadZero()
    {
        using var stream = Open(RawPackageLayout.RandomBytes(100, 7));

        stream.Position = 150;

        stream.Read(new byte[10], 0, 10).Should().Be(0);
        stream.ReadByte().Should().Be(-1);
    }

    [Fact]
    public void Capabilities_ShouldBeReadOnlyAndSeekable()
    {
        using var stream = Open(new byte[10]);

        stream.CanRead.Should().BeTrue();
        stream.CanSeek.Should().BeTrue();
        stream.CanWrite.Should().BeFalse();
        var write = () => stream.Write(new byte[1], 0, 1);
        write.Should().Throw<NotSupportedException>();
        var setLength = () => stream.SetLength(5);
        setLength.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void Dispose_ShouldDisposeInnerAndRejectFurtherUse()
    {
        var inner = new ProbeStream(ObfuscationTestData.Transform(new byte[10], Key, Nonce));
        var stream = new DecryptingStream(inner, Key, Nonce);

        stream.Dispose();
        stream.Dispose();

        inner.DisposeCount.Should().Be(1);
        stream.CanRead.Should().BeFalse();
        stream.CanSeek.Should().BeFalse();
        var read = () => stream.Read(new byte[1], 0, 1);
        read.Should().Throw<ObjectDisposedException>();
        var seek = () => stream.Seek(0, SeekOrigin.Begin);
        seek.Should().Throw<ObjectDisposedException>();
        var length = () => stream.Length;
        length.Should().Throw<ObjectDisposedException>();
        var position = () => stream.Position;
        position.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void Constructor_InvalidArguments_ShouldThrow()
    {
        var nullInner = () => new DecryptingStream(null!, Key, Nonce);
        nullInner.Should().Throw<ArgumentNullException>();
        var nullKey = () => new DecryptingStream(new MemoryStream(), null!, Nonce);
        nullKey.Should().Throw<ArgumentNullException>();
        var nullNonce = () => new DecryptingStream(new MemoryStream(), Key, null!);
        nullNonce.Should().Throw<ArgumentNullException>();
        var shortKey = () => new DecryptingStream(new MemoryStream(), new byte[16], Nonce);
        shortKey.Should().Throw<ArgumentException>();
        var shortNonce = () => new DecryptingStream(new MemoryStream(), Key, new byte[8]);
        shortNonce.Should().Throw<ArgumentException>();
        var nonSeekable = () =>
            new DecryptingStream(new NonSeekableStream(new MemoryStream(new byte[4])), Key, Nonce);
        nonSeekable.Should().Throw<ArgumentException>();
    }

    public static TheoryData<string> ConstructionFailures =>
        new() { "null key", "null nonce", "short key", "long key", "short nonce", "long nonce" };

    [Theory]
    [MemberData(nameof(ConstructionFailures))]
    public void Constructor_Failure_ShouldNotDisposeInner(string failure)
    {
        // 構築に失敗したら、所有権は移らない (inner は呼び出し側が持ったまま。閉じない)
        var inner = new ProbeStream(new byte[16]);
        var (key, nonce) = failure switch
        {
            "null key" => ((byte[])null!, Nonce),
            "null nonce" => (Key, (byte[])null!),
            "short key" => (new byte[31], Nonce),
            "long key" => (new byte[33], Nonce),
            "short nonce" => (Key, new byte[11]),
            _ => (Key, new byte[13]),
        };

        var act = () => new DecryptingStream(inner, key, nonce);

        act.Should().Throw<ArgumentException>();
        inner.DisposeCount.Should().Be(0, $"{failure} で失敗しても inner を閉じない");
        inner.CanRead.Should().BeTrue();
    }

    [Fact]
    public void Constructor_NonSeekableInner_ShouldNotDisposeInner()
    {
        var inner = new ProbeStream(new byte[16]) { CanSeekOverride = false };

        var act = () => new DecryptingStream(inner, Key, Nonce);

        act.Should().Throw<ArgumentException>();
        inner.DisposeCount.Should().Be(0);
    }

    [Fact]
    public void Constructor_NonReadableInner_ShouldNotDisposeInner()
    {
        var inner = new UnreadableStream();

        var act = () => new DecryptingStream(inner, Key, Nonce);

        act.Should().Throw<ArgumentException>();
        inner.DisposeCount.Should().Be(0);
    }

    [Fact]
    public void Constructor_Failure_InnerShouldStayUsableByCaller()
    {
        // 呼び出し側が、失敗の後もそのまま inner を使える (閉じるのも呼び出し側)
        var inner = new ProbeStream([1, 2, 3, 4]);

        var act = () => new DecryptingStream(inner, new byte[16], Nonce);

        act.Should().Throw<ArgumentException>();
        inner.Position = 2;
        inner.ReadByte().Should().Be(3);
        inner.Dispose();
        inner.DisposeCount.Should().Be(1);
    }

    private static DecryptingStream Open(byte[] plaintext) =>
        new(new MemoryStream(ObfuscationTestData.Transform(plaintext, Key, Nonce)), Key, Nonce);

    /// <summary>
    /// 読み取りできない (書き込み専用の) ストリーム。Dispose の回数を数える。
    /// </summary>
    private sealed class UnreadableStream : Stream
    {
        private int _disposeCount;

        public int DisposeCount => _disposeCount;

        public override bool CanRead => false;

        public override bool CanSeek => true;

        public override bool CanWrite => true;

        public override long Length => 0;

        public override long Position { get; set; }

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => 0;

        public override void Flush() { }

        public override void SetLength(long value) { }

        public override void Write(byte[] buffer, int offset, int count) { }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _disposeCount++;
            base.Dispose(disposing);
        }
    }
}

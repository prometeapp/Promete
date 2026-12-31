using FluentAssertions;
using Promete.Graphics.Rendering;

namespace Promete.Test;

/// <summary>
/// <see cref="UniformWarnings"/> のテスト。
/// </summary>
public class UniformWarningsTests
{
    [Fact]
    public void 同じ警告は1度だけ出す()
    {
        var name = NewName();
        var warnings = new UniformWarnings();

        var lines = Capture(
            name,
            () =>
            {
                warnings.WarnNotFound(1, name);
                warnings.WarnNotFound(1, name);
            }
        );

        lines.Should().ContainSingle();
    }

    [Fact]
    public void 対応していない型は型の名前を出す()
    {
        var name = NewName();
        var warnings = new UniformWarnings();

        var lines = Capture(
            name,
            () =>
            {
                warnings.WarnUnsupportedType(1, name, 1.0);
                warnings.WarnUnsupportedType(1, name, 2.0);
                warnings.WarnUnsupportedType(1, name, null);
            }
        );

        lines.Should().HaveCount(2);
        lines[0].Should().Contain("System.Double");
        lines[1].Should().Contain("null");
    }

    [Fact]
    public void シェーダーごとに記録しForgetで消える()
    {
        var name = NewName();
        var warnings = new UniformWarnings();

        var lines = Capture(
            name,
            () =>
            {
                warnings.WarnNotFound(1, name);
                warnings.WarnNotFound(2, name);
                warnings.Forget(1);
                warnings.WarnNotFound(1, name);
                warnings.WarnNotFound(2, name);
            }
        );

        lines.Should().HaveCount(3);
    }

    private static string NewName() => "u" + Guid.NewGuid().ToString("N");

    private static string[] Capture(string name, Action action)
    {
        var original = Console.Error;
        var writer = new StringWriter();
        Console.SetError(TextWriter.Synchronized(writer));
        try
        {
            action();
        }
        finally
        {
            Console.SetError(original);
        }

        // 並列に動く他のテストの出力を除く
        return
        [
            .. writer
                .ToString()
                .Split(Environment.NewLine)
                .Where(x => x.Contains(name, StringComparison.Ordinal)),
        ];
    }
}

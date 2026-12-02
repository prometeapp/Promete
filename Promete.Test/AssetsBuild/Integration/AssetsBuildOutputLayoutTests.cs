// Promete.Web は browser 専用のアセンブリだが、ここではマニフェストの解析 (ブラウザに依存しない部分) だけを使う
#pragma warning disable CA1416

using FluentAssertions;
using Promete.Web.Assets;

namespace Promete.Test.AssetsBuild.Integration;

/// <summary>
/// 中間出力先 (<c>IntermediateOutputPath</c>) が絶対パスになる出力の配置でも、<c>PrometeAsset</c> を持つプロジェクトをビルドできることのテスト。
/// </summary>
/// <remarks>
/// <c>UseArtifactsOutput=true</c> (出力を <c>artifacts/</c> にまとめる) と、<c>BaseIntermediateOutputPath</c> を絶対パスにした場合を見る。
/// どちらも <c>Directory.Build.props</c> で指定する必要がある (SDK の props より前に決まっていないと効かない) ので、
/// 生成したワークスペースの <c>Directory.Build.props</c> を書き換える。
/// </remarks>
[Collection(MSBuildCollection.Name)]
[Trait("Category", MSBuildCollection.Category)]
public sealed class AssetsBuildOutputLayoutTests : IDisposable
{
    private readonly MSBuildWorkspace _ws = new();

    public void Dispose() => _ws.Dispose();

    /// <summary>
    /// 出力の配置。
    /// </summary>
    public enum Layout
    {
        /// <summary><c>UseArtifactsOutput=true</c>。bin も obj もワークスペースの <c>artifacts/</c> の下になる。</summary>
        Artifacts,

        /// <summary><c>BaseIntermediateOutputPath</c> を、プロジェクトの外の絶対パスにする。bin はプロジェクトの下のまま。</summary>
        AbsoluteIntermediate,
    }

    [Theory]
    [InlineData(Layout.Artifacts, "Folder")]
    [InlineData(Layout.Artifacts, "Package")]
    [InlineData(Layout.AbsoluteIntermediate, "Folder")]
    [InlineData(Layout.AbsoluteIntermediate, "Package")]
    public void DesktopExecutable_ShouldBuildAndReadAssets(Layout layout, string mode)
    {
        UseLayout(layout);
        _ws.Write("Game/assets/a.txt", "alpha");
        var project = _ws.CreateDesktopProject(
            "Game",
            $"<PrometeAssetMode>{mode}</PrometeAssetMode>",
            """<PrometeAsset Include="assets/**" />"""
        );

        var build = _ws.Build(project).EnsureSucceeded();

        build.HasAnyAssetsDiagnostic().Should().BeFalse(build.ToString());
        var dll = FindOutput("Game", "Game.dll");
        var expected = mode == "Folder" ? "Game.promete-assets.json" : "Game.main.prmtpak";
        File.Exists(Path.Combine(Path.GetDirectoryName(dll)!, expected)).Should().BeTrue();
        Directory
            .GetDirectories(_ws.FullPath("Game"), "*:*", SearchOption.AllDirectories)
            .Should()
            .BeEmpty("絶対パスを、プロジェクトのディレクトリの後ろにつないではいけない");
        MSBuildWorkspace
            .RunApp(dll, "entry", "assets/a.txt")
            .Lines("READ")
            .Should()
            .Equal("READ 1 alpha");
    }

    [Theory]
    [InlineData(Layout.Artifacts)]
    [InlineData(Layout.AbsoluteIntermediate)]
    public void ReferencedExecutable_ShouldPropagateAndBeReadable(Layout layout)
    {
        UseLayout(layout);
        _ws.Write("Game/assets/game.txt", "game");
        var game = _ws.CreateDesktopProject(
            "Game",
            "<PrometeAssetMode>Package</PrometeAssetMode>",
            """<PrometeAsset Include="assets/**" />"""
        );
        var host = _ws.CreateDesktopProject(
            "Host",
            items: """<ProjectReference Include="../Game/Game.csproj" />"""
        );
        _ws.Build(game).EnsureSucceeded();

        _ws.Build(host).EnsureSucceeded();

        var dll = FindOutput("Host", "Host.dll");
        File.Exists(Path.Combine(Path.GetDirectoryName(dll)!, "Game.main.prmtpak"))
            .Should()
            .BeTrue();
        MSBuildWorkspace
            .RunApp(dll, "Game", "assets/game.txt")
            .Lines("READ")
            .Should()
            .Equal("READ 1 game");
    }

    [Theory]
    [InlineData(Layout.Artifacts, "Folder")]
    [InlineData(Layout.Artifacts, "Package")]
    [InlineData(Layout.AbsoluteIntermediate, "Folder")]
    [InlineData(Layout.AbsoluteIntermediate, "Package")]
    public void Web_Publish_ShouldDeliverItsOwnAssets(Layout layout, string mode)
    {
        // Web 自身のパッケージは、プロジェクトの外 (artifacts/obj) にあっても、参照先から伝播したものとして外してはいけない
        UseLayout(layout);
        _ws.Write("Web/assets/a.txt", "a");
        var web = _ws.CreateWebProject(
            "Web",
            withPrometeWeb: true,
            $"<PrometeAssetMode>{mode}</PrometeAssetMode>",
            """<PrometeAsset Include="assets/**" />"""
        );
        var publish = _ws.FullPath("publish");

        var result = _ws.Publish(web, publish).EnsureSucceeded();

        result.HasAnyAssetsDiagnostic().Should().BeFalse(result.ToString());
        var manifest = WebAssetManifest.Parse(
            File.ReadAllBytes(Path.Combine(publish, "wwwroot", "promete-assets.json")),
            "'promete-assets.json'"
        );
        if (mode == "Folder")
        {
            manifest.Select(e => e.LogicalPath).Should().Equal("assets/a.txt");
            File.Exists(Path.Combine(publish, "wwwroot", "assets", "a.txt")).Should().BeTrue();
        }
        else
        {
            manifest.Select(e => e.Path).Should().Equal("/Web.main.prmtpak");
            File.Exists(Path.Combine(publish, "wwwroot", "Web.main.prmtpak"))
                .Should()
                .BeTrue("Web 自身のパッケージは配信されるはず");
        }
    }

    /// <summary>
    /// ワークスペースの Directory.Build.props を、指定した出力の配置にする (リポジトリの設定はそのまま取り込む)。
    /// </summary>
    private void UseLayout(Layout layout)
    {
        var property = layout switch
        {
            Layout.Artifacts => "<UseArtifactsOutput>true</UseArtifactsOutput>",
            _ =>
                "<BaseIntermediateOutputPath>$(MSBuildThisFileDirectory)absobj/$(MSBuildProjectName)/</BaseIntermediateOutputPath>",
        };
        _ws.Write(
            "Directory.Build.props",
            $"""
            <Project>
              <PropertyGroup>
                {property}
              </PropertyGroup>
              <Import Project="{MSBuildWorkspace.RepoRoot}/Directory.Build.props" />
            </Project>
            """
        );
    }

    /// <summary>
    /// プロジェクトの出力 (参照アセンブリや obj を除く) から、指定した名前のファイルを探す。
    /// </summary>
    private string FindOutput(string projectName, string fileName)
    {
        var candidates = Directory
            .GetFiles(_ws.Root, fileName, SearchOption.AllDirectories)
            .Where(f =>
            {
                var path = f.Replace('\\', '/');
                return path.Contains("/bin/")
                    && !path.Contains("/obj/")
                    && !path.Contains("/ref/")
                    && !path.Contains("/publish/")
                    && (
                        path.Contains($"/{projectName}/bin/")
                        || path.Contains($"/bin/{projectName}/")
                    );
            })
            .ToArray();
        candidates.Should().ContainSingle($"{projectName} の出力の {fileName} は 1 つのはず");
        return candidates[0];
    }
}

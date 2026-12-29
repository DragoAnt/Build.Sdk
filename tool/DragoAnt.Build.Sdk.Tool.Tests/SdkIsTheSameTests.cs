namespace DragoAnt.Build.Sdk.Tool.Tests;

/// <summary>Sdk/ is the SDK under the company's names: the same configuration gives the same files whatever company/ holds, and a build finds what is there itself.</summary>
public sealed class SdkIsTheSameTests : IDisposable
{
    readonly Scratch scratch = new();

    public void Dispose() => scratch.Dispose();

    static readonly string[] Lines = [.. TestKit.Minimal, "docs-url https://docs.northwind.example", .. TestKit.Kit.Modules.Where(m => m.Kind == "optional").Select(m => $"module {m.Name} on")];

    static string Project(string properties, string rest = "") => $"<Project>\n  <PropertyGroup>{properties}</PropertyGroup>\n{rest}</Project>\n";

    static readonly (string File, string Text)[] First =
    [
        ("init.props", Project("<ManufacturerName>Northwind</ManufacturerName><NWB_GitLabHost>git.example</NWB_GitLabHost><NWB_Ours>1</NWB_Ours>")),
        ("init.targets", "<Project>\n  <Target Name=\"Ours\">\n    <!-- NWBOWN001: never. -->\n    <Error Code=\"NWBOWN001\" Text=\"Ours. Fix: git add. Cannot be switched off.\" />\n  </Target>\n</Project>\n"),
        ("implicit-packages/ours.targets", Project("", "  <ItemGroup><PackageVersion Include=\"Ours\" Version=\"$(NWB_OursVersion)\" VersionProperty=\"NWB_OursVersion\" /></ItemGroup>\n")),
        ("init.globalconfig", "is_global = true\nglobal_level = 1\n"), ("BannedSymbols.init.txt", "T:System.Random;No\n"), ("folder-readme.md", "# Ours\n"),
        ("teams/payteam.props", "<Project />\n"), ("teams/shop/init.props", "<Project />\n"), ("teams/shop/webteam.props", "<Project />\n"), ("teams/shop/webteam.targets", "<Project />\n"),
    ];

    static readonly (string File, string Text)[] Second =
    [
        ("init.props", Project("<ManufacturerName Condition=\"'$(ManufacturerName)'==''\">Tailspin</ManufacturerName><Copyright>Tailspin</Copyright>")), ("teams/ops/night/watchteam.props", "<Project />\n"),
    ];

    string Copy(string name, params (string, string)[] company)
    {
        var c = TestKit.Company(TestKit.Config(scratch, name, Lines), company);
        var r = TestKit.DaSdk("generate", c);
        Assert.True(r.Code == 0, r.All);
        return c;
    }

    [Fact]
    public void Two_companies_and_one_without_files_have_the_same_Sdk()
    {
        var (first, second) = (Copy("first", First), Copy("second", Second));
        var company = Path.Combine(Path.GetDirectoryName(first)!, "company");
        File.Copy(Path.Combine(TestKit.Root, "tests/fixtures/Generate/icon.png"), Path.Combine(company, "package.icon.png"));
        Assert.Contains("no change in Sdk/", TestKit.DaSdk("generate", first, "--check").Output);
        // The first run writes an init.props to fill in.
        var none = Copy("none");
        Assert.Equal(TestKit.Files(TestKit.Gen(first)), TestKit.Files(TestKit.Gen(second)));
        foreach (var f in TestKit.Files(TestKit.Gen(first))) Assert.True(TestKit.Read(first, f) == TestKit.Read(second, f), f);
        Assert.Equal(TestKit.Lock(first), TestKit.Lock(second));
        Assert.Equal(TestKit.Lock(first), TestKit.Lock(none));
        File.Move(Path.Combine(company, "teams", "payteam.props"), Path.Combine(company, "teams", "shop", "payteam.props"));
        File.Delete(Path.Combine(company, "teams", "shop", "webteam.targets"));
        Assert.Contains("no change in Sdk/", TestKit.DaSdk("generate", first, "--check").Output);
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("a b (c)")]
    [InlineData("it's 100% ours")]
    public void A_build_finds_the_team_wherever_the_package_lies(string folder)
    {
        static string Trace(string at, string import = "") => Project($"<Trace>$(Trace){at};</Trace>", import.Length > 0 ? $"  <Import Project=\"{import}\" />\n" : "");
        var c = Copy(folder, ("init.props", Trace("company")), ("init.targets", Trace("company")), ("implicit-packages/b.targets", Trace("b")), ("implicit-packages/a.targets", Trace("a")),
            ("teams/init.props", Trace("teams")), ("teams/shop/init.props", Trace("shop", "../init.props")), ("teams/shop/web/pay.api.props", Trace("pay.api", "../init.props")), ("teams/shop/web/pay.api.targets", Trace("pay.api")),
            ("teams/pay.props", Trace("other")), ("teams/shop/web/pay.api.v2.props", Trace("other")));
        Assert.Equal("pay.api;shop;teams;company;pay.api;company;a;b;", ConsumerWinsTests.Evaluate(ConsumerWinsTests.Repo(c, "repo", [("NWB_Team", "Pay.API")]), null, ["Trace"])["Trace"]);
        foreach (var name in new[] { "init", "shop/web/pay.api", "api", "pay.*" })
        {
            var repo = ConsumerWinsTests.Repo(c, "none", [("NWB_Team", name)]);
            Assert.Equal("company;company;a;b;", ConsumerWinsTests.Evaluate(repo, null, ["Trace"])["Trace"]);
            Assert.Matches("error NWBTEAM001: .* loads no team of Northwind.Build.Sdk; its teams: [^.]", ConsumerWinsTests.Run(repo, null, "msbuild", "Probe.csproj", "-nologo", "-t:_NWB_CheckProject").Output);
        }
    }

    [Fact]
    public void The_next_run_removes_the_files_an_older_generator_wrote_and_names_the_import_each_team_needs()
    {
        var c = Copy("c", ("teams/payteam.props", "<Project />\n"), ("teams/shop/init.props", "<Project />\n"), ("teams/shop/webteam.props", "<Project />\n"));
        string[] old = ["Northwind.Build.Core/res/teams.props", "Northwind.Build.Core/res/teams/payteam.props", "Northwind.Build.Core/res/teams/webteam.props"];
        foreach (var f in old)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(TestKit.Gen(c), f))!);
            File.WriteAllText(Path.Combine(TestKit.Gen(c), f), "<Project />\n");
        }
        var locked = LockFile.Read(c)!;
        File.WriteAllText(LockFile.PathOf(c), new LockFile(locked.Tool, locked.Sdk, LockFile.Hashes(TestKit.Gen(c))).Text(c));
        var r = TestKit.DaSdk("generate", c);
        Assert.True(r.Code == 0, r.All);
        foreach (var f in old) Assert.Contains($"  removed  Sdk/{f}", r.Output);
        Assert.False(Directory.Exists(Path.Combine(TestKit.Gen(c), "Northwind.Build.Core", "res", "teams")));
        const string Said = "No line imports the file of the folder in:";
        Assert.Equal("\n  company/teams/shop/webteam.props: add <Import Project=\"init.props\" /> as its last line\n", r.Output.Replace("\r\n", "\n").Split(Said)[1].Split("da-sdk generate")[0]);
        Assert.DoesNotContain(Said, TestKit.DaSdk("generate", c).Output);
    }
}

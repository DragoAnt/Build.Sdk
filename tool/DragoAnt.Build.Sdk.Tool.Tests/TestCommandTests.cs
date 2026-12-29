namespace DragoAnt.Build.Sdk.Tool.Tests;

/// <summary>da-sdk test: one line per check, exit 1 on a failure, and the company's own test project with the package.</summary>
public sealed class TestCommandTests : IDisposable
{
    readonly Scratch scratch = new();

    public void Dispose() => scratch.Dispose();

    static readonly string[] Copy = [.. TestKit.Minimal, "help-url https://docs.northwind.example/sdk/codes.html"];

    string Generated(string name, params (string File, string Text)[] company)
    {
        var c = TestKit.Company(TestKit.Config(scratch, name, Copy), company);
        var r = TestKit.DaSdk("generate", c);
        Assert.True(r.Code == 0, r.All);
        return c;
    }

    const string Good = "<Project>\n  <Target Name=\"Ours\" BeforeTargets=\"CoreCompile\">\n    <!-- NWBOWN001: never. -->\n    "
        + "<Error Condition=\"false\" Code=\"NWBOWN001\" HelpLink=\"$(NWB_CodesHelpBaseUrl)#nwbown001\" File=\"$(MSBuildProjectFullPath)\" Text=\"It is wrong. Fix: run git status. Cannot be switched off. Docs: $(NWB_CodesHelpBaseUrl)#nwbown001\" />\n  </Target>\n</Project>\n";

    [Fact]
    public void A_good_copy_passes_and_its_test_project_gets_the_package()
    {
        var c = Generated("c", ("init.targets", Good));
        var tests = Path.Combine(Path.GetDirectoryName(c)!, "tests", "Own");
        Directory.CreateDirectory(tests);
        File.WriteAllText(Path.Combine(tests, "Own.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>net10.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        File.WriteAllText(Path.Combine(tests, "Program.cs"), "var p = System.Environment.GetEnvironmentVariable(\"DA_SDK_PACKAGE\");\nSystem.Console.WriteLine(p);\nreturn System.IO.Path.IsPathRooted(p) && System.IO.File.Exists(p) && p.EndsWith(System.Environment.GetEnvironmentVariable(\"DA_SDK_VERSION\") + \".nupkg\") ? 0 : 7;\n");
        var r = TestKit.DaSdk("test", c);
        Assert.True(r.Code == 0, r.All);
        Assert.DoesNotContain("FAIL", r.Output);
        foreach (var line in new[] { "Sdk/ is what sdk.yml generates", "it packs", "every check has the one shape", "every code has its docs section", "a repository restores it; its modules run by default",
                     "it imports company/init.props, company/init.targets", "stops with NWBCORE003", "tests/Own/Own.csproj passes" })
            Assert.Matches($"(?m)^ok:   .*{System.Text.RegularExpressions.Regex.Escape(line)}", r.Output);
        Assert.False(Directory.Exists(Path.Combine(Path.GetDirectoryName(c)!, "dist")));

        var ran = Path.Combine(tests, "ran.txt");
        File.WriteAllText(Path.Combine(tests, "Program.cs"), $"System.IO.File.WriteAllText(@\"{ran}\", \"\");\nSystem.Console.WriteLine(\"the reason\");\nreturn 1;\n");
        var bad = TestKit.DaSdk("test", c);
        Assert.True(bad.Code == 1, $"{(File.Exists(ran) ? "the changed program ran, and its exit code was lost" : "the program before the change ran")}:\n{bad.All}");
        Assert.Contains("FAIL: tests/Own/Own.csproj passes\n      the reason", bad.Output.Replace("\r\n", "\n"));
        Assert.Contains("1 check(s) failed", bad.Output);
    }

    /// <summary>dotnet test passes on a project without tests, and says nothing.</summary>
    [Fact]
    public void A_project_in_tests_that_runs_nothing_fails()
    {
        var c = Generated("nothing", ("init.targets", Good));
        var tests = Path.Combine(Path.GetDirectoryName(c)!, "tests", "Own");
        Directory.CreateDirectory(tests);
        File.WriteAllText(Path.Combine(tests, "Own.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        var r = TestKit.DaSdk("test", c);
        Assert.True(r.Code == 1, r.All);
        Assert.Contains("FAIL: tests/Own/Own.csproj passes\n      It is no program and no test project, so nothing ran.", r.Output.Replace("\r\n", "\n"));
    }

    /// <summary>Microsoft.NET.Test.Sdk makes a VSTest project a program too, one that runs no test.</summary>
    [Fact]
    public void A_VSTest_project_runs_its_tests()
    {
        var c = Generated("vstest", ("init.targets", Good));
        var tests = Path.Combine(Path.GetDirectoryName(c)!, "tests");
        foreach (var (name, equal) in new[] { ("Fails", "1, 2"), ("Passes", "1, 1"), ("Empty", "") })
        {
            Directory.CreateDirectory(Path.Combine(tests, name));
            File.WriteAllText(Path.Combine(tests, name, name + ".csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n  </PropertyGroup>\n  <ItemGroup>\n    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"18.11.0\" />\n    <PackageReference Include=\"xunit\" Version=\"2.9.3\" />\n    <PackageReference Include=\"xunit.runner.visualstudio\" Version=\"3.1.5\" />\n  </ItemGroup>\n</Project>\n");
            File.WriteAllText(Path.Combine(tests, name, "A.cs"), equal.Length == 0 ? "public class A;\n" : $"public class A {{ [Xunit.Fact] public void The_one_test() => Xunit.Assert.Equal({equal}); }}\n");
        }
        var r = TestKit.DaSdk("test", c);
        Assert.Contains("FAIL: tests/Fails/Fails.csproj passes", r.Output);
        Assert.Contains("A.The_one_test", r.Output);
        Assert.Contains("ok:   tests/Passes/Passes.csproj passes", r.Output);
        Assert.Contains("FAIL: tests/Empty/Empty.csproj passes", r.Output);
        Assert.Contains("2 check(s) failed", r.Output);
    }

    /// <summary>Each in a folder of its own below tests/: what the command says of it.</summary>
    [Fact]
    public void Every_project_in_tests_runs_one_after_the_other_in_each_framework_and_has_a_test()
    {
        var c = Generated("kinds", ("init.targets", Good));
        void Project(string file, string properties, string items, string source, string code)
        {
            var dir = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(c)!, "tests", Path.GetFileNameWithoutExtension(file))).FullName;
            File.WriteAllText(Path.Combine(dir, file), $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    {properties}\n  </PropertyGroup>\n  <ItemGroup>{items}</ItemGroup>\n</Project>\n");
            File.WriteAllText(Path.Combine(dir, source), code);
        }
        const string Net10 = "<TargetFramework>net10.0</TargetFramework>", Two = "<TargetFrameworks>\n      net8.0;\n      net10.0\n    </TargetFrameworks>", Xunit = "<PackageReference Include=\"xunit.v3.mtp-off\" Version=\"4.0.4\" />";
        Project("Nothing.csproj", Net10, Xunit, "A.cs", "public class A;\n");
        Project("Something.csproj", Net10, Xunit, "A.cs", "public class A { [Xunit.Fact] public void One() { } }\n");
        Project("Sharp.fsproj", Net10, "<Compile Include=\"P.fs\" />", "P.fs", "[<EntryPoint>]\nlet main _ = 7\n");
        Project("Twice.csproj", Two, "", "P.cs", "return 0;\n");
        Project("Both.csproj", Two + Net10, "", "P.cs", "return 0;\n");
        Project("Half.csproj", Two, "", "P.cs", "#if NET8_0\nreturn 7;\n#else\nreturn 0;\n#endif\n");
        // Two that would meet if they ran at once.
        var here = Path.Combine(Path.GetDirectoryName(c)!, "here.txt").Replace('\\', '/');
        foreach (var name in new[] { "Alone1", "Alone2" })
            Project(name + ".csproj", Net10, "", "P.cs", $"if (System.IO.File.Exists(\"{here}\")) return 3;\nSystem.IO.File.WriteAllText(\"{here}\", \"\");\nSystem.Threading.Thread.Sleep(8000);\nSystem.IO.File.Delete(\"{here}\");\nreturn 0;\n");
        var said = TestKit.DaSdk("test", c).Output;
        Assert.Equal(["ok:   tests/Alone1/Alone1.csproj passes", "ok:   tests/Alone2/Alone2.csproj passes", "ok:   tests/Both/Both.csproj passes", "FAIL: tests/Half/Half.csproj passes", "FAIL: tests/Nothing/Nothing.csproj passes", "FAIL: tests/Sharp/Sharp.fsproj passes",
            "ok:   tests/Something/Something.csproj passes", "ok:   tests/Twice/Twice.csproj passes"], said.Replace("\r\n", "\n").Split('\n').Where(l => l.Contains(": ") && l.Contains(" tests/", StringComparison.Ordinal)));
        Assert.Contains("It ran no test", said);
    }

    static string Props(string properties, string items = "") => $"<Project>\n  <PropertyGroup>{properties}</PropertyGroup>\n  <ItemGroup>{items}</ItemGroup>\n</Project>\n";

    /// <summary>What a company adds is checked with no test of its own: a good company passes, and each line here that does not arrive is named.</summary>
    [Fact]
    public void What_company_holds_is_checked_by_convention()
    {
        const string Ban = "<NWB_RestrictPackageReference Include=\"Bad\" Type=\"Error\" Message=\"No.\" /><NWB_RestrictPackageReference Include=\"Old\" Type=\"Warning\" Message=\"No.\" />";
        (string, string)[] good =
        [
            ("init.props", Props("<ManufacturerName>Northwind</ManufacturerName><LangVersion Condition=\"'$(LangVersion)'==''\">13</LangVersion><NoWarn>AB0001;$(NoWarn)</NoWarn>", Ban)),
            ("teams/shop/web.props", Props("<PackageTags>$(PackageTags);team:web</PackageTags><LangVersion Condition=\"'$(LangVersion)'==''\">12</LangVersion>").Replace("</Project>", "  <Import Project=\"init.props\" />\n</Project>")),
            ("teams/shop/init.props", Props("<PackageTags>$(PackageTags);shop</PackageTags><LangVersion Condition=\"'$(LangVersion)'==''\">11</LangVersion>")),
            ("implicit-packages/platform.targets", Props("", "<PackageVersion Include=\"Northwind.A;Northwind.B\" Version=\"$(PlatformVersion)\" VersionProperty=\"PlatformVersion\" />")),
        ];
        var c = Generated("good", good);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(c)!, "CHANGES.md"), "## 1.0.0\n\n**Affected teams:** `web`\n\n### Team web\n\n- The first.\n");
        Assert.Equal(0, TestKit.DaSdk("generate", c).Code);
        var r = TestKit.DaSdk("test", c);
        Assert.True(r.Code == 0, r.All);
        foreach (var line in new[] { "CHANGES.md starts with this version", "a repository has the values of company/init.props", "a repository of each team loads it, with the values its files write (web)", "each package list is on with its version and off without (PlatformVersion)",
                     "a reference to each banned package is reported (Bad, Old)", "no package is in two lists", "no value of company/init.props is written in Sdk/", "a pipeline's package names its owner, repository, branch and commit" })
            Assert.Contains("ok:   " + line, r.Output);
        Assert.DoesNotContain("warn:", r.Output);

        var bad = Generated("bad", [.. good, ("implicit-packages/more.targets", Props("", "<PackageVersion Include=\"northwind.a\" Version=\"$(MoreVersion)\" VersionProperty=\"MoreVersion\" /><PackageVersion Include=\"Northwind.C\" Version=\"3.0.0\" VersionProperty=\"MoreVersion\" />")),
            ("init.targets", Props("<LangVersion>10</LangVersion><PackageTags>$(PackageTags.Replace('shop', ''))</PackageTags><Authors>Someone</Authors><RepositoryCommit>0</RepositoryCommit><NWB_SkipErrors>NWBRES001</NWB_SkipErrors>"))]);
        File.AppendAllText(Path.Combine(TestKit.Gen(bad), "Sdk.targets"), "<!-- AB0001 of Northwind -->\n");
        r = TestKit.DaSdk("test", bad);
        Assert.Equal(1, r.Code);
        foreach (var line in new[] { "LangVersion is '10', without the '13' of company/init.props", "LangVersion is '10', without the '12' of company/teams/shop/web.props", "without the 'shop' of company/teams/shop/init.props",
                     "Northwind.A: company/implicit-packages/more.targets and company/implicit-packages/platform.targets", "Northwind.C has a version with MoreVersion=off", "Bad: no error NWBRES001",
                     "no <authors>Northwind</authors> in the nuspec", "Sdk/Sdk.targets: 'Northwind', the ManufacturerName of company/init.props" })
            Assert.Contains(line, r.Output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Old: no warning", r.Output);
    }

    [Fact]
    public void A_package_of_another_state_and_an_edited_copy_fail()
    {
        var c = Generated("c", ("init.targets", Good));
        var package = TestKit.DaSdk("pack", c, "1.2.3").Output.Trim();
        File.AppendAllText(Path.Combine(Path.GetDirectoryName(c)!, "company", "init.targets"), "<!-- later -->\n");
        File.AppendAllText(Path.Combine(TestKit.Gen(c), "Sdk.props"), "<!-- edit -->\n");
        var r = TestKit.DaSdk("test", c, "--package", package);
        Assert.Equal(1, r.Code);
        Assert.Contains("FAIL: Sdk/ is what sdk.yml generates", r.Output);
        Assert.Contains("FAIL: it holds Sdk/ and the company's files, byte for byte", r.Output);
        Assert.Contains("company/init.targets", r.Output);
        Assert.DoesNotContain("it packs", r.Output);
        Assert.Equal(1, TestKit.DaSdk("test", c, "--package", "none.nupkg").Code);
    }

    [Theory]
    [InlineData("Code=\"NWBOWN001\"", "Code=\"OWN1\"", "the code is NWB<AREA><nnn>")]
    [InlineData(" Fix: run git status.", "", "no \" Fix: \"")]
    [InlineData("run git status", "mend it", "the fix shows no line to write")]
    [InlineData(" Cannot be switched off.", "", "an error says either")]
    [InlineData("HelpLink=\"$(NWB_CodesHelpBaseUrl)#nwbown001\"", "", "the HelpLink does not end with the code")]
    [InlineData(" Docs: $(NWB_CodesHelpBaseUrl)#nwbown001\"", "\"", "the text does not end with \"Docs: \"")]
    [InlineData(" File=\"$(MSBuildProjectFullPath)\"", "", "no File")]
    [InlineData("It is wrong", "It is $(NoWarn)", "write %24(...)")]
    [InlineData("It is wrong", "It is\nwrong", "the text spans lines")]
    [InlineData("<!-- NWBOWN001: never. -->", "", "no comment \"NWBOWN001: <when it fires>\" above it")]
    [InlineData("<Error Condition", "<Warning Condition", "a warning says \"Silence: \"")]
    public void A_check_of_the_company_out_of_shape_is_named(string from, string to, string problem)
    {
        Assert.Contains(from, Good);
        var c = Generated("c", ("init.targets", Good.Replace(from, to)));
        Assert.Contains(Shape.Problems(Config.Load(c)), p => p.StartsWith("company/init.targets", StringComparison.Ordinal) && p.Contains(problem));
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(c)!, "company", "init.targets"), Good);
        Assert.Empty(Shape.Problems(Config.Load(c)));
    }

    [Fact]
    public void A_team_that_does_not_import_the_file_of_its_folder_is_named_and_is_no_failure()
    {
        const string Import = "  <Import Project=\"{0}\" />\n</Project>";
        string With(string file) => Props("").Replace("</Project>", string.Format(Import, file));
        var c = Generated("c", ("teams/plain.props", Props("")), ("teams/shop/init.props", Props("")), ("teams/shop/web.props", Props("")), ("teams/shop/pay.props", With("init.props")),
            ("teams/shop/deep/far/a.props", Props("")), ("teams/shop/deep/init.props", Props("")), ("teams/shop/deep/b.props", With("../../../groups/all.props")), ("groups/all.props", With("../teams/shop/deep/init.props")),
            ("teams/shop/init.targets", Props("")), ("teams/shop/web.targets", With("init.targets")));
        var r = TestKit.DaSdk("test", c);
        Assert.True(r.Code == 0, r.All);
        var said = r.Output.Replace("\r\n", "\n");
        Assert.Contains("warn: a file in company/teams/ does not import the init file above it, so its repositories do not get that; right when it is meant so\n", said);
        Assert.Equal(["shop/deep/far/a.props: to import it, add <Import Project=\"../init.props\" /> as its last line", "shop/deep/init.props: to import it, add <Import Project=\"../init.props\" /> as its last line",
            "shop/web.props: to import it, add <Import Project=\"init.props\" /> as its last line", "shop/deep/b.targets: to import it, add <Import Project=\"../init.targets\" /> as its last line, in a new file",
            "shop/deep/far/a.targets: to import it, add <Import Project=\"../../init.targets\" /> as its last line, in a new file", "shop/pay.targets: to import it, add <Import Project=\"init.targets\" /> as its last line, in a new file"],
            said.Split('\n').Where(l => l.StartsWith("      company/teams/", StringComparison.Ordinal)).Select(l => l["      company/teams/".Length..]));
    }

    [Fact]
    public void A_check_of_the_companys_has_a_heading_in_a_page_of_docs_when_there_is_that_folder()
    {
        var c = Generated("c", ("init.targets", "<Project>\n  <Target Name=\"Ours\">\n    <!-- NWBOWN001: never. -->\n    <Error Condition=\"'$(NWB_Never)'!=''\" Code=\"NWBOWN001\" File=\"$(MSBuildProjectFullPath)\" Text=\"Ours. Fix: git add. Cannot be switched off.\" />\n  </Target>\n</Project>\n"));
        Assert.Contains("ok:   every code has its docs section", TestKit.DaSdk("test", c).Output);
        var page = Path.Combine(Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(c)!, "docs")).FullName, "ours.md");
        File.WriteAllText(page, "See NWBOWN001.\n");
        Assert.Contains("NWBOWN001: a check of company/, and no page of docs/ has a heading with it: write '### NWBOWN001' and what a reader has to do", TestKit.DaSdk("test", c).Output);
        File.WriteAllText(page, "# Ours\n\n### NWBOWN001\n");
        Assert.Contains("ok:   every code has its docs section", TestKit.DaSdk("test", c).Output);
    }
}

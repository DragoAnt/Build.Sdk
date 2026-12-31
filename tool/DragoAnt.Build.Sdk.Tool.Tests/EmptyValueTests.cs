using System.Text.Json.Nodes;

namespace DragoAnt.Build.Sdk.Tool.Tests;

/// <summary>The forms people write a property in: empty, conditional, in a target, padded, a reference. An empty line is a value, and a line MSBuild does not apply is none.</summary>
public sealed class EmptyValueTests : IDisposable
{
    readonly Scratch scratch = new();

    public void Dispose() => scratch.Dispose();

    const string Net10 = "<TargetFramework>net10.0</TargetFramework>", Both = "<TargetFrameworks>net10.0;net8.0</TargetFrameworks>";

    string Copy()
    {
        var c = TestKit.Config(scratch, "c", TestKit.Minimal);
        Assert.Equal(0, TestKit.DaSdk("generate", c).Code);
        return c;
    }

    static string OutsideGroup(string xml) => $"</PropertyGroup>{xml}<PropertyGroup>";

    static string InTarget(string properties) => OutsideGroup($"<Target Name=\"Mine\" Condition=\"2 > 1\"><PropertyGroup>{properties}</PropertyGroup></Target>");

    static string[] Properties(string dir, string project, string[] args, params string[] names)
    {
        var o = ConsumerWinsTests.Run(dir, null, ["msbuild", project, "-nologo", .. args, .. names.Select(n => "-getProperty:" + n), "-getProperty:MSBuildProjectName"]).Output;
        Assert.True(o.Contains('{'), o);
        var got = JsonNode.Parse(o[o.IndexOf('{')..(o.LastIndexOf('}') + 1)])!["Properties"]!;
        return [.. names.Select(n => got[n]!.ToString())];
    }

    static void AssertRows(List<(string Name, string Want, string Got)> rows) =>
        Assert.True(rows.All(r => r.Want == r.Got), string.Join("\n", rows.Where(r => r.Want != r.Got).Select(r => $"{r.Name}: '{r.Got}' instead of '{r.Want}'")));

    [Fact]
    public void A_framework_line_counts_as_MSBuild_reads_it()
    {
        var c = Copy();
        const string Else = "<Choose><When Condition=\"'$(MSBuildProjectName)'=='Other'\"><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup></When><Otherwise><PropertyGroup>" + Net10 + "</PropertyGroup></Otherwise></Choose>";
        (string Name, string Shared, string Set, string Want)[] cases =
        [
            ("empty one", Net10, "<TargetFramework />" + Both, "|net10.0;net8.0|"),
            ("empty many", Both, "<TargetFrameworks></TargetFrameworks>" + Net10, "net10.0||"),
            ("empty, then a value", Both, "<TargetFramework></TargetFramework>" + Net10, "net10.0||"),
            ("letter case", Both, "<targetFramework>net10.0</targetFramework>", "net10.0||"),
            ("line break in the tag", Both, "<TargetFramework\n  Condition=\"true\">net10.0</TargetFramework>", "net10.0||"),
            ("path and > in the condition", Both, "<TargetFramework Condition=\"'a/b'!='' AND 2 > 1\">net10.0</TargetFramework>", "net10.0||"),
            ("in a target", Both, InTarget(Net10), "|net10.0;net8.0|"),
            ("a target without a body before it", Both, OutsideGroup("<Target Name=\"None\" />") + Net10 + InTarget(""), "net10.0||"),
            ("line breaks around the value", Both, "<TargetFrameworks>\n  net10.0;net8.0\n</TargetFrameworks>", "|net10.0;net8.0|warning NWBSHARED007"),
            ("shared, for other projects", "<TargetFramework Condition=\"'$(MSBuildProjectName)'!='App'\">net10.0</TargetFramework>", Net10, "net10.0||"),
            ("shared, for this project", "<TargetFramework Condition=\"'$(MSBuildProjectName)'=='App'\">net10.0</TargetFramework>", Net10, "net10.0||warning NWBSHARED006"),
            ("shared, a group for other projects", OutsideGroup("<PropertyGroup Condition=\"'$(MSBuildProjectName)'!='App'\">" + Net10 + "</PropertyGroup>"), Net10, "net10.0||"),
            ("shared, the second branch", OutsideGroup(Else), Net10, "net10.0||warning NWBSHARED006"),
            ("shared, the second branch and another value", OutsideGroup(Else), "<TargetFramework>net9.0</TargetFramework>", "net9.0||warning NWBSHARED008"),
            ("shared, cleared for many", OutsideGroup(Else), Both, "|net10.0;net8.0|"),
        ];
        var rows = new List<(string, string, string)>();
        foreach (var (name, shared, set, want) in cases)
        {
            var dir = RepositoryWinsTests.Repo(c, "repo" + rows.Count, "App.csproj", shared, "", set);
            var got = Properties(dir, "App.csproj", [], "TargetFramework", "TargetFrameworks");
            rows.Add((name, want, $"{got[0]}|{got[1].Trim()}|{RepositoryWinsTests.Codes(dir, "App.csproj", "_NWB_CheckProject")}"));
        }
        AssertRows(rows);
    }

    /// <summary>What an empty value switches off in plain .NET, with what the SDK gives a project that does not mention it.</summary>
    static readonly (string Name, string Default)[] Off =
    [
        ("PublishRepositoryUrl", "true"), ("PackageProjectUrl", "https://gitlab.com/acme/repo"), ("EnablePackageValidation", "true"),
        ("PackageValidationBaselineVersion", "1.0.0"), ("PackageReadmeFile", "readme.md"), ("PackageIcon", "icon.png"), ("PackageIconUrl", "https://example.com/icon.png"),
        ("PackageReleaseNotes", "https://gitlab.com/acme/repo/-/releases"), ("PackageTags", "ticket:ABC-12"), ("AnalysisMode", "recommended"), ("TestingPlatformDotnetTestSupport", "True"),
    ];

    [Fact]
    public void An_empty_line_of_the_csproj_switches_the_default_off_and_a_condition_that_is_false_does_not()
    {
        var c = Copy();
        const string Shared = "<TargetFramework>net8.0</TargetFramework><IsPackable>True</IsPackable><RepositoryUrl>https://gitlab.com/acme/repo</RepositoryUrl><PackageIconPath>$(MSBuildThisFileDirectory)logo.png</PackageIconPath>"
            + "<NWB_DefaultPackageIconUrl>https://example.com/icon.png</NWB_DefaultPackageIconUrl><NWB_PackageValidationBaselineVersion>1.0.0</NWB_PackageValidationBaselineVersion><NWB_MicrosoftRules>recommended</NWB_MicrosoftRules><NWB_Branch>feat/ABC-12-x</NWB_Branch>";
        string[] names = [.. Off.Select(p => p.Name), "IncludeSymbols"];
        var dir = RepositoryWinsTests.Repo(c, "repo", "Unset.csproj", Shared, "", "");
        File.WriteAllText(Path.Combine(dir, "logo.png"), "");
        File.WriteAllText(Path.Combine(dir, "README.md"), "# Read\n");
        string Project(string name, string properties)
        {
            File.WriteAllText(Path.Combine(dir, name), $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    {properties}\n  </PropertyGroup>\n</Project>\n");
            return name;
        }
        Project("Empty.csproj", string.Concat(names.Select((n, i) => i % 2 == 0 ? $"<{n} />\n    " : $"<{n}>\n    </{n}>\n    ")));
        // MSBuild reads the name of a property in any letter case.
        Project("Lower.csproj", string.Concat(names.Select(n => $"<{n.ToLowerInvariant()} />")));
        Project("False.csproj", string.Concat(names.Select(n => $"<{n} Condition=\"'x'=='y'\" />")));
        Project("Group.csproj", OutsideGroup("<PropertyGroup Condition=\"'x'=='y'\">" + string.Concat(names.Select(n => $"<{n} />")) + "</PropertyGroup>"));
        var rows = new List<(string, string, string)>();
        foreach (var (project, empty) in new[] { ("Unset.csproj", false), ("Empty.csproj", true), ("Lower.csproj", true), ("False.csproj", false), ("Group.csproj", false) })
        {
            // The switch of the test platform is of a test project, the rest of a packed one.
            var got = Properties(dir, project, ["-t:NWB_ResolvePackageUrls"], names);
            got[10] = Properties(dir, project, ["-p:NWB_IsTestsProjectAutoDetected=True"], "TestingPlatformDotnetTestSupport")[0];
            rows.AddRange(Off.Select((p, i) => (project + " " + p.Name, empty ? "" : p.Default, got[i])));
            rows.Add((project + " IncludeSymbols", empty ? "false" : "true", got[^1]));
            rows.Add((project + " codes", "", RepositoryWinsTests.Codes(dir, project, "_NWB_CheckPackage")));
        }
        AssertRows(rows);
    }

    [Fact]
    public void An_empty_version_line_leaves_the_version_to_the_strategy()
    {
        var c = Copy();
        const string Prefix = "<VersionPrefix>5.4.3</VersionPrefix>", SemVer = "<NWB_VersionStrategy>SemVer</NWB_VersionStrategy>";
        (string Name, string Shared, string Set, string Dev, string Want)[] cases =
        [
            ("empty Version", Prefix, "<Version />", "False", "5.4.3-ci.0 5.4.3-ci.0 "),
            ("empty Version, two tags", Prefix, "<Version></Version>", "False", "5.4.3-ci.0 5.4.3-ci.0 "),
            ("empty Version under SemVer", SemVer, "<Version>\n</Version>", "True", "9999.0.0 9999.0.0 "),
            ("Version in lower case", Prefix, "<version>3.2.1</version>", "False", "3.2.1 3.2.1 warning NWBVER001"),
            ("PackageVersion in lower case", "<VersionPrefix>0.0.0</VersionPrefix>", "<VersionPrefix>2.0.0</VersionPrefix><packageversion>0.0.0-ci.0</packageversion>", "False", "2.0.0-ci.0 0.0.0-ci.0 "),
            ("Version of a target", Prefix, InTarget("<Version>3.2.1</Version>"), "False", "5.4.3-ci.0 5.4.3-ci.0 "),
            ("empty VersionPrefix", Prefix, "<VersionPrefix />", "False", "0.0.0-ci.0 0.0.0-ci.0 "),
            ("empty VersionPrefix under SemVer", SemVer + Prefix, "<VersionPrefix></VersionPrefix>", "False", "1.0.0 1.0.0 "),
            ("empty VersionPrefix on a developer machine", Prefix, "<VersionPrefix />", "True", "9999.0.0 9999.0.0 "),
            ("both empty", Prefix, "<Version /><VersionPrefix />", "False", "0.0.0-ci.0 0.0.0-ci.0 "),
            ("both empty, Directory.Version.props", "", "<VersionPrefix></VersionPrefix><Version></Version>", "False", "0.0.0-ci.0 0.0.0-ci.0 "),
            ("both empty on a developer machine", Prefix, "<Version /><VersionPrefix />", "True", "9999.0.0 9999.0.0 "),
            ("both empty, then a value", Prefix, "<Version /><VersionPrefix /><VersionPrefix>1.0.0</VersionPrefix>", "False", "1.0.0-ci.0 1.0.0-ci.0 "),
            ("empty PackageVersion", Prefix, "<PackageVersion />", "False", "5.4.3-ci.0 5.4.3-ci.0 "),
            ("line breaks around the strategy", "<NWB_VersionStrategy>\n  SemVer\n</NWB_VersionStrategy>", "", "False", "1.0.0 1.0.0 "),
        ];
        var rows = new List<(string, string, string)>();
        foreach (var (name, shared, set, dev, want) in cases)
        {
            var dir = RepositoryWinsTests.Repo(c, "repo" + rows.Count, "App.csproj", Net10 + shared, "", set);
            if (name.Contains("Directory.Version.props")) File.WriteAllText(Path.Combine(dir, "Directory.Version.props"), "<Project><PropertyGroup><VersionPrefix>1.4.0</VersionPrefix></PropertyGroup></Project>");
            string[] args = [$"-p:NWB_IsDevEnv={dev}", "-p:NWB_IsStableBranch=true"];
            rows.Add((name, want, string.Join(" ", Properties(dir, "App.csproj", args, "Version", "PackageVersion")) + " " + RepositoryWinsTests.Codes(dir, "App.csproj", "_NWB_CheckProject", args)));
        }
        AssertRows(rows);
    }

    [Fact]
    public void A_csproj_that_is_no_test_project_gets_no_wiring_and_one_that_packs_by_a_property_is_packed()
    {
        var c = Copy();
        (string Name, string Set, string Want)[] cases =
        [
            ("true", "<IsTestsProject>True</IsTestsProject>", "Exe|true|False|"),
            ("false", "<IsTestsProject>false</IsTestsProject>", "Library||false|"),
            ("empty", "<IsTestsProject />", "Library||false|"),
            ("empty in lower case", "<istestsproject />", "Library||false|"),
            ("packed", "<IsPackable>$(PackIt)</IsPackable>", "Exe|true|true|warning NWBOVR002"),
            ("not packed", "<IsPackable>$(PackNot)</IsPackable>", "Exe|true|False|"),
        ];
        var rows = new List<(string, string, string)>();
        foreach (var (name, set, want) in cases)
        {
            var dir = RepositoryWinsTests.Repo(c, name, "App.Tests.csproj", Net10 + "<PackIt>true</PackIt>", "", set);
            rows.Add((name, want, string.Join("|", Properties(dir, "App.Tests.csproj", [], "OutputType", "UseMicrosoftTestingPlatformRunner", "IsPackable")) + "|" + RepositoryWinsTests.Codes(dir, "App.Tests.csproj", "_NWB_CheckProject")));
        }
        AssertRows(rows);
    }

    [Fact]
    public void A_line_that_does_not_apply_keeps_no_CI_default_and_off_leaves_the_link_out()
    {
        var c = Copy();
        const string Repository = Net10 + "<IsPackable>True</IsPackable><RepositoryUrl>https://gitlab.com/acme/repo</RepositoryUrl>";
        string Ci(string name, string set) => string.Join("|", Properties(RepositoryWinsTests.Repo(c, name, "App.csproj", Net10, "", set), "App.csproj", ["-p:NWB_IsDevEnv=False"], "ContinuousIntegrationBuild", "DeterministicSourcePaths"));
        string Notes(string name, string shared, string set) => Properties(RepositoryWinsTests.Repo(c, name, "App.csproj", Repository + shared, "", set), "App.csproj", ["-t:NWB_ResolvePackageUrls"], "PackageReleaseNotes")[0];
        const string Lines = "<ContinuousIntegrationBuild{0}>true</ContinuousIntegrationBuild><DeterministicSourcePaths{0}>true</DeterministicSourcePaths>";
        AssertRows([
            ("a condition that is false", "|", Ci("false", string.Format(Lines, " Condition=\"'x'=='y'\""))),
            ("the csproj's own", "true|true", Ci("own", string.Format(Lines, ""))),
            ("the link", "https://gitlab.com/acme/repo/-/releases", Notes("link", "", "")),
            ("off in Directory.Build.props", "", Notes("off", "<NWB_ReleasesUrl>off</NWB_ReleasesUrl>", "")),
            ("empty in the csproj", "", Notes("empty", "", "<NWB_ReleasesUrl />")),
        ]);
    }

    [Fact]
    public void Every_other_reader_of_the_csproj_skips_a_line_of_a_target_and_an_empty_one()
    {
        var c = Copy();
        var rows = new List<(string, string, string)>();
        string Of(string project, string shared, string set, string[] args, string target, params string[] names)
        {
            var dir = RepositoryWinsTests.Repo(c, "repo" + rows.Count, project, Net10 + shared, "", set);
            foreach (var readme in Directory.GetFiles(dir, "README.md")) File.Delete(readme);
            var codes = target.Length == 0 ? "" : RepositoryWinsTests.Codes(dir, project, target, args);
            return string.Join("|", [.. names.Length == 0 ? [] : Properties(dir, project, args, names), codes, File.Exists(Path.Combine(dir, "package.readme.md")) ? "stub" : ""]);
        }
        rows.Add(("documentation", "false||", Of("App.csproj", "", InTarget("<IsPackable>true</IsPackable>"), [], "", "GenerateDocumentationFile")));
        rows.Add(("helper library", "||", Of("App.csproj", "", InTarget("<IsTestsLibProject>True</IsTestsLibProject>"), [], "", "IsTestsLibProject")));
        rows.Add(("output of a helper library", "Library||", Of("App.Tests.csproj", "", "<IsTestsLibProject>True</IsTestsLibProject>" + InTarget("<OutputType>Exe</OutputType>"), [], "", "OutputType")));
        rows.Add(("its own output, in lower case", "Exe||", Of("App.Tests.csproj", "", "<IsTestsLibProject>True</IsTestsLibProject><outputtype>Exe</outputtype>", [], "", "OutputType")));
        rows.Add(("> in the condition of PackageVersion", "0.0.0-ci.0||", Of("App.csproj", "<VersionPrefix>0.0.0</VersionPrefix>", "<VersionPrefix>2.0.0</VersionPrefix><PackageVersion Condition=\"2 > 1\">0.0.0-ci.0</PackageVersion>", ["-p:NWB_IsDevEnv=False"], "", "PackageVersion")));
        const string Packed = "<IsPackable>True</IsPackable><PackageIconPath>none.png</PackageIconPath><NWB_ScaffoldPackageFiles>True</NWB_ScaffoldPackageFiles>";
        rows.Add(("a missing icon", "error NWBPACK003|stub", Of("App.csproj", Packed, "", ["-p:NWB_IsDevEnv=True"], "_NWB_CheckPackage")));
        rows.Add(("no icon and no readme", "|", Of("App.csproj", Packed, "<PackageIcon /><PackageReadmeFile />", ["-p:NWB_IsDevEnv=True"], "_NWB_CheckPackage")));
        string[] tag = ["-p:NWB_IsDevEnv=False", "-p:NWB_IsReleaseTag=True", "-p:NWB_ReleaseTag=2.0.0"];
        rows.Add(("the tag of another version", "warning NWBVER007|", Of("App.csproj", "<VersionPrefix>1.0.0</VersionPrefix>", "", tag, "_NWB_CheckProject")));
        rows.Add(("the tag, the version above cleared", "|", Of("App.csproj", "<VersionPrefix>1.0.0</VersionPrefix>", "<VersionPrefix />", tag, "_NWB_CheckProject")));
        AssertRows(rows);
    }
}

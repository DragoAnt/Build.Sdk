using System.Text.RegularExpressions;

namespace DragoAnt.Build.Sdk.Tool.Tests;

/// <summary>init.analyzers.props, &lt;chapter&gt;.analyzers.props and &lt;team&gt;.analyzers.props, and the three lists of rules: the last level that names a rule wins.</summary>
public sealed class LevelAnalyzersTests : IDisposable
{
    readonly Scratch scratch = new();

    public void Dispose() => scratch.Dispose();

    const string Net10 = "<TargetFramework>net10.0</TargetFramework><GenerateDocumentationFile>false</GenerateDocumentationFile><NWB_TestingFramework>None</NWB_TestingFramework><NWB_TestsImplicitReferences>False</NWB_TestsImplicitReferences>";
    const string Strict = Net10 + "<TreatWarningsAsErrors>true</TreatWarningsAsErrors>";
    const string Payments = "<NWB_Team>payments</NWB_Team>";

    static string Error(string rules) => List("NWB_RulesError", rules);
    static string Warn(string rules) => List("NWB_RulesWarn", rules);
    static string Skip(string rules) => List("NWB_RulesSkip", rules);
    static string List(string property, string rules) => $"<{property}>$({property});{rules}</{property}>";
    static string Level(string properties) => $"<Project><PropertyGroup>{properties}</PropertyGroup></Project>";

    static readonly (string, string) Team = ("teams/payments.props", TestKit.Values(("NWB_X", "1")));

    string Config(params (string File, string Text)[] company) => TestKit.Company(TestKit.Config(scratch, "c", [.. TestKit.Minimal, "module Analyzers on"]), company);

    string Copy(params (string File, string Text)[] company)
    {
        var c = Config(company);
        var r = TestKit.DaSdk("generate", c);
        Assert.True(r.Code == 0, r.All);
        return c;
    }

    /// <summary>MA0047 (no namespace) and MA0037 (an empty statement), each reported where a rule is on.</summary>
    const string Code = "public static class Class1 { public static int Get() { ; return 1; } }\n";

    static string Repo(string c, string name, string shared, string project = "App.csproj", string properties = "")
    {
        var repo = RepositoryWinsTests.Repo(c, name, project, shared, "", properties);
        File.WriteAllText(Path.Combine(repo, "Class1.cs"), Code);
        return repo;
    }

    static string Built(string repo, params string[] arguments)
    {
        var r = ConsumerWinsTests.Run(repo, null, ["build", "App.csproj", "-nologo", .. arguments]);
        return (r.Code == 0 ? "passes" : "fails") + string.Concat(Regex.Matches(r.Output, "(error|warning) ([A-Z]+[0-9]+)").Select(m => " " + m.Value).Distinct().Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_nearest_level_that_sets_a_rule_wins()
    {
        const string Chapter = "<Project><PropertyGroup><NWB_Chapter Condition=\"'$(NWB_Chapter)'==''\">{0}</NWB_Chapter></PropertyGroup>{1}</Project>";
        var c = Copy(("teams/payments.props", "<Project><Import Project=\"$(MSBuildThisFileDirectory)../chapters/shop.web.props\" /></Project>"),
            ("chapters/shop.web.props", string.Format(Chapter, "shop.web", "<Import Project=\"$(MSBuildThisFileDirectory)shop.props\" />")), ("chapters/shop.props", string.Format(Chapter, "shop", "")),
            ("teams/web.props", "<Project><Import Project=\"$(MSBuildThisFileDirectory)../chapters/shop.web.props\" /></Project>"),
            ("teams/shop.props", "<Project><Import Project=\"$(MSBuildThisFileDirectory)../chapters/shop.props\" /></Project>"),
            ("init.analyzers.props", Level("<NWB_Analyzers>$(NWB_Analyzers);Meziantou</NWB_Analyzers>" + Error("MA0047; MA0037"))),
            ("chapters/shop.analyzers.props", Level(Skip("MA0047"))),
            ("chapters/shop.web.analyzers.props", Level(Error("MA0047"))),
            ("teams/payments.analyzers.props", Level(Warn("ma0047"))));
        string Said(string name) => ConsumerWinsTests.Evaluate(Repo(c, "say-" + name, Net10 + $"<NWB_Team>{name}</NWB_Team>"), null, ["NWB_Rules"], "App.csproj")["NWB_Rules"];
        Assert.Equal("MA0037=error;MA0047=none", Said("shop"));
        Assert.Equal("MA0037=error;MA0047=error", Said("web"));
        Assert.Equal("MA0037=error;ma0047=warning", Said("payments"));

        Assert.Equal("fails error MA0037 error MA0047", Built(Repo(c, "company", Strict)));
        Assert.Equal("fails error MA0037 warning MA0047", Built(Repo(c, "team", Strict + Payments)));
        Assert.Equal("passes warning MA0037", Built(Repo(c, "repository", Strict + Payments + Skip("MA0047") + Warn("MA0037"))));
        Assert.Equal("fails error MA0047", Built(Repo(c, "stricter", Strict + Payments + Error("MA0047") + Skip("MA0037"))));
        Assert.Equal("passes", Built(Repo(c, "project", Strict + Payments, properties: Skip("MA0037;MA0047"))));
        // The project is a level of its own: it brings back what its repository skipped, and the repository's other rules stay.
        Assert.Equal("fails error MA0047", Built(Repo(c, "back", Strict + Payments + Skip("MA0037;MA0047"), properties: Error("MA0047"))));
        Assert.Equal("fails error MA0047 warning MA0037", Built(Repo(c, "replaced", Strict + Payments + Skip("MA0047") + Warn("MA0037"), properties: "<NWB_RulesError>MA0047</NWB_RulesError>")));
        // One run: the command line has the last word.
        Assert.Equal("fails error MA0037", Built(Repo(c, "command", Strict + Payments), "-p:NWB_RulesSkip=MA0047"));
        Assert.Equal("fails error NWBRULE005", Built(Repo(c, "typo", Strict + Payments + Warn("MA0037=error"))));
    }

    const string Rename = ": this name is deprecated, and the SDK still reads it; rename it to ";

    [Fact]
    public void The_names_before_11_1_are_read_and_generate_says_the_new_ones()
    {
        const string Chapter = "<Project><PropertyGroup><NWB_Chapter Condition=\"'$(NWB_Chapter)'==''\">shop.web</NWB_Chapter></PropertyGroup></Project>";
        var c = Config(("teams/payments.props", "<Project><Import Project=\"$(MSBuildThisFileDirectory)../chapters/shop.web.props\" /></Project>"), ("chapters/shop.web.props", Chapter),
            ("analyzers.init.props", Level(Warn("CA1001;CA1002;CA1003;CA1005"))), ("chapters/analyzers.shop.props", Level(Error("CA1002;CA1003;CA1005"))),
            ("chapters/analyzers.shop.web.props", Level(Skip("CA1003;CA1005"))), ("teams/analyzers.payments.props", Level(Warn("CA1005"))));
        var r = TestKit.DaSdk("generate", c);
        Assert.True(r.Code == 0, r.All);
        Assert.Contains("company/analyzers.init.props" + Rename + "init.analyzers.props", r.Output);
        Assert.Contains("company/chapters/analyzers.shop.web.props" + Rename + "shop.web.analyzers.props", r.Output);
        Assert.Contains("company/teams/analyzers.payments.props" + Rename + "payments.analyzers.props", r.Output);
        Assert.Equal("CA1001=warning;CA1002=error;CA1003=none;CA1005=warning", ConsumerWinsTests.Evaluate(Repo(c, "one", Net10 + Payments), null, ["NWB_Rules"], "App.csproj")["NWB_Rules"]);
    }

    [Theory]
    [InlineData("", "init")]
    [InlineData("teams/", "payments")]
    public void Both_names_for_one_level_are_refused_and_a_build_reads_the_new_one(string folder, string level)
    {
        var c = Copy(Team, ($"{folder}{level}.analyzers.props", Level(Warn("CA1001"))));
        TestKit.Company(c, ($"{folder}analyzers.{level}.props", Level(Error("CA1002"))));
        var r = TestKit.DaSdk("generate", c);
        Assert.Equal(1, r.Code);
        Assert.Contains($"company/{folder}analyzers.{level}.props: delete it: the SDK reads {level}.analyzers.props beside it, and never both", r.Error);
        Assert.Equal("CA1001=warning", ConsumerWinsTests.Evaluate(Repo(c, "one", Net10 + Payments), null, ["NWB_Rules"], "App.csproj")["NWB_Rules"]);
    }

    /// <summary>A content before 11.1.0 reads the old names alone.</summary>
    [Fact]
    public void The_new_names_need_a_content_that_reads_them()
    {
        var kit = TestKit.KitCopy(scratch, "before");
        TestKit.Edit(Path.Combine(kit, "template", "__N__.Analyzers", "res", "Levels.targets"), "init.analyzers.props", "analyzers.init.props");
        var c = Config(Team, ("init.analyzers.props", "<Project />"), ("teams/payments.analyzers.props", "<Project />"));
        var r = TestKit.DaSdk("generate", c, "--kit", kit);
        Assert.Equal(1, r.Code);
        foreach (var (file, old) in new[] { ("init.analyzers.props", "analyzers.init.props"), ("teams/payments.analyzers.props", "analyzers.payments.props") })
            Assert.Contains($"company/{file}: the content of this copy does not read it; pin 'sdk: 11.1.0' or later, or name it {old}", r.Error);

        var before = TestKit.Company(TestKit.Config(scratch, "old", [.. TestKit.Minimal, "module Analyzers on"]), Team, ("analyzers.init.props", "<Project />"));
        r = TestKit.DaSdk("generate", before, "--kit", kit);
        Assert.True(r.Code == 0, r.All);
        Assert.DoesNotContain("deprecated", r.Output);
    }

    [Theory]
    [InlineData("payments.analyzers.props")]
    [InlineData("analyzers.payments.props")]
    public void The_file_of_a_teams_rules_is_no_team(string file)
    {
        var c = Copy(Team, ("teams/" + file, "<Project />"), ("init.props", TestKit.Values(("NWB_TeamRequired", "true"))));
        Assert.Contains("its teams: payments. Fix:", ConsumerWinsTests.Run(Repo(c, "unknown", Net10 + "<NWB_Team>nobody</NWB_Team>"), null, ["msbuild", "App.csproj", "-nologo", "-t:_NWB_CheckProject"]).Output);
        Assert.Contains("one of: payments)", ConsumerWinsTests.Run(Repo(c, "none", Net10 + "<IsPackable>true</IsPackable>"), null, ["pack", "App.csproj", "-nologo", "-p:Authors=Jane", "-p:NWB_DeferredVersion=true", "-p:NWB_DeferredVersionMode=version-prefix"]).Output);
    }

    [Fact]
    public void A_rule_that_goes_is_gone_with_the_next_build_and_nothing_is_written_without_rules()
    {
        var c = Copy();
        var repo = Repo(c, "one", Net10 + "<NWB_Analyzers>Meziantou</NWB_Analyzers>");
        string[] Written() => Directory.GetFiles(repo, "*.rules.globalconfig", SearchOption.AllDirectories);
        Assert.Equal("passes", Built(repo));
        Assert.Empty(Written());
        Assert.Equal("passes warning MA0047", Built(repo, "-p:NWB_RulesWarn=MA0047"));
        Assert.Equal("passes", Built(repo));
        Assert.DoesNotContain("MA0047", File.ReadAllText(Assert.Single(Written())));
    }

    [Fact]
    public void A_level_sets_rules_for_tests_alone_and_Microsofts_rules_without_a_condition_on_the_repository()
    {
        var c = Copy(Team,
            ("init.analyzers.props", Level("<NWB_MicrosoftRules>recommended</NWB_MicrosoftRules><NWB_Analyzers>$(NWB_Analyzers);Meziantou</NWB_Analyzers>" + Warn("MA0047") + "<NWB_RulesSkip Condition=\"'$(IsTestsProject)'=='True'\">$(NWB_RulesSkip);MA0047</NWB_RulesSkip>")),
            ("teams/payments.analyzers.props", Level("<NWB_MicrosoftRules>all</NWB_MicrosoftRules>")));
        string Mode(string name, string shared) => ConsumerWinsTests.Evaluate(Repo(c, name, shared), null, ["AnalysisMode"], "App.csproj")["AnalysisMode"];
        Assert.Equal("recommended", Mode("company", Net10));
        Assert.Equal("all", Mode("team", Net10 + Payments));
        Assert.Equal("", Mode("off", Net10 + Payments + "<NWB_MicrosoftRules>off</NWB_MicrosoftRules>"));
        Assert.Contains("MA0047=none", ConsumerWinsTests.Evaluate(Repo(c, "tests", Net10, "App.Tests.csproj"), null, ["NWB_Rules"], "App.Tests.csproj")["NWB_Rules"]);
        Assert.DoesNotContain("MA0047=none", ConsumerWinsTests.Evaluate(Repo(c, "production", Net10), null, ["NWB_Rules"], "App.csproj")["NWB_Rules"]);
    }

    [Fact]
    public void An_editorconfig_that_sets_a_rule_of_the_property_is_named()
    {
        var c = Copy(("init.analyzers.props", Level("<NWB_Analyzers>$(NWB_Analyzers);Meziantou</NWB_Analyzers>" + Warn("MA0047"))));
        var repo = Repo(c, "one", Net10);
        File.WriteAllText(Path.Combine(repo, ".editorconfig"), "root = true\n[*.cs]\ndotnet_diagnostic.MA0047.severity = none\n");
        Assert.Equal("passes warning NWBRULE004", Built(repo));
    }

    [Theory]
    [InlineData("teams/pay.analyzers.props", "<Project />", "company/teams/pay.analyzers.props: no team has that name")]
    [InlineData("chapters/shop.analyzers.props", "<Project />", "company/chapters/shop.analyzers.props: no chapter has that name")]
    [InlineData("teams/payments.analyzers.targets", "<Project />", "name it payments.analyzers.props")]
    [InlineData("teams/payments.analyzers.props", "<Project><ItemGroup><GlobalAnalyzerConfigFiles Include=\"$(MSBuildThisFileDirectory)payments.globalconfig\" /></ItemGroup></Project>", "includes payments.globalconfig too late")]
    [InlineData("teams/payments.analyzers.globalconfig", "is_global = true\n", "company/teams/payments.analyzers.globalconfig: no team has that name")]
    public void Generate_refuses_a_file_no_build_reads(string file, string text, string problem)
    {
        var c = Config(Team, ("teams/payments.globalconfig", "is_global = true\nglobal_level = 40\n"), (file, text));
        Assert.Contains(problem, TestKit.DaSdk("generate", c).Error);
    }

    /// <summary>company/ may hold a file of any name that init.props imports, also one that ends as a level's rule file does.</summary>
    [Fact]
    public void A_file_of_the_companys_own_is_no_level() =>
        Copy(("init.props", "<Project><Import Project=\"$(MSBuildThisFileDirectory)common.analyzers.props\" /></Project>"),
            ("common.analyzers.props", "<Project><ItemGroup><GlobalAnalyzerConfigFiles Include=\"$(MSBuildThisFileDirectory)common.globalconfig\" /></ItemGroup></Project>"),
            ("common.globalconfig", "is_global = true\nglobal_level = 10\n"));

    [Fact]
    public void Generate_refuses_the_files_without_the_module()
    {
        var c = TestKit.Company(TestKit.Config(scratch, "c", [.. TestKit.Minimal]), ("init.analyzers.props", "<Project />"));
        Assert.Contains("company/init.analyzers.props: the module Analyzers loads it", TestKit.DaSdk("generate", c).Error);
    }
}

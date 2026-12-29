using System.Text.RegularExpressions;

namespace DragoAnt.Build.Sdk.Tool.Tests;

/// <summary>init.analyzers.props of the company and of the folders above a team, &lt;team&gt;.analyzers.props, and the three lists of rules: the last level that names a rule wins.</summary>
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
        var c = Copy(("teams/shop/web/payments.props", "<Project />"), ("teams/shop/web/web.props", "<Project />"), ("teams/shop/shop.props", "<Project />"),
            ("init.analyzers.props", Level("<NWB_Analyzers>$(NWB_Analyzers);Meziantou</NWB_Analyzers>" + Error("MA0047; MA0037"))),
            ("teams/shop/init.analyzers.props", Level(Skip("MA0047"))),
            ("teams/shop/web/init.analyzers.props", Level(Error("MA0047"))),
            ("teams/shop/web/payments.analyzers.props", Level(Warn("ma0047"))));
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

    [Theory]
    [InlineData("chapters/shop.props", "<Project />", "company/chapters/shop.props")]
    [InlineData("chapters/readme.txt", "", "company/chapters/readme.txt")]
    [InlineData("analyzers.init.props", "<Project />", "company/analyzers.init.props")]
    [InlineData("teams/analyzers.payments.props", "<Project />", "company/teams/analyzers.payments.props")]
    [InlineData("teams/shop/analyzers.web.props", "<Project />", "company/teams/shop/analyzers.web.props")]
    [InlineData("init.props", "<Project><PropertyGroup><NWB_Chapter Condition=\"'$(NWB_Chapter)'==''\">shop</NWB_Chapter></PropertyGroup></Project>", "NWB_Chapter in company/init.props")]
    public void The_layout_of_11_0_is_refused_with_what_was_found(string file, string text, string found)
    {
        var r = TestKit.DaSdk("generate", Config(Team, (file, text)));
        Assert.Equal(1, r.Code);
        Assert.Matches($@"company/ has the layout of 11\.0, .* by the table in https://\S+#from-the-layout-of-110\. Found:\s+{Regex.Escape(found)}\s+$", r.Error);
        Assert.Contains("\n### From the layout of 11.0\n", File.ReadAllText(Path.Combine(TestKit.Root, "docs", "how-tos", "customizing.md")));
    }

    [Theory]
    [InlineData("teams/BannedSymbols.web.txt", "company/teams/BannedSymbols.web.txt: the team web is in company/teams/shop/, so no build reads it; move it there")]
    [InlineData("BannedSymbols.web.txt", "company/BannedSymbols.web.txt: the team web is in company/teams/shop/")]
    [InlineData("teams/shop/BannedSymbols.wob.txt", "company/teams/shop/BannedSymbols.wob.txt: no team has that name")]
    [InlineData("teams/store/BannedSymbols.init.txt", "company/teams/store/BannedSymbols.init.txt: no team is in its folder")]
    [InlineData("teams/shop/.globalconfig", "company/teams/shop/.globalconfig: name it init.globalconfig, or <team>.globalconfig")]
    [InlineData("teams/shop/.tests.globalconfig", "company/teams/shop/.tests.globalconfig: name it init.tests.globalconfig, or <team>.tests.globalconfig")]
    [InlineData("teams/.props", "company/teams/.props: name it init.props, or <team>.props")]
    [InlineData(".analyzers.props", "company/.analyzers.props: name it init.analyzers.props")]
    [InlineData("BannedSymbols.txt", "company/BannedSymbols.txt: name it BannedSymbols.init.txt for its folder, or BannedSymbols.<team>.txt")]
    [InlineData("bannedsymbols.init.txt", "company/bannedsymbols.init.txt: rename it to BannedSymbols.init.txt")]
    [InlineData("teams/shop/BannedSymbols.Web.txt", "company/teams/shop/BannedSymbols.Web.txt: rename it to BannedSymbols.web.txt")]
    [InlineData("teams/web.analyzers.props", "company/teams/web.analyzers.props: the team web is in company/teams/shop/")]
    [InlineData("teams/web.tests.globalconfig", "company/teams/web.tests.globalconfig: the team web is in company/teams/shop/")]
    [InlineData("shop/init.analyzers.props", "company/shop/init.analyzers.props: no build reads it")]
    public void A_file_of_a_level_in_the_wrong_place_is_refused(string file, string problem)
    {
        var r = TestKit.DaSdk("generate", Config(Team, ("teams/shop/web.props", "<Project />"), (file, file.EndsWith(".globalconfig", StringComparison.Ordinal) ? "is_global = true\nglobal_level = 31\n" : "<Project />")));
        Assert.Equal(1, r.Code);
        Assert.Contains(problem, r.Error);
        Assert.Equal(0, TestKit.DaSdk("generate", TestKit.Company(TestKit.Config(scratch, "named", TestKit.Minimal), ("init.targets", "<Project><ItemGroup><AdditionalFiles Include=\"$(MSBuildThisFileDirectory)lists/BannedSymbols.own.txt\" /></ItemGroup></Project>"), ("lists/BannedSymbols.own.txt", ""))).Code);
    }

    /// <summary>By its name it is a test project, and its csproj says a helper library.</summary>
    [Fact]
    public void A_helper_library_named_as_tests_gets_no_rule_for_test_projects()
    {
        var c = Copy(("init.analyzers.props", $"<Project><PropertyGroup Condition=\"'$(IsTestsProject)'=='True'\">{Skip("CA1001")}</PropertyGroup></Project>"));
        string Rules(string name, string properties) => ConsumerWinsTests.Evaluate(Repo(c, name, Net10, "App.Tests.csproj", properties), null, ["NWB_Rules"], "App.Tests.csproj")["NWB_Rules"];
        Assert.Equal("CA1001=none", Rules("tests", ""));
        Assert.Equal("", Rules("library", "<IsTestsLibProject>True</IsTestsLibProject>"));
    }

    [Fact]
    public void A_property_that_only_starts_as_the_chapter_did_is_no_old_layout() => Copy(Team, ("init.props", TestKit.Values(("NWB_ChapterCode", "7"))));

    /// <summary>A file of a folder that every team in it loads needs a team; any other folder is the company's own.</summary>
    [Fact]
    public void A_folder_for_the_companys_own_files_needs_no_team() => Copy(Team, ("teams/scripts/a.ps1", "1"), ("teams/Docs & more/read.txt", "1"));

    [Theory]
    [InlineData("teams/a&b/web.props", "company/teams/a&b: name it with letters, digits and . _ - only")]
    [InlineData("teams/a&b.props", "company/teams/a&b.props: name it with letters, digits and . _ - only")]
    [InlineData("teams/x%2e/web.props", "company/teams/x%2e: name it with letters, digits and . _ - only")]
    [InlineData("teams/q;z/web.props", "company/teams/q;z: name it with letters, digits and . _ - only")]
    [InlineData("teams/tests.props", "company/teams/tests.props: 'tests' is no name for a team")]
    [InlineData("teams/analyzers.targets", "company/teams/analyzers.targets: 'analyzers' is no name for a team")]
    [InlineData("teams/tests/web.props", "company/teams/tests: 'tests' is no name for a folder")]
    [InlineData("teams/init/web.props", "company/teams/init: 'init' is no name for a folder")]
    public void Generate_refuses_a_name_it_could_misread(string file, string problem)
    {
        var r = TestKit.DaSdk("generate", Config((file, "<Project />")));
        Assert.Equal(1, r.Code);
        Assert.Contains(problem, r.Error);
    }

    [Fact]
    public void The_file_of_a_teams_rules_is_no_team()
    {
        var c = Copy(Team, ("teams/payments.analyzers.props", "<Project />"), ("teams/shop/web.props", "<Project />"), ("init.props", TestKit.Values(("NWB_TeamRequired", "true"))));
        Assert.Contains("its teams: payments, web. Fix:", ConsumerWinsTests.Run(Repo(c, "unknown", Net10 + "<NWB_Team>shop</NWB_Team>"), null, ["msbuild", "App.csproj", "-nologo", "-t:_NWB_CheckProject"]).Output);
        Assert.Contains("one of: payments, web)", ConsumerWinsTests.Run(Repo(c, "none", Net10 + "<IsPackable>true</IsPackable>"), null, ["pack", "App.csproj", "-nologo", "-p:Authors=Jane", "-p:NWB_DeferredVersion=true", "-p:NWB_DeferredVersionMode=version-prefix"]).Output);
        var bare = TestKit.Config(scratch, "none", TestKit.Minimal);
        Assert.Equal(0, TestKit.DaSdk("generate", bare).Code);
        Assert.Contains("its teams: none. Fix:", ConsumerWinsTests.Run(Repo(bare, "bare", Net10 + "<NWB_Team>shop</NWB_Team>"), null, ["msbuild", "App.csproj", "-nologo", "-t:_NWB_CheckProject"]).Output);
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
    [InlineData("teams/shop/init.analyzers.props", "<Project />", "company/teams/shop/: no team is in it or below it, so no build reads it")]
    [InlineData("teams/shop/payments.targets", "<Project />", "company/teams/payments and company/teams/shop/payments: both are the team payments")]
    [InlineData("teams/Shop/web.props", "<Project />", "company/teams/Shop: rename it to shop: every name in company/teams/ is in lower case")]
    [InlineData("teams/payments.analyzers.targets", "<Project />", "name it payments.analyzers.props")]
    [InlineData("teams/payments.analyzers.props", "<Project><ItemGroup><GlobalAnalyzerConfigFiles Include=\"$(MSBuildThisFileDirectory)payments.globalconfig\" /></ItemGroup></Project>", "includes payments.globalconfig too late")]
    [InlineData("teams/payments.analyzers.globalconfig", "is_global = true\n", "company/teams/payments.analyzers.globalconfig: name it payments.analyzers.props")]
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

using System.Text.RegularExpressions;

namespace DragoAnt.Build.Sdk.Tool.Tests;

/// <summary>Analyzers and the three lists of rules, which everybody adds to, the company, a team with its folders, a repository and a project: Skip wins over Error, and Error over Warn.</summary>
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
    public void Everybody_adds_to_the_lists_and_Skip_wins_over_Error_and_Error_over_Warn()
    {
        static string With(string properties, string import) => Level(properties).Replace("</Project>", $"<Import Project=\"{import}\" /></Project>");
        var c = Copy(("init.targets", Level("<NWB_Analyzers>$(NWB_Analyzers);Meziantou</NWB_Analyzers>" + Warn("MA0047; MA0037"))),
            ("teams/shop/init.props", Level(Skip("MA0037"))), ("teams/shop/payments.props", With(Error("ma0047"), "init.props")), ("teams/shop/web.props", With(Skip("MA0047"), "init.props")), ("teams/plain.props", "<Project />"));
        string Said(string name) => ConsumerWinsTests.Evaluate(Repo(c, "say-" + name, Net10 + $"<NWB_Team>{name}</NWB_Team>"), null, ["NWB_Rules"], "App.csproj")["NWB_Rules"];
        Assert.Equal("MA0047=warning;MA0037=warning", Said("plain"));
        Assert.Equal("ma0047=error;MA0037=none", Said("payments"));
        Assert.Equal("MA0047=none;MA0037=none", Said("web"));

        Assert.Equal("passes warning MA0037 warning MA0047", Built(Repo(c, "company", Strict)));
        Assert.Equal("fails error MA0047", Built(Repo(c, "team", Strict + Payments)));
        Assert.Equal("passes", Built(Repo(c, "repository", Strict + Payments + Skip("MA0047"))));
        Assert.Equal("fails error MA0037 warning MA0047", Built(Repo(c, "stricter", Strict + Error("MA0037"))));
        Assert.Equal("passes warning MA0047", Built(Repo(c, "project", Strict, properties: Skip("MA0037"))));
        // Nobody brings back what another one skips, or makes a warning of an error.
        Assert.Equal("fails error MA0047", Built(Repo(c, "weaker", Strict + Payments + Warn("MA0047"), properties: Error("MA0037"))));
        Assert.Equal("passes warning MA0037", Built(Repo(c, "command", Strict), "-p:NWB_RulesSkip=MA0047"));
        Assert.Equal("fails error NWBRULE005", Built(Repo(c, "typo", Strict + Payments + Skip("MA0047") + Warn("MA0037=error"))));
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
    [InlineData("teams/BannedSymbols.web.txt", "company/teams/BannedSymbols.web.txt: no file of company/ names it, so no build reads it; add <AdditionalFiles Include=\"$(MSBuildThisFileDirectory)BannedSymbols.web.txt\" /> to company/teams/web.props")]
    [InlineData("teams/shop/BannedSymbols.txt", "company/teams/shop/BannedSymbols.txt: no file of company/ names it, so no build reads it; add <AdditionalFiles Include=\"$(MSBuildThisFileDirectory)BannedSymbols.txt\" /> to company/teams/shop/init.props")]
    [InlineData("BannedSymbols.web.txt", "company/BannedSymbols.web.txt: no file of company/ names it, so no build reads it; name it BannedSymbols.init.txt, for every repository")]
    [InlineData("bannedsymbols.init.txt", "company/bannedsymbols.init.txt: no file of company/ names it, so no build reads it; name it BannedSymbols.init.txt")]
    [InlineData("teams/shop/.globalconfig", "company/teams/shop/.globalconfig: name it init.globalconfig, or <team>.globalconfig")]
    [InlineData("teams/shop/.tests.globalconfig", "company/teams/shop/.tests.globalconfig: name it init.tests.globalconfig, or <team>.tests.globalconfig")]
    [InlineData("teams/.props", "company/teams/.props: name it init.props, or <team>.props")]
    [InlineData("teams/web.targets", "company/teams/web.targets: the team web is in company/teams/shop/, so no build reads it; move it there")]
    [InlineData("teams/wob.targets", "company/teams/wob.targets: no team has that name, so no build reads it; a team has a .props file, which can be an empty <Project />")]
    [InlineData("teams/shop/web.tests.globalconfig", "company/teams/shop/web.tests.globalconfig: no file of company/ includes it, so no build reads it; add <GlobalAnalyzerConfigFiles Include=\"$(MSBuildThisFileDirectory)web.tests.globalconfig\" /> to company/teams/shop/web.props")]
    public void A_file_of_a_level_in_the_wrong_place_is_refused_and_one_nobody_names_is_a_hint(string file, string problem)
    {
        var r = TestKit.DaSdk("generate", Config(Team, ("teams/shop/web.props", "<Project />"), (file, file.EndsWith(".globalconfig", StringComparison.Ordinal) ? "is_global = true\nglobal_level = 31\n" : "<Project />")));
        var hint = problem.Contains("no file of company/", StringComparison.Ordinal);
        Assert.Equal(hint ? 0 : 1, r.Code);
        Assert.Contains(hint ? "\nwarn: " + problem : problem, hint ? r.Output.Replace("\r\n", "\n") : r.Error);
        Assert.Equal(0, TestKit.DaSdk("generate", TestKit.Company(TestKit.Config(scratch, "named", TestKit.Minimal), ("init.targets", "<Project><ItemGroup><AdditionalFiles Include=\"$(MSBuildThisFileDirectory)lists/BannedSymbols.own.txt\" /></ItemGroup></Project>"), ("lists/BannedSymbols.own.txt", ""))).Code);
    }

    /// <summary>By its name it is a test project, and its csproj says a helper library.</summary>
    [Fact]
    public void A_helper_library_named_as_tests_gets_no_rule_for_test_projects()
    {
        var c = Copy(("init.targets", $"<Project><PropertyGroup Condition=\"'$(IsTestsProject)'=='True'\">{Skip("CA1001")}</PropertyGroup></Project>"));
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
    [InlineData("teams/web.tests.props", "company/teams/web.tests.props: a team is named so; rules for tests are in web.tests.globalconfig, and MSBuild lines for them in web.targets")]
    [InlineData("teams/tests/web.props", "company/teams/tests: 'tests' is no name for a folder")]
    [InlineData("teams/init/web.props", "company/teams/init: 'init' is no name for a folder")]
    public void Generate_refuses_a_name_it_could_misread(string file, string problem)
    {
        var r = TestKit.DaSdk("generate", Config((file, "<Project />")));
        Assert.Equal(1, r.Code);
        Assert.Contains(problem, r.Error);
    }

    [Fact]
    public void The_teams_are_named_folder_by_folder()
    {
        var c = Copy(Team, ("teams/shop/web.props", "<Project />"), ("init.props", TestKit.Values(("NWB_TeamRequired", "true"))));
        Assert.Contains("its teams: payments, web. Fix:", ConsumerWinsTests.Run(Repo(c, "unknown", Net10 + "<NWB_Team>shop</NWB_Team>"), null, ["msbuild", "App.csproj", "-nologo", "-t:_NWB_CheckProject"]).Output);
        Assert.Contains("one of: payments, web)", ConsumerWinsTests.Run(Repo(c, "none", Net10 + "<IsPackable>true</IsPackable>"), null, ["pack", "App.csproj", "-nologo", "-p:Authors=Jane", "-p:NWB_DeferredVersion=true", "-p:NWB_DeferredVersionMode=version-prefix"]).Output);
        var bare = TestKit.Config(scratch, "none", TestKit.Minimal);
        Assert.Equal(0, TestKit.DaSdk("generate", bare).Code);
        Assert.Contains("its teams: . Fix:", ConsumerWinsTests.Run(Repo(bare, "bare", Net10 + "<NWB_Team>shop</NWB_Team>"), null, ["msbuild", "App.csproj", "-nologo", "-t:_NWB_CheckProject"]).Output);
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
    public void The_company_sets_rules_for_tests_alone_and_a_default_for_Microsofts()
    {
        var c = Copy(("teams/payments.props", TestKit.Values(("NWB_MicrosoftRules", "all"))),
            ("init.props", Level("<NWB_MicrosoftRules Condition=\"'$(NWB_MicrosoftRules)'==''\">recommended</NWB_MicrosoftRules>")), ("init.targets", Level("<NWB_Analyzers>$(NWB_Analyzers);Meziantou</NWB_Analyzers>" + Warn("MA0047") + "<NWB_RulesSkip Condition=\"'$(IsTestsProject)'=='True'\">$(NWB_RulesSkip);MA0047</NWB_RulesSkip>")));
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
        var c = Copy(("init.targets", Level("<NWB_Analyzers>$(NWB_Analyzers);Meziantou</NWB_Analyzers>" + Warn("MA0047"))));
        var repo = Repo(c, "one", Net10);
        File.WriteAllText(Path.Combine(repo, ".editorconfig"), "root = true\n[*.cs]\ndotnet_diagnostic.MA0047.severity = none\n");
        Assert.Equal("passes warning NWBRULE004", Built(repo));
    }

    [Theory]
    [InlineData("teams/shop/init.props", "<Project />", "company/teams/shop/: no team is in it or below it, so no build reads it")]
    [InlineData("teams/shop/payments.props", "<Project />", "company/teams/payments and company/teams/shop/payments: both are the team payments")]
    [InlineData("teams/Shop/web.props", "<Project />", "company/teams/Shop: rename it to shop: every name in company/teams/ is in lower case")]
    [InlineData("teams/payments.targets", "<Project><ItemGroup><GlobalAnalyzerConfigFiles Include=\"$(MSBuildThisFileDirectory)payments.globalconfig\" /></ItemGroup></Project>", "includes payments.globalconfig too late")]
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
    public void Generate_refuses_the_lists_without_the_module()
    {
        var c = TestKit.Company(TestKit.Config(scratch, "c", [.. TestKit.Minimal]), ("init.targets", Level(Warn("CA1305"))));
        Assert.Contains("company/init.targets:1: sets NWB_RulesWarn: the module Analyzers reads it, and the configuration leaves the module out; add 'Analyzers: on' under module: or delete the line", TestKit.DaSdk("generate", c).Error);
    }

    [Fact]
    public void The_files_of_rules_that_11_1_had_are_refused_with_the_place_of_their_lines()
    {
        var r = TestKit.DaSdk("generate", Config(Team, ("init.analyzers.props", "<Project />"), ("teams/payments.analyzers.props", "<Project />"), ("teams/shop/init.analyzers.props", "<Project />"), ("teams/shop/web.props", "<Project />"), ("teams/ops/init.analyzers.props", "<Project />"), ("teams/ops/night.targets", "<Project />")));
        Assert.Equal(1, r.Code);
        Assert.Contains("\n  company/teams/ops/night.targets: no team has that name", r.Error.Replace("\r\n", "\n"));
        Assert.DoesNotContain("both are the team", r.Error);
        Assert.Matches(@"From 11\.2 on no build loads a file of rules of its own: .* Skip wins over Error, and Error over Warn, whoever wrote it:\s+company/init\.analyzers\.props: to company/init\.targets\s+company/teams/ops/init\.analyzers\.props: to company/teams/ops/init\.props, .* to init\.targets\s+company/teams/payments\.analyzers\.props: to company/teams/payments\.props, but a line that asks what the csproj says, \$\(IsTestsProject\) for one, to payments\.targets\s+company/teams/shop/init\.analyzers\.props: to company/teams/shop/init\.props, .* to init\.targets\s", r.Error);
    }

    [Theory]
    [InlineData("init.targets", "<NWB_RulesError>CA1</NWB_RulesError>", "company/init.targets:1: sets NWB_RulesError without what others put in, so theirs is lost; to add, write <NWB_RulesError>$(NWB_RulesError);CA1</NWB_RulesError>")]
    [InlineData("teams/payments.props", "<NWB_Analyzers Condition=\"'$(IsTestsProject)'!='True'\">Meziantou</NWB_Analyzers>", "company/teams/payments.props:1: sets NWB_Analyzers without what others put in, so theirs is lost; to add, write <NWB_Analyzers Condition=\"'$(IsTestsProject)'!='True'\">$(NWB_Analyzers);Meziantou</NWB_Analyzers>")]
    [InlineData("init.targets", "<NWB_MicrosoftRules>recommended</NWB_MicrosoftRules>", "company/init.targets:1: sets NWB_MicrosoftRules without the condition of a default, so it wins over what others chose; for a default, write <NWB_MicrosoftRules Condition=\"'$(NWB_MicrosoftRules)'==''\">recommended</NWB_MicrosoftRules>")]
    [InlineData("init.props", "<NWB_MicrosoftRules Condition=\"'$(CI)'=='true'\">all</NWB_MicrosoftRules>", "company/init.props:1: sets NWB_MicrosoftRules without the condition of a default, so it wins over what others chose; for a default, write <NWB_MicrosoftRules Condition=\"'$(NWB_MicrosoftRules)'=='' AND ('$(CI)'=='true')\">all</NWB_MicrosoftRules>")]
    [InlineData("init.props", "<NWB_MicrosoftRules Condition=\"'$(NWB_MicrosoftRules)' == ''\">recommended</NWB_MicrosoftRules><NWB_RulesSkip Condition=\"'$(NWB_RulesSkip)'==''\">CA1</NWB_RulesSkip><NWB_RulesWarn>\n CA2;$(NWB_RulesWarn)</NWB_RulesWarn>", null)]
    public void A_line_that_drops_what_others_wrote_is_a_hint_of_generate_and_test(string file, string line, string? hint)
    {
        var c = Config(Team, (file, Level(line)));
        var r = TestKit.DaSdk("generate", c);
        Assert.True(r.Code == 0, r.All);
        Assert.Equal(hint == null ? [] : ["warn: " + hint], r.Output.Replace("\r\n", "\n").Split('\n').Where(l => l.StartsWith("warn:", StringComparison.Ordinal)));
        if (file != "init.targets") return;
        var test = TestKit.DaSdk("test", c);
        Assert.True(test.Code == 0, test.All);
        Assert.Contains("warn: a line or a file in company/ may not do what it says\n      " + hint, test.Output.Replace("\r\n", "\n"));
    }

    [Fact]
    public void A_list_of_symbols_is_asked_for_in_each_folder()
    {
        const string Item = "<Project><ItemGroup><AdditionalFiles Include=\"$(MSBuildThisFileDirectory)BannedSymbols.init.txt\" /></ItemGroup></Project>";
        (string, string)[] both = [("teams/shop/BannedSymbols.init.txt", ""), ("teams/shop/web.props", "<Project />"), ("teams/ops/BannedSymbols.init.txt", ""), ("teams/ops/night.props", "<Project />"), ("teams/ops/init.props", "<Project />")];
        string Hints(params (string, string)[] more)
        {
            var r = TestKit.DaSdk("generate", Config([.. both, .. more]));
            Assert.True(r.Code == 0, r.All);
            return string.Join('\n', r.Output.Replace("\r\n", "\n").Split('\n').Where(l => l.StartsWith("warn:", StringComparison.Ordinal)));
        }
        Assert.StartsWith("warn: company/teams/ops/BannedSymbols.init.txt: no file of company/ names it", Assert.Single(Hints(("teams/shop/init.props", Item)).Split('\n')));
        Assert.Equal("", Hints(("teams/shop/init.props", Item), ("teams/ops/init.props", Item)));
        // In single quotes too, a rule file as well.
        Assert.Equal("", Hints(("teams/shop/init.props", Item.Replace('"', '\'')), ("teams/ops/init.props", Item.Replace('"', '\'').Replace("</ItemGroup>", "<GlobalAnalyzerConfigFiles Include='$(MSBuildThisFileDirectory)init.globalconfig' /></ItemGroup>")), ("teams/ops/init.globalconfig", "is_global = true\nglobal_level = 20\n")));
        const string Ops = "<Project><ItemGroup><GlobalAnalyzerConfigFiles Include=\"$(MSBuildThisFileDirectory)init.globalconfig\" /></ItemGroup></Project>";
        // From another folder it is named with its own, with a slash or a backslash, or behind a property of the company's.
        foreach (var path in new[] { "$(MSBuildThisFileDirectory)teams/ops/", @"$(MSBuildThisFileDirectory)teams\ops\", @"$(MSBuildThisFileDirectory)other\..\teams\ops\", "$(_Ops)", "$(_Ops)/" })
            Assert.Equal((path, ""), (path, Hints(("teams/shop/init.props", Item), ("teams/ops/init.props", Ops), ("init.targets", Item.Replace("$(MSBuildThisFileDirectory)", path)))));
    }
}

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace DragoAnt.Build.Sdk.Tool.Tests;

/// <summary>The module Analyzers: packages by name, what they report, a company's own ones; the rule files of a level for tests; an .editorconfig that overrules a level.</summary>
public sealed class AnalyzerPackageTests : IDisposable
{
    readonly Scratch scratch = new();

    public void Dispose() => scratch.Dispose();

    const string Net10 = "<TargetFramework>net10.0</TargetFramework><GenerateDocumentationFile>false</GenerateDocumentationFile><NWB_TestingFramework>None</NWB_TestingFramework><NWB_TestsImplicitReferences>False</NWB_TestsImplicitReferences>";
    const string Strict = Net10 + "<TreatWarningsAsErrors>true</TreatWarningsAsErrors>";
    static readonly string Res = Path.Combine(TestKit.Root, "template", "__N__.Analyzers", "res");

    static string Named(string names) => $"<NWB_Analyzers>$(NWB_Analyzers);{names}</NWB_Analyzers>";
    static string Rules(int level, params string[] rules) => $"is_global = true\nglobal_level = {level}\n" + string.Concat(rules.Select(r => $"dotnet_diagnostic.{r}\n"));

    string Copy(params (string File, string Text)[] company)
    {
        var c = TestKit.Company(TestKit.Config(scratch, "c", [.. TestKit.Minimal, "module Analyzers on"]), company);
        var r = TestKit.DaSdk("generate", c);
        Assert.True(r.Code == 0, r.All);
        return c;
    }

    static string Codes(string output) => string.Join(" ", Regex.Matches(output, "(error|warning) ([A-Z]+[0-9]+)").Select(m => m.Value).Distinct().Order(StringComparer.Ordinal));

    /// <summary>What a build of one class reports, and whether it passes.</summary>
    static string Built(string c, string name, string shared, string code, string project = "App.csproj", string editorconfig = "")
    {
        var repo = RepositoryWinsTests.Repo(c, name, project, shared, "", "");
        File.WriteAllText(Path.Combine(repo, "Class1.cs"), code);
        File.WriteAllText(Path.Combine(repo, ".editorconfig"), "root = true\n" + editorconfig);
        var (exit, output) = ConsumerWinsTests.Run(repo, null, "build", project, "-nologo");
        return $"{(exit == 0 ? "passes" : "fails")} {Codes(output)}".Trim();
    }

    /// <summary>The analyzer packages a project references, with the versions central management or the reference has, and the files of res/.</summary>
    static string Evaluated(string c, string name, string shared, string project = "App.csproj", string items = "", string central = "", string properties = "")
    {
        var repo = RepositoryWinsTests.Repo(c, name, project, shared, "", properties, items, central);
        var o = ConsumerWinsTests.Run(repo, null, "msbuild", project, "-nologo", "-getItem:PackageReference,PackageVersion,EditorConfigFiles").Output;
        var all = JsonNode.Parse(o[o.IndexOf('{')..])!["Items"]!;
        var versions = all["PackageVersion"]!.AsArray().ToLookup(i => $"{i!["Identity"]}", i => $"{i!["Version"]}");
        var packages = all["PackageReference"]!.AsArray().Where(i => $"{i!["Identity"]}".Contains("Analyzer", StringComparison.Ordinal))
            .Select(i => $"{i!["Identity"]}={(i["Version"] is { } v ? v : string.Join("+", versions[$"{i["Identity"]}"]))}{($"{i["PrivateAssets"]}" == "all" ? "" : " public")}");
        var files = all["EditorConfigFiles"]!.AsArray().Select(i => $"{i!["Identity"]}".Replace('\\', '/').Split('/')[^1]).Where(f => Regex.IsMatch(f, @"\.(chosen|all)\.globalconfig$")).Select(f => f.Replace(".globalconfig", ""));
        return string.Join(" ", packages.Concat(files).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Nothing_is_there_until_a_name_and_each_name_brings_its_package_and_its_rules()
    {
        var c = Copy();
        Assert.Equal("", Evaluated(c, "none", Net10));
        var none = RepositoryWinsTests.Repo(c, "nothing", "App.csproj", Net10, "", "");
        Assert.DoesNotContain("Analyzer", ConsumerWinsTests.Run(none, null, "msbuild", "App.csproj", "-nologo", "-getItem:PackageReference,PackageVersion,EditorConfigFiles,AdditionalFiles,NWB_Analyzer").Output.Replace("AnalyzerConfig", "").Replace("NWB_Analyzer", ""));
        Assert.Equal("", ConsumerWinsTests.Evaluate(none, null, ["NWB_AnalyzerRules"], "App.csproj")["NWB_AnalyzerRules"]);

        const string Two = "IDisposable.chosen IDisposableAnalyzers=4.0.8 Meziantou.Analyzer=3.0.365 Meziantou.chosen";
        Assert.Equal(Two, Evaluated(c, "plain", Net10 + Named("Meziantou") + Named("idisposable")));
        Assert.Equal(Two, Evaluated(c, "central", Net10 + Named("Meziantou; IDisposable"), central: " "));
        Assert.Equal("Meziantou.Analyzer=3.0.365 Meziantou.chosen", Evaluated(c, "project", Net10, properties: Named("Meziantou")));
        Assert.Equal("Meziantou.Analyzer=3.0.365 Meziantou.all", Evaluated(c, "all", Net10 + Named("Meziantou") + "<NWB_AnalyzerRules>All</NWB_AnalyzerRules>"));
        // The repository has the last word: another version, off, a pin, a reference of its own.
        Assert.Equal("Meziantou.Analyzer=3.0.1 Meziantou.chosen", Evaluated(c, "version", Net10 + Named("Meziantou") + "<NWB_PackageVersion_MeziantouAnalyzer>3.0.1</NWB_PackageVersion_MeziantouAnalyzer>", central: " "));
        Assert.Equal("", Evaluated(c, "off", Net10 + Named("Meziantou") + "<NWB_PackageVersion_MeziantouAnalyzer>off</NWB_PackageVersion_MeziantouAnalyzer>"));
        Assert.Equal("Meziantou.Analyzer=3.0.2 Meziantou.chosen", Evaluated(c, "pin", Net10 + Named("Meziantou"), central: "<PackageVersion Include=\"Meziantou.Analyzer\" Version=\"3.0.2\" />"));
        Assert.Equal("Meziantou.Analyzer=3.0.3 public Meziantou.chosen", Evaluated(c, "own", Net10 + Named("Meziantou"), items: "<PackageReference Include=\"Meziantou.Analyzer\" Version=\"3.0.3\" />"));
        // NSubstitute is for tests, and the test stack brings the same package at the same version.
        Assert.Equal("", Evaluated(c, "ns", Net10 + Named("NSubstitute"), central: " "));
        Assert.Equal("NSubstitute.Analyzers.CSharp=1.0.17 NSubstitute.chosen", Evaluated(c, "ns-tests", Net10 + Named("NSubstitute"), "App.Tests.csproj", central: " "));
        Assert.Equal("NSubstitute.Analyzers.CSharp=1.0.17 NSubstitute.chosen", Evaluated(c, "ns-suite", Net10 + Named("NSubstitute") + "<NWB_TestsSuitePackage>Co.Suite</NWB_TestsSuitePackage>", "App.Tests.csproj", central: " "));
        var global = RepositoryWinsTests.Repo(c, "global", "App.csproj", Net10 + Named("Meziantou"), "", "", "", "<GlobalPackageReference Include=\"Meziantou.Analyzer\" Version=\"3.0.365\" />");
        Assert.Equal("", Codes(ConsumerWinsTests.Run(global, null, "restore", "App.csproj", "-nologo").Output).Replace("NU", "NU! "));
    }

    [Fact]
    public void An_unknown_name_and_an_unknown_choice_stop_the_build_with_the_names()
    {
        var c = Copy(("init.targets", Company));
        string Said(string name, string shared) => ConsumerWinsTests.Run(RepositoryWinsTests.Repo(c, name, "App.csproj", Net10 + shared, "", ""), null, "build", "App.csproj", "-nologo").Output;
        Assert.Contains("error NWBRULE002: NWB_Analyzers names Sonar, no analyzer of this SDK; the names: EFQueryTag, Threading, BannedApi, Meziantou, Roslynator, StyleCop, NSubstitute, IDisposable.", Said("name", Named("Meziantou;Sonar")));
        Assert.Contains("error NWBRULE003: NWB_AnalyzerRules='some' is no choice of rules; the values: chosen, all.", Said("choice", Named("Meziantou") + "<NWB_AnalyzerRules>some</NWB_AnalyzerRules>"));
    }

    const string Company = """
        <Project>
          <PropertyGroup>
            <NWB_QueryTagVersion Condition="'$(NWB_QueryTagVersion)'==''">1.4.0</NWB_QueryTagVersion>
          </PropertyGroup>
          <ItemGroup>
            <NWB_Analyzer Include="EFQueryTag" Package="Contoso.EF.QueryTag.Analyzers" Version="$(NWB_QueryTagVersion)" VersionProperty="NWB_QueryTagVersion"
                          For="production" With="Contoso.EntityFrameworkCore;Contoso.EntityFrameworkCore.Relational" />
          </ItemGroup>
        </Project>
        """;

    [Fact]
    public void A_companys_analyzer_goes_by_the_same_list_to_the_projects_it_is_for()
    {
        const string Ef = "<PackageReference Include=\"contoso.EntityFrameworkCore.relational\" Version=\"1.0.0\" />", Tag = "Contoso.EF.QueryTag.Analyzers=1.4.0";
        var c = Copy(("init.targets", Company));
        Assert.Equal(Tag, Evaluated(c, "ef", Net10 + Named("EFQueryTag"), items: Ef));
        Assert.Equal("", Evaluated(c, "no-ef", Net10 + Named("EFQueryTag"), items: "<PackageReference Include=\"Contoso.EntityFrameworkCoreX\" Version=\"1.0.0\" />"));
        Assert.Equal("", Evaluated(c, "tests", Net10 + Named("EFQueryTag"), "App.Tests.csproj", Ef));
        Assert.Equal("", Evaluated(c, "helper", Net10 + Named("EFQueryTag"), "App.TestsSuite.csproj", Ef));
        Assert.Equal("", Evaluated(c, "unnamed", Net10, items: Ef));
        Assert.Equal("", Evaluated(c, "off", Net10 + Named("EFQueryTag") + "<NWB_QueryTagVersion>off</NWB_QueryTagVersion>", items: Ef));

        // A family gives the version, and a list of the package's rules is loaded for chosen.
        var family = "<Project><ItemGroup><PackageVersion Include=\"Contoso.EF.QueryTag.Analyzers\" Version=\"2.0.0\" VersionProperty=\"X\" /></ItemGroup></Project>";
        var listed = Regex.Replace(Company, " Version=.*?VersionProperty=\"[^\"]*\"", " Rules=\"$(MSBuildThisFileDirectory)query-tag.chosen.globalconfig\"");
        (string, string)[] files = [("init.targets", listed), ("implicit-packages/query-tag.targets", family), ("query-tag.chosen.globalconfig", Rules(-1, "TAG001.severity = none"))];
        c = Copy(files);
        Assert.Equal("Contoso.EF.QueryTag.Analyzers=2.0.0 query-tag.chosen", Evaluated(c, "family", Net10 + Named("EFQueryTag"), items: Ef));
        Assert.Equal("Contoso.EF.QueryTag.Analyzers=2.0.0", Evaluated(c, "family-all", Net10 + Named("EFQueryTag") + "<NWB_AnalyzerRules>all</NWB_AnalyzerRules>", items: Ef));
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(c)!, "company", "query-tag.chosen.globalconfig"), Rules(5, "TAG001.severity = none"));
        Assert.Contains("company/query-tag.chosen.globalconfig: its global_level 5 is not between -99 and -1", TestKit.DaSdk("generate", c).Error);
    }

    /// <summary>MA0037 (an empty statement) is an error of the package, MA0047 (no namespace) a warning, and MA0016 off until somebody asks for it.</summary>
    const string Code = "public static class Class1 { public static int Get() { ; return 1; } public static System.Collections.Generic.List<int> All() => []; }\n";

    [Fact]
    public void A_named_analyzer_reports_what_a_level_chose_and_with_all_its_own_rules_as_warnings()
    {
        var c = Copy(("teams/quiet.props", TestKit.Values(("NWB_X", "1"))), ("teams/quiet.globalconfig", Rules(40, "MA0047.severity = none")),
            ("teams/payments.props", $"<Project><PropertyGroup>{Named("Meziantou")}</PropertyGroup></Project>"), ("teams/payments.globalconfig", Rules(40, "MA0047.severity = warning")),
            ("teams/web.globalconfig", Rules(40, "MA0037.severity = error")));
        Assert.Equal("passes", Built(c, "alone", Strict + Named("Meziantou;Threading;Roslynator;StyleCop;BannedApi;IDisposable"), Code));
        Assert.Equal("passes warning MA0047", Built(c, "warning", Strict + "<NWB_Team>payments</NWB_Team>", Code));
        Assert.Equal("fails error MA0037", Built(c, "error", Strict + "<NWB_Team>web</NWB_Team>" + Named("Meziantou"), Code));
        var all = Built(c, "all", Strict + Named("Meziantou") + "<NWB_AnalyzerRules>all</NWB_AnalyzerRules>", Code);
        Assert.Matches("^passes warning MA.*MA0037.* warning MA0047", all);
        Assert.Matches("^passes .*warning SA", Built(c, "all-stylecop", Strict + Named("StyleCop") + "<NWB_AnalyzerRules>all</NWB_AnalyzerRules>", Code));
    }

    /// <summary>The compiler takes WarningsNotAsErrors over the error of a rule file for a rule that is a warning by default (MA0047), so no list names a promoted rule.</summary>
    [Fact]
    public void What_somebody_made_an_error_stays_one_and_the_highest_file_says_so()
    {
        var c = Copy(("init.globalconfig", Rules(10, "MA0047.severity = error", "CA1305.severity = suggestion")), ("teams/lower.globalconfig", Rules(40, "MA0047.severity = warning")), ("teams/web.globalconfig", Rules(9 + 31, "MA0016.severity = warning")));
        const string Text = "public static class Class1 { static string Text(int number) => number.ToString(); public static string Get() => Text(1); }\n";
        string Of(string name, string shared, string editorconfig = "") => string.Join(" ", Built(c, name, shared, Text, editorconfig: editorconfig).Split(' ').Chunk(2).Select(p => string.Join(' ', p))).Replace("NWBRULE004", "");
        var mine = Named("Meziantou");
        Assert.Contains("error MA0047", Of("no-team", Strict + mine));
        Assert.Contains("error MA0047", Of("same", Strict + mine + "<NWB_Team>web</NWB_Team>"));
        Assert.Contains("warning MA0047", Of("lower", Strict + mine + "<NWB_Team>lower</NWB_Team>"));
        Assert.Contains("error MA0047", Of("promoted", Net10 + mine + "<NWB_Team>lower</NWB_Team><WarningsAsErrors>CS1;MA0047</WarningsAsErrors>"));
        const string Set = "<NWB_MicrosoftRules>recommended</NWB_MicrosoftRules>";
        c = Copy(("init.globalconfig", Rules(10)));
        Assert.Equal("passes warning CA1050 warning CA1305", Of("set", Strict + Set));
        Assert.Equal("fails error CA1305 warning CA1050", Of("set-promoted", Strict + Set + "<WarningsAsErrors>CA1305,CS1</WarningsAsErrors>"));
        // dotnet format takes a rule of WarningsNotAsErrors for one that is off and fixes nothing: its design-time build has no such list.
        var format = RepositoryWinsTests.Repo(c, "format", "App.csproj", Strict + Set + mine, "", "");
        string Listed(string design) => ConsumerWinsTests.Run(format, null, "msbuild", "App.csproj", "-nologo", "-t:Restore;AddGlobalAnalyzerConfigForPackage_MicrosoftCodeAnalysisNetAnalyzers;_NWB_AnalyzersAreWarnings", "-p:DesignTimeBuild=" + design, "-getProperty:WarningsNotAsErrors").Output;
        Assert.Matches("CA1305.*MA0047", Listed("false"));
        Assert.DoesNotMatch("CA1305|MA0047", ConsumerWinsTests.Run(format, null, "msbuild", "App.csproj", "-nologo", "-t:AddGlobalAnalyzerConfigForPackage_MicrosoftCodeAnalysisNetAnalyzers;_NWB_AnalyzersAreWarnings", "-p:WarningsAsErrors=CA1305%3BMA0047", "-getProperty:WarningsNotAsErrors").Output);
        Assert.DoesNotMatch("CA1305|MA0047", Listed("true"));
        // Another file with a name like Microsoft's is no file of the set.
        var repo = RepositoryWinsTests.Repo(c, "two-files", "App.csproj", Strict + Set, "", "", "<EditorConfigFiles Include=\"analysislevel_custom.globalconfig\" />");
        File.WriteAllText(Path.Combine(repo, "analysislevel_custom.globalconfig"), Rules(50, "CA1707.severity = warning"));
        File.WriteAllText(Path.Combine(repo, "Class1.cs"), Text);
        Assert.Equal("warning CA1050 warning CA1305", Codes(ConsumerWinsTests.Run(repo, null, "build", "App.csproj", "-nologo").Output));
        // Without a global_level only a file named .globalconfig is 100; any other is 0, below an error at 40.
        repo = RepositoryWinsTests.Repo(c, "no-level", "App.csproj", Strict + mine, "", "", "<GlobalAnalyzerConfigFiles Include=\"strict.globalconfig;defaults.globalconfig\" />");
        File.WriteAllText(Path.Combine(repo, "strict.globalconfig"), Rules(40, "MA0047.severity = error"));
        File.WriteAllText(Path.Combine(repo, "defaults.globalconfig"), "is_global = true\ndotnet_diagnostic.MA0047.severity = warning\n");
        File.WriteAllText(Path.Combine(repo, "Class1.cs"), Text);
        Assert.Contains("error MA0047", Codes(ConsumerWinsTests.Run(repo, null, "build", "App.csproj", "-nologo").Output));
    }

    /// <summary>The switch is for the families of packages a repository references itself.</summary>
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void An_analyzer_keeps_its_version_when_the_package_families_are_off(string central)
    {
        const string Off = Net10 + "<NWB_ImplicitPackageVersions>False</NWB_ImplicitPackageVersions>";
        var repo = RepositoryWinsTests.Repo(Copy(("init.globalconfig", Rules(10, "MA0047.severity = warning"))), "off", "App.csproj", Off + Named("Meziantou"), "", "", central: central);
        File.WriteAllText(Path.Combine(repo, "Class1.cs"), "public static class Class1 { }\n");
        var (exit, output) = ConsumerWinsTests.Run(repo, null, "build", "App.csproj", "-nologo");
        Assert.True(exit == 0, output);
        Assert.Equal("warning MA0047", Codes(output));
    }

    [Fact]
    public void The_banned_lists_of_the_levels_are_read_and_a_missing_one_is_said()
    {
        var c = Copy(("init.globalconfig", Rules(10, "RS0030.severity = error")), ("BannedSymbols.init.txt", "P:System.DateTime.Now;Use TimeProvider\n"),
            ("teams/shop/payments.props", TestKit.Values(("NWB_X", "1"))), ("teams/shop/BannedSymbols.payments.txt", "M:System.Guid.NewGuid;Use Ids\n"), ("teams/shop/BannedSymbols.init.txt", "M:System.Environment.Exit(System.Int32);Use Results\n"));
        const string Uses = "namespace A;\npublic static class Class1 { public static object Now() => System.DateTime.Now; public static object Id() => System.Guid.NewGuid(); public static void End() => System.Environment.Exit(1); }\n";
        string Of(string name, string shared)
        {
            var repo = RepositoryWinsTests.Repo(c, name, "App.csproj", Net10 + Named("BannedApi") + shared, "", "");
            File.WriteAllText(Path.Combine(repo, "Class1.cs"), Uses);
            var output = ConsumerWinsTests.Run(repo, null, "build", "App.csproj", "-nologo").Output;
            return string.Join(" ", Regex.Matches(output, "error RS0030: .*?(Use [A-Za-z]+)|has no list").Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Value).Distinct().Order(StringComparer.Ordinal));
        }
        Assert.Equal("Use TimeProvider", Of("no-team", ""));
        Assert.Equal("Use Ids Use Results Use TimeProvider", Of("team", "<NWB_Team>payments</NWB_Team>"));
        c = Copy();
        File.Delete(Path.Combine(Path.GetDirectoryName(c)!, "company", "BannedSymbols.init.txt"));
        Assert.Equal("has no list", Of("empty", ""));
    }

    [Fact]
    public void The_rule_lists_are_of_the_pinned_versions()
    {
        var targets = File.ReadAllText(Path.Combine(Res, "..", "Analyzers.targets")) + File.ReadAllText(Path.Combine(Res, "../../__N__.ImplicitPackages/families/testing.targets"));
        var names = Regex.Matches(targets, @"<__P__Analyzer Include=""([A-Z]\w+)"" Package=""([^""]+)"" .*?VersionProperty=""([^""]+)""").Select(m => (Name: m.Groups[1].Value, Package: m.Groups[2].Value, Version: Regex.Match(targets, $@"<{m.Groups[3].Value} [^>]*>([^<]+)<").Groups[1].Value)).ToList();
        Assert.Equal(7, names.Count);
        foreach (var (name, package, version) in names)
        {
            foreach (var mode in new[] { "chosen", "all" })
                Assert.True(File.ReadLines(Path.Combine(Res, $"{name}.{mode}.globalconfig")).First().StartsWith($"# {package} {version}, written by", StringComparison.Ordinal), $"{name}.{mode}.globalconfig is not of {package} {version}: sh tools/analyzer-rules.sh {name}");
            var rules = Regex.Matches(File.ReadAllText(Path.Combine(Res, name + ".chosen.globalconfig")), @"dotnet_diagnostic\.(\w+)\.severity = none").Select(m => m.Groups[1].Value).ToList();
            Assert.True(rules.Count > 0 && rules.Distinct().Count() == rules.Count, name);
        }
        Assert.Equal(14, Directory.GetFiles(Res, "*.globalconfig").Length);
    }

    /// <summary>The analyzer comes to App.Tests from App.Dal, as its package does with PrivateAssets=none.</summary>
    [Fact]
    public void A_rule_file_for_tests_counts_in_test_projects_and_their_helpers_alone()
    {
        var c = Copy(("init.globalconfig", Rules(10, "MA0047.severity = warning", "CS0168.severity = warning", "CS0219.severity = warning")), ("init.tests.globalconfig", Rules(11, "MA0047.severity = none")),
            ("teams/shop/init.tests.globalconfig", Rules(21, "CS0168.severity = none")),
            ("teams/shop/payments.props", "<Project />"), ("teams/shop/payments.tests.globalconfig", Rules(41, "CS0219.severity = none")));
        var repo = RepositoryWinsTests.Repo(c, "repo", "App.Dal.csproj", Net10 + "<TreatWarningsAsErrors>false</TreatWarningsAsErrors><NWB_Team>payments</NWB_Team>", "", "", "<PackageReference Include=\"Meziantou.Analyzer\" Version=\"3.0.365\" PrivateAssets=\"none\" />");
        const string Bad = "public static class NAME { public static void Main() { int declared; int assigned = 1; } }\n";
        void Move(string project, string text)
        {
            var dir = Directory.CreateDirectory(Path.Combine(repo, project)).FullName;
            File.WriteAllText(Path.Combine(dir, project + ".csproj"), text);
            File.WriteAllText(Path.Combine(dir, "Class1.cs"), Bad.Replace("NAME", project.Replace(".", "")));
        }
        var dal = File.ReadAllText(Path.Combine(repo, "App.Dal.csproj"));
        foreach (var f in Directory.GetFiles(repo, "*.csproj").Append(Path.Combine(repo, "Class1.cs"))) File.Delete(f);
        Move("App.Dal", dal);
        foreach (var project in new[] { "App.Tests", "App.TestsSuite" })
        {
            Move(project, "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><ProjectReference Include=\"../App.Dal/App.Dal.csproj\" /></ItemGroup></Project>");
            var output = ConsumerWinsTests.Run(repo, null, "build", $"{project}/{project}.csproj", "-nologo", "-v:n", "--no-incremental").Output;
            string Of(string p) => Codes(string.Join("\n", Regex.Replace(output, "MA00(?!47)[0-9]+", "").Split('\n').Where(l => l.Contains($"{p}{Path.DirectorySeparatorChar}Class1.cs", StringComparison.Ordinal))));
            Assert.Equal((project, "warning CS0168 warning CS0219 warning MA0047", ""), (project, Of("App.Dal"), Of(project)));
            Assert.Contains("meziantou.analyzer", ConsumerWinsTests.Run(repo, null, "msbuild", $"{project}/{project}.csproj", "-nologo", "-t:ResolvePackageAssets;ResolveLockFileAnalyzers", "-getItem:Analyzer").Output);
        }
    }

    [Theory]
    [InlineData("init.tests.globalconfig", 10, "company/init.tests.globalconfig: its global_level 10 does not win over company/init.globalconfig; write 'global_level = 11'")]
    [InlineData("teams/shop/init.tests.globalconfig", 40, "company/teams/shop/payments.globalconfig: its global_level 40 does not win over company/teams/shop/init.tests.globalconfig; write 'global_level = 41'")]
    [InlineData("teams/shop/init.tests.globalconfig", 19, "company/teams/shop/init.tests.globalconfig: its global_level 19 does not win over company/teams/shop/init.globalconfig; write 'global_level = 21'")]
    [InlineData("teams/shop/payments.tests.globalconfig", 30, "company/teams/shop/payments.tests.globalconfig: its global_level 30 does not win over company/teams/shop/payments.globalconfig; write 'global_level = 41'")]
    [InlineData("teams/web.tests.globalconfig", 41, "company/teams/web.tests.globalconfig: no team has that name")]
    [InlineData("teams/shop/init.tests.globalconfig", 21, null)]
    public void Generate_refuses_a_rule_file_for_tests_on_a_wrong_level(string file, int level, string? reason)
    {
        var c = TestKit.Company(TestKit.Config(scratch, "c", TestKit.Minimal), ("init.globalconfig", Rules(10)), ("teams/shop/init.globalconfig", Rules(20)), ("teams/shop/payments.globalconfig", Rules(40)), (file, Rules(level)));
        var r = TestKit.DaSdk("generate", c);
        Assert.Equal(reason == null ? 0 : 1, r.Code);
        if (reason != null) Assert.Contains(reason, r.Error);
    }

    [Fact]
    public void An_editorconfig_that_sets_a_rule_of_a_level_is_named_with_its_lines()
    {
        var c = Copy(("init.globalconfig", Rules(10, "CS0168.severity = warning", "CA1305.severity = error")));
        string Of(string name, string editorconfig, string shared = "")
        {
            var repo = RepositoryWinsTests.Repo(c, name, "App.csproj", Net10 + shared, "", "");
            File.WriteAllText(Path.Combine(repo, ".editorconfig"), "root = true\n[*.cs]\nindent_size = 4\n" + editorconfig);
            var output = ConsumerWinsTests.Run(repo, null, "build", "App.csproj", "-nologo").Output;
            return Regex.Match(output, @"\.editorconfig : (\w+ NWBRULE004): .*?wins over it: (.*?)\. Fix") is { Success: true } m ? $"{m.Groups[1].Value}: {m.Groups[2].Value}" : Codes(output);
        }
        Assert.Equal("", Of("clean", "dotnet_diagnostic.CA1000.severity = none\n# dotnet_diagnostic.CA1305.severity = none\n"));
        Assert.Equal("warning NWBRULE004: dotnet_diagnostic.CA1305.severity = none, dotnet_diagnostic.cs0168.severity=error", Of("set", "dotnet_diagnostic.CA1305.severity = none\ndotnet_diagnostic.CA1000.severity = none\n  dotnet_diagnostic.cs0168.severity=error\n"));
        Assert.Equal("", Of("silenced", "dotnet_diagnostic.CA1305.severity = none\n", "<NoWarn>NWBRULE004</NoWarn>"));
    }
}

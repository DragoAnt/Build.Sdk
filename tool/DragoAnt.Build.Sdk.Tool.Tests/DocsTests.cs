namespace DragoAnt.Build.Sdk.Tool.Tests;

/// <summary>Sdk/docs: codes.md and properties.md, of the SDK alone.</summary>
public sealed class DocsTests : IDisposable
{
    readonly Scratch scratch = new();

    public void Dispose() => scratch.Dispose();

    static readonly string[] Copy = [.. TestKit.Minimal, "help-url https://docs.northwind.example/sdk/codes.html", "module EF off", "rename IsStableBranchRegex NWB_StableBranches"];

    (string Codes, string Properties) Pages()
    {
        var c = TestKit.Config(scratch, "c", Copy);
        Assert.Equal(0, TestKit.DaSdk("generate", c).Code);
        return (TestKit.Read(c, "docs/codes.md"), TestKit.Read(c, "docs/properties.md"));
    }

    [Fact]
    public void The_help_fits_80_columns() =>
        Assert.DoesNotContain(TestKit.DaSdk("--help").Output.Split('\n'), l => l.TrimEnd('\r').Length > 80);

    [Fact]
    public void A_renamed_property_has_its_name_in_every_message_and_page()
    {
        var c = TestKit.Config(scratch, "c", [.. TestKit.Minimal, "rename DeferredVersion NWB_VersionLater", "rename Team NWB_Squad"]);
        Assert.Equal(0, TestKit.DaSdk("generate", c).Code);
        var text = string.Concat(TestKit.Files(TestKit.Gen(c)).Where(f => !f.EndsWith("Sdk.props", StringComparison.Ordinal)).Select(f => TestKit.Read(c, f)));
        Assert.Contains("%3CNWB_VersionLater&gt;false%3C/NWB_VersionLater&gt;", text);
        Assert.DoesNotMatch(@"NWB_(DeferredVersion|Team)(?![A-Za-z0-9_])", text);
        Assert.Empty(Shape.Problems(Config.Load(c)));
        TestKit.Edit(Path.Combine(TestKit.Gen(c), "Northwind.Build.Core", "Core.targets"), "%3CNWB_VersionLater&gt;false", "%3CNWB_DeferredVersion&gt;false");
        Assert.Contains(Shape.Problems(Config.Load(c)), p => p.Contains("NWBVER008: the text closes <NWB_VersionLater>, which it does not open"));
    }

    [Fact]
    public void Every_code_and_property_of_a_copy_is_there_in_its_names_and_nothing_it_leaves_out()
    {
        var (codes, properties) = Pages();
        Assert.Contains("\n### NWBVER001\n\n**`Version` is declared in the project**\n\n`NWBVER001` (warning) — the csproj declares `<Version>`", codes);
        Assert.Contains("**Silence:** `<NoWarn>$(NoWarn);NWBVER007</NoWarn>`", codes);
        Assert.Contains("| <a id=\"NWB_Branch\"></a>`NWB_Branch` | set |", properties);
        Assert.Contains("`NWB_StableBranches`", properties);
        foreach (var module in new[] { "Core", "GitLab", "CiMetadata", "Packaging", "Testing" }) Assert.Contains($"\n## {module}\n", properties);
        Assert.DoesNotContain("NWB_IsStableBranchRegex", properties);
        foreach (var page in new[] { codes, properties })
        {
            Assert.DoesNotContain("NWBEF0", page);
            Assert.DoesNotContain("NWB_Module_EF", page);
            Assert.DoesNotMatch(@"\]\(\.\./", page);
            foreach (var n in TestKit.Kit.OwnNames()) Assert.DoesNotContain(n, page, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void The_page_names_the_analyzers_the_copy_has()
    {
        string Row(string name, params string[] more)
        {
            var c = TestKit.Config(scratch, name, [.. TestKit.Minimal, "module Analyzers on", .. more]);
            Assert.Equal(0, TestKit.DaSdk("generate", c).Code);
            return TestKit.Read(c, "docs/properties.md").Split('\n').Single(l => l.Contains("`NWB_Analyzers` |"));
        }
        Assert.Contains("`StyleCop`, `NSubstitute` (test projects), `IDisposable`", Row("all"));
        Assert.Contains("`StyleCop`, `IDisposable`", Row("none", "module Testing off"));
    }

    [Fact]
    public void The_code_reference_of_the_kit_is_the_one_a_run_writes()
    {
        var c = TestKit.OwnCopy(scratch);
        // Below it stands the check of the kit's own company/, as each company writes its own.
        const string own = "\n## Checks of the published package\n";
        Assert.True(File.ReadAllText(Path.Combine(TestKit.Root, "docs", "reference", "codes.md")).Replace("\r\n", "\n").Split(own)[0] == TestKit.Read(c, "docs/codes.md"),
            "docs/reference/codes.md is not what the kit writes: sh tools/da-sdk.sh generate sdk.yml, and copy Sdk/docs/codes.md there, above '## Checks of the published package'");
    }
}

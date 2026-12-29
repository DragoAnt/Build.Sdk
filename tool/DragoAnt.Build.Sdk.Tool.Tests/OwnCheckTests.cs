using System.Text.RegularExpressions;

namespace DragoAnt.Build.Sdk.Tool.Tests;

/// <summary>A check of the company's has a code of its own: the SDK's checks stay as they are.</summary>
public sealed class OwnCheckTests : IDisposable
{
    readonly Scratch scratch = new();

    public void Dispose() => scratch.Dispose();

    static string Check(string target, string kind, string code, string when = "'$(MSBuildProjectName)'!=''") =>
        $"<Target Name=\"{target}\" BeforeTargets=\"Restore;Build;CoreCompile\"><{kind} Code=\"{code}\" Condition=\"{when}\" Text=\"company text\" /></Target>";

    TestKit.Result Generate(string name, string company, params string[] lines)
    {
        var c = TestKit.Config(scratch, name, [.. TestKit.Minimal, .. lines]);
        Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(c)!, "company"));
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(c)!, "company", "init.targets"), $"<Project>{company}</Project>");
        return TestKit.DaSdk("generate", c);
    }

    string Gen(string name, string file) => File.ReadAllText(Path.Combine(scratch.Path, name, "Sdk", file));

    [Theory]
    [InlineData("", "a code no company file raises")]
    [InlineData("<!-- <Error Code=\"NWBVER001\" Text=\"off\" /> -->", "a commented check")]
    [InlineData("<Target Name=\"T\"><Error Code=\"NWBOWN001\" Text=\"x\" /></Target>", "a code of the company's own")]
    public void A_check_of_the_companys_own_changes_nothing(string company, string why)
    {
        var r = Generate("c", company);
        Assert.True(r.Code == 0, why + ": " + r.All);
        var plain = Generate("plain", "");
        Assert.True(plain.Code == 0, plain.All);
        Assert.Equal(Gen("plain", "Northwind.Build.Core/Core.targets"), Gen("c", "Northwind.Build.Core/Core.targets"));
    }

    [Theory]
    [InlineData("init.targets", "company/init.targets:1")]
    [InlineData("sub/c.targets", "company/sub/c.targets:1")]
    [InlineData("teams/payments.targets", "company/teams/payments.targets:1")]
    public void A_check_with_a_code_of_the_SDK_is_refused(string file, string where)
    {
        foreach (var code in new[] { "NWBVER001", "NWBVER004" })
        {
            var c = TestKit.Company(TestKit.Config(scratch, "c", TestKit.Minimal), ("teams/payments.props", "<Project />"), (file, $"<Project>{Check("Ours", "Warning", code)}</Project>"));
            var r = TestKit.DaSdk("generate", c);
            Assert.Equal(1, r.Code);
            Assert.Contains($"{where}: raises {code}, a code of the SDK, whose check stays; give yours a code of its own, or switch the feature of the SDK's off in sdk.yml", r.Error);
        }
    }

    [Fact]
    public void A_script_may_name_a_code_of_the_SDK()
    {
        var c = TestKit.Company(TestKit.Config(scratch, "c", TestKit.Minimal), ("tool.ps1", "# NWBVER001 is the SDK's.\nFail 'NWBVER001' \"text\"\n"));
        Assert.Equal(0, TestKit.DaSdk("generate", c).Code);
        Assert.Single(Regex.Matches(TestKit.Read(c, "docs/codes.md"), "(?m)^### NWBVER001"));
    }

    [Fact]
    public void A_check_the_copy_left_out_is_the_companys_alone()
    {
        var r = Generate("c", Check("Own", "Error", "NWBPRE001"), "feature Core.PrereleaseCheck off");
        Assert.True(r.Code == 0, r.All);
    }

    [Fact]
    public void The_versions_without_central_package_management()
    {
        var r = Generate("c", "");
        Assert.True(r.Code == 0, r.All);
        var repo = ConsumerWinsTests.Repo(Path.Combine(scratch.Path, "c", "sdk.yml"), "repo", []);
        var got = ConsumerWinsTests.Run(repo, null, "msbuild", "Probe.csproj", "-nologo", "-getItem:PackageVersion");
        Assert.True(got.Code == 0, got.Output);
        Assert.DoesNotContain("\"Identity\": \"Microsoft.EntityFrameworkCore\"", got.Output);
    }
}

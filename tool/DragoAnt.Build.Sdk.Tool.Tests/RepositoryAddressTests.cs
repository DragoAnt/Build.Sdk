using System.Diagnostics;

namespace DragoAnt.Build.Sdk.Tool.Tests;

/// <summary>What a package says of its repository, whose address comes from the git remote or from the CI: nothing the project does not publish, and never a login.</summary>
public sealed class RepositoryAddressTests : IDisposable
{
    readonly Scratch scratch = new();

    public void Dispose() => scratch.Dispose();

    const string Private = "https://github.com/secret-org/private-repo", Page = "https://example.com/product", Off = "<PublishRepositoryUrl>false</PublishRepositoryUrl>";

    static readonly string[] Names = ["RepositoryUrl", "RepositoryBranch", "PackageProjectUrl", "PackageReleaseNotes"];

    static void Git(string dir, params string[] args)
    {
        using var p = Process.Start(new ProcessStartInfo("git", args) { WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true })!;
        var error = p.StandardError.ReadToEndAsync();
        p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        Assert.True(p.ExitCode == 0, error.Result);
    }

    [Fact]
    public void A_package_names_the_repository_only_when_the_project_publishes_it()
    {
        var c = TestKit.OwnCopy(scratch);
        var rows = new List<string>();
        void Row(string name, string remote, string set, Dictionary<string, string>? ci, string want, string below = "")
        {
            var dir = ConsumerWinsTests.Repo(c, "repo" + rows.Count, [("IsPackable", "true")], set);
            var props = Path.Combine(dir, "Directory.Build.props");
            File.WriteAllText(props, File.ReadAllText(props).Replace("</Project>", $"<PropertyGroup>{below}</PropertyGroup></Project>"));
            Git(dir, "init", "-q");
            Git(dir, "remote", "add", "origin", remote);
            var got = ConsumerWinsTests.Run(dir, ci, ["msbuild", "Probe.csproj", "-nologo", "-t:DASDK_ResolvePackageUrls", .. Names.Select(n => "-getProperty:" + n)]).Output;
            var values = string.Join(" ", got.Contains('{') ? System.Text.Json.Nodes.JsonNode.Parse(got[got.IndexOf('{')..(got.LastIndexOf('}') + 1)])!["Properties"]!.AsObject().Select(p => p.Value!.ToString()).Select(v => v.Length == 0 ? "-" : v) : [got]);
            rows.Add(values == want ? "" : $"{name}: '{values}' instead of '{want}'");
        }
        Dictionary<string, string> Ci(string server) => new() { ["GITHUB_ACTIONS"] = "true", ["GITHUB_RUN_ID"] = "24000000001", ["GITHUB_RUN_NUMBER"] = "7", ["GITHUB_SERVER_URL"] = server, ["GITHUB_REPOSITORY"] = "secret-org/private-repo", ["GITHUB_REF"] = "refs/heads/feat/x", ["GITHUB_REF_NAME"] = "feat/x", ["GITHUB_REF_TYPE"] = "branch" };

        Row("published", Private + ".git", "", null, $"- - {Private} {Private}/releases");
        Row("not published", Private + ".git", Off, null, "- - - -");
        Row("not published, a page of its own", Private + ".git", Off + $"<PackageProjectUrl>{Page}</PackageProjectUrl>", null, $"- - {Page} -");
        Row("not published, by an empty line", Private + ".git", "<PublishRepositoryUrl />", null, "- - - -");
        Row("not published, on a CI", Private + ".git", Off, Ci("https://github.com"), "- - - -");
        Row("not published, an address of its own", Private + ".git", Off + "<RepositoryUrl>https://github.com/org/public</RepositoryUrl>", Ci("https://github.com"), "https://github.com/org/public - https://github.com/org/public https://github.com/org/public/releases");
        const string Own = $"<RepositoryUrl>{Private}</RepositoryUrl><repositorybranch>feat/x</repositorybranch>", Kept = $"{Private} feat/x {Private} {Private}/releases";
        Row("not published, the CI's address in the csproj", Private + ".git", Off + Own, Ci("https://github.com"), Kept);
        Row("the same on a developer machine", Private + ".git", Off + Own, null, Kept);
        Row("not published, the CI's address below the import", Private + ".git", Off, Ci("https://github.com"), Kept, Own);
        Row("not published, the CI's address under a condition that is false", Private + ".git", Off + "<RepositoryUrl Condition=\"'x'=='y'\">" + Private + "</RepositoryUrl>", Ci("https://github.com"), "- - - -");
        Row("a login in the remote", "https://jane:s3cret@github.com/secret-org/private-repo.git", "", null, $"- - {Private} {Private}/releases");
        Row("a login in the CI's address", Private + ".git", "", Ci("https://jane@corp.example:s3cret@github.com"), $"{Private} feat/x {Private} {Private}/releases");
        Row("a login in the project", Private + ".git", "<RepositoryUrl>https://jane:s3cret@github.com/secret-org/private-repo</RepositoryUrl>", null, $"{Private} - {Private} {Private}/releases");
        Assert.True(rows.All(r => r.Length == 0), string.Join("\n", rows.Where(r => r.Length > 0)));
    }

    /// <summary>A project that says its repository stays private is not asked for an address.</summary>
    [Theory]
    [InlineData(Off, "")]
    [InlineData("", "DASDKPACK001")]
    public void A_private_repository_is_no_missing_address(string set, string code)
    {
        var dir = ConsumerWinsTests.Repo(TestKit.OwnCopy(scratch), "repo", [("IsPackable", "true")], set + "<Authors>Jane Doe</Authors><PackageLicenseExpression>MIT</PackageLicenseExpression><Description>One.</Description>");
        var o = ConsumerWinsTests.Run(dir, null, "msbuild", "Probe.csproj", "-nologo", "-t:_DASDK_CheckPackage", "-p:DASDK_IsDevEnv=False").Output;
        Assert.True(code.Length == 0 ? !o.Contains("PACK001", StringComparison.Ordinal) : o.Contains("error " + code, StringComparison.Ordinal), o);
    }
}

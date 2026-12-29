namespace DragoAnt.Build.Sdk.Tool.Tests;

/// <summary>CHANGES.md of a copy: da-sdk changes, what da-sdk test says of the file, and the package that carries it.</summary>
public sealed class ChangesTests : IDisposable
{
    readonly Scratch scratch = new();

    public void Dispose() => scratch.Dispose();

    static string At(string config, string file) => Path.Combine(Path.GetDirectoryName(config)!, file);

    static void Write(string config, string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(config, file))!);
        File.WriteAllText(At(config, file), text);
    }

    static string Read(string config) => File.ReadAllText(At(config, "CHANGES.md")).Replace("\r\n", "\n");

    static void Commit(string config, params string[] tags)
    {
        var dir = Path.GetDirectoryName(config)!;
        TestKit.Git(dir, "add", "-A");
        TestKit.Git(dir, "commit", "-q", "--allow-empty", "-m", "a");
        foreach (var tag in tags) TestKit.Git(dir, "tag", tag);
    }

    /// <summary>A copy in a folder of its repository, released as 1.0.0 and now 1.1.0: the teams plain, shop/web and shop/checkout/pay.</summary>
    string Copy(string remote = "")
    {
        var root = scratch.Dir("repo");
        TestKit.Git(root, "init", "-q");
        if (remote.Length > 0) TestKit.Git(root, "remote", "add", "origin", remote);
        var c = TestKit.Company(TestKit.Config(scratch, "repo/build", TestKit.Minimal), ("init.props", "<Project>\n</Project>\n"),
            ("teams/plain.props", "<Project><!-- plain --></Project>\n"), ("teams/shop/web.props", "<Project><!-- web --></Project>\n"), ("teams/shop/checkout/pay.props", "<Project><!-- pay --></Project>\n"), ("scripts/a.ps1", "one\ntwo\nthree\n"));
        Write(c, "Directory.Version.props", "<Project>\n  <PropertyGroup>\n    <VersionPrefix>1.1.0</VersionPrefix>\n  </PropertyGroup>\n</Project>\n");
        Commit(c, "pkg/0.9.0", "pkg/0.10.0");
        Commit(c, "pkg/1.0.0", "pkg/1.1.0-beta.1");
        return c;
    }

    static string Changes(string config, int code, params string[] more)
    {
        var r = TestKit.DaSdk(["changes", config, .. more]);
        Assert.True(r.Code == code, r.All);
        return r.Output.Replace("\r\n", "\n");
    }

    [Fact]
    public void Each_file_is_listed_under_who_gets_it()
    {
        var c = Copy();
        Write(c, "company/teams/shop/web.analyzers.props", "<Project />");
        Commit(c);
        foreach (var file in new[] { "company/teams/shop/web.tests.globalconfig", "company/teams/shop/BannedSymbols.web.txt", "company/teams/shop/init.targets", "company/teams/shop/lost/a.txt", "company/teams/shop/checkout/init.props", "company/teams/init.props", "Sdk/Sdk.props", "Sdk/Northwind.Build.Core/res/teams/web.props", "docs/a.md" })
            Write(c, file, "new " + file);
        File.Delete(At(c, "company/scripts/a.ps1"));
        File.AppendAllText(c, "# more\n");
        Assert.Equal("""
            from pkg/1.0.0 to 1.1.0, what is not committed included

            Everyone
              Sdk/Sdk.props
              company/scripts/a.ps1
              company/teams/init.props
              sdk.yml

            Teams in shop
              company/teams/shop/init.targets
              company/teams/shop/lost/a.txt

            Teams in shop/checkout
              company/teams/shop/checkout/init.props

            Team web
              company/teams/shop/BannedSymbols.web.txt
              company/teams/shop/web.analyzers.props
              company/teams/shop/web.tests.globalconfig

            CHANGES.md: no heading '## 1.1.0'; --write adds it

            """.Replace("\r\n", "\n"), Changes(c, 1));
        Write(c, "CHANGES.md", "## 1.1.0\n\n### Team web\n\n- New.\n");
        Assert.EndsWith("\nCHANGES.md: 1.1.0 has no section 'Teams in shop'; --write adds it\nCHANGES.md: 1.1.0 has no section 'Teams in shop/checkout'; --write adds it\nnotice: 1.1.0 has no section 'Everyone', and 4 file(s) of everyone changed; that is right when no repository sees it\n", Changes(c, 1));
    }

    [Fact]
    public void A_file_that_only_moved_does_not_count_but_a_team_in_another_folder_does()
    {
        var c = Copy();
        Write(c, "CHANGES.md", "# Changes\n\n## [1.1.0](https://example.com) - 2026-01-01\n");
        File.Move(At(c, "company/scripts/a.ps1"), At(c, "company/scripts/b.ps1"));
        Assert.Equal("from pkg/1.0.0 to 1.1.0, what is not committed included\n\n", Changes(c, 0));
        Assert.StartsWith("from pkg/0.9.0 to 1.1.0", Changes(c, 0, "--from", "pkg/0.9.0"));
        File.Move(At(c, "company/teams/plain.props"), At(c, "company/teams/shop/plain.props"));
        Assert.Contains("\n\nTeam plain\n  company/teams/shop/: it was in company/teams/\n\nCHANGES.md: 1.1.0 has no section 'Team plain'", Changes(c, 1));
    }

    [Theory]
    [InlineData("git@gitlab.example.com:group/sdk.git", "https://gitlab.example.com/group/sdk/-/compare/pkg/1.0.0...pkg/1.1.0")]
    [InlineData("https://user:secret@github.com/contoso/sdk.git", "https://github.com/contoso/sdk/compare/pkg/1.0.0...pkg/1.1.0")]
    [InlineData("ssh://git@code.example.com:2222/group/sdk", "https://code.example.com/group/sdk/-/compare/pkg/1.0.0...pkg/1.1.0")]
    [InlineData("../elsewhere", null)]
    public void Write_adds_what_is_missing_once_and_leaves_the_text(string remote, string? link)
    {
        var c = Copy(remote);
        Write(c, "CHANGES.md", "# Changes\n\nA word before.\n\n## 1.0.0\n\n### Team gone\n\n- The first.\n");
        Write(c, "company/teams/shop/web.props", "<Project></Project>\n");
        var start = "# Changes\n\nA word before.\n\n" + (link == null ? "## 1.1.0" : $"## [1.1.0]({link})");
        const string web = "### Team web\n\n<!-- Write here what changes, in place of this comment. Changed since pkg/1.0.0:\ncompany/teams/shop/web.props\n-->\n", end = "\n## 1.0.0\n\n### Team gone\n\n- The first.\n";
        Changes(c, 0, "--write");
        Assert.Equal($"{start}\n\n**Affected teams:** `web`\n\n{web}{end}", Read(c));
        Changes(c, 0, "--write");
        Assert.Equal($"{start}\n\n**Affected teams:** `web`\n\n{web}{end}", Read(c));

        File.WriteAllText(At(c, "CHANGES.md"), Read(c).Replace(web, "### Team web\n\n- **New.**\n"));
        Write(c, "company/teams/shop/checkout/init.props", "<Project />\n");
        Changes(c, 0, "--write");
        Assert.Equal($"{start}\n\n**Affected teams:** `pay`, `web`\n\n### Teams in shop/checkout\n\nTeams: `pay`\n\n<!-- Write here what changes, in place of this comment. Changed since pkg/1.0.0:\ncompany/teams/shop/checkout/init.props\n-->\n\n### Team web\n\n- **New.**\n{end}", Read(c));
    }

    [Fact]
    public void A_new_file_starts_with_everyone_and_the_package_carries_it()
    {
        var c = Copy();
        Write(c, "company/init.props", "<Project>\n  <PropertyGroup>\n    <ManufacturerName>Northwind</ManufacturerName>\n  </PropertyGroup>\n</Project>\n");
        Assert.Contains("CHANGES.md: created; da-sdk generate puts it into the package", Changes(c, 0, "--write"));
        Assert.StartsWith("# Changes of Northwind.Build.Sdk\n\n## 1.1.0\n\n**Affected teams:** all\n\n### Everyone\n\n<!-- Write here", Read(c));
        var r = TestKit.DaSdk("generate", c);
        Assert.True(r.Code == 0, r.All);
        r = TestKit.DaSdk("pack", c);
        Assert.True(r.Code == 0, r.All);
        using var zip = System.IO.Compression.ZipFile.OpenRead(r.Output.Trim());
        using var packed = new StreamReader(Assert.Single(zip.Entries, e => e.Name == "CHANGES.md").Open());
        Assert.Equal(Read(c), packed.ReadToEnd().Replace("\r\n", "\n"));
        var off = TestKit.Config(scratch, "off", [.. TestKit.Minimal, "module Packaging off"]);
        Write(off, "CHANGES.md", "# Changes\n");
        r = TestKit.DaSdk("generate", off);
        Assert.True(r.Code == 0, r.All);
        Assert.DoesNotContain("PackageChanges", TestKit.Read(off, "Northwind.Build.Sdk.csproj"));
    }

    [Fact]
    public void Without_a_release_the_command_asks_for_the_start()
    {
        var c = Copy();
        TestKit.Git(Path.GetDirectoryName(c)!, "tag", "-d", "pkg/0.9.0", "pkg/0.10.0", "pkg/1.0.0");
        var r = TestKit.DaSdk("changes", c);
        Assert.Equal(1, r.Code);
        Assert.Contains("no tag of a stable version is reachable from HEAD: git fetch --tags, or name the start with --from", r.Error);
        Assert.Contains("--from: git knows no 'nowhere'", TestKit.DaSdk("changes", c, "--from", "nowhere").Error);
    }

    [Fact]
    public void Test_reads_the_file()
    {
        var c = Copy();
        string[] Problems(string version) => [.. DragoAnt.Build.Sdk.Tool.Changes.Problems(Config.Load(c, checkFiles: false), version)];
        const string good = "# Changes\n\n## 1.1.0\n\n**Affected teams:** `pay`, `plain`, `web`\n\n### Teams in shop\n\nTeams: `pay`, `web`\n\n- **Breaking:** new.\n\n### Team plain\n\n- New.\n\n## [1.0.0](https://example.com)\n\n### Team gone\n\n- The first.\n";
        Write(c, "CHANGES.md", good);
        Assert.Empty(Problems("1.1.0"));
        Assert.Empty(Problems("0.0.0-ci.7"));
        Assert.Equal(["CHANGES.md:3: the first version is 1.1.0, and the package is 1.2.0"], Problems("1.2.0"));

        Write(c, "CHANGES.md", good.Replace("`pay`, `plain`, `web`", "`plain`").Replace("Teams: `pay`, `web`\n\n- **Breaking:** new.\n", "<!-- Write here what changes, in place of this comment. Changed since a:\nb\n-->\n").Replace("Team plain\n\n- New.", "Team gone\n\n- New.").Replace("### Team gone\n\n- The first.", "### Web\n\n## 1.0.5\n"));
        Assert.Equal(["CHANGES.md:3: 1.1.0: 'Teams in shop' still has the list of files; write what changes in its place", "CHANGES.md:3: 1.1.0: 'Teams in shop' lacks the line 'Teams: `pay`, `web`'; da-sdk changes --write sets it",
            "CHANGES.md:3: 1.1.0: 'Team gone' is no team or folder of teams; a section is 'Everyone', 'Teams in <folder>' or 'Team <team>'",
            "CHANGES.md:3: 1.1.0 lacks the line '**Affected teams:** `pay`, `web`'; da-sdk changes --write sets it",
            "CHANGES.md:17: 1.0.0: 'Web' is no team or folder of teams; a section is 'Everyone', 'Teams in <folder>' or 'Team <team>'", "CHANGES.md:17: 1.0.0: 'Web' is empty; write what changes, or delete it",
            "CHANGES.md:21: 1.0.5 stands below 1.0.0; the newest version is on top"], Problems("1.1.0"));
    }
}

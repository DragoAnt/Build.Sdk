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
        Assert.Contains("\n\nTeam plain\n  company/teams/shop/plain.props (was company/teams/plain.props)\n\nCHANGES.md: 1.1.0 has no section 'Team plain'", Changes(c, 1));
    }

    /// <summary>Every step commits and tags, so each case starts from the one before.</summary>
    [Fact]
    public void A_move_counts_where_somebody_gets_something_else()
    {
        var c = Copy();
        Write(c, "company/teams/shop/init.props", "<Project><!-- shop --></Project>\n");
        Write(c, "company/teams/store/kiosk.props", "<Project><!-- kiosk --></Project>\n");
        Commit(c, "v1.0.1");
        string After(string tag, params (string From, string To)[] moves)
        {
            foreach (var (from, to) in moves)
                if (to.Length == 0) File.Delete(At(c, from)); else File.Move(At(c, from), At(c, to));
            var o = Changes(c, 1);
            Commit(c, tag);
            return string.Join("\n", o.Split('\n').Skip(2).TakeWhile(l => !l.StartsWith("CHANGES.md", StringComparison.Ordinal) && !l.StartsWith("notice", StringComparison.Ordinal))).Trim();
        }
        Assert.Equal("Teams in shop\n  company/teams/shop/init.props (now company/teams/store/init.props)\n\nTeams in store\n  company/teams/store/init.props (was company/teams/shop/init.props)", After("v1.0.2", ("company/teams/shop/init.props", "company/teams/store/init.props")));
        Assert.Equal("Team booth\n  company/teams/store/booth.props (was company/teams/store/kiosk.props)\n\nTeam kiosk\n  company/teams/store/kiosk.props (now company/teams/store/booth.props)", After("v1.0.3", ("company/teams/store/kiosk.props", "company/teams/store/booth.props")));
        Assert.Equal("Team plain\n  company/teams/plain.props", After("v1.0.4", ("company/teams/plain.props", "")));
        Assert.Equal("Everyone\n  company/shared.props (was company/init.props)", After("v1.0.5", ("company/init.props", "company/shared.props")));
    }

    /// <summary>A new team is in the lists of the copy; for everyone else nothing changes.</summary>
    [Fact]
    public void A_new_team_is_a_change_of_that_team_alone()
    {
        var c = Copy();
        Write(c, "company/init.props", "<Project>\n  <PropertyGroup>\n    <ManufacturerName>Northwind</ManufacturerName>\n  </PropertyGroup>\n</Project>\n");
        Assert.Equal(0, TestKit.DaSdk("generate", c).Code);
        Commit(c, "v1.0.1");
        Write(c, "company/teams/shop/new.props", "<Project>\n  <PropertyGroup>\n    <NWB_Fresh Condition=\"'$(NWB_Fresh)'==''\">1</NWB_Fresh>\n  </PropertyGroup>\n</Project>\n");
        Assert.Equal(0, TestKit.DaSdk("generate", c).Code);
        Assert.Equal("from v1.0.1 to 1.1.0, what is not committed included\n\nTeam new\n  company/teams/shop/new.props\n\nCHANGES.md: no heading '## 1.1.0'; --write adds it\n", Changes(c, 1));
    }

    [Fact]
    public void Write_changes_no_line_of_a_person_that_starts_as_its_own()
    {
        var c = Copy();
        const string text = "- One.\n\nTeams: please read this.\n\n**Affected teams:** see above.\n";
        Write(c, "company/teams/shop/init.props", "<Project />\n");
        Write(c, "CHANGES.md", "# Changes\n\n## 1.1.0\n\n### Teams in shop\n\n" + text);
        Changes(c, 0, "--write");
        Assert.Equal("# Changes\n\n## 1.1.0\n\n**Affected teams:** `pay`, `web`\n\n### Teams in shop\n\nTeams: `pay`, `web`\n\n" + text, Read(c));
        Write(c, "CHANGES.md", Read(c).Replace("Teams: `pay`, `web`", "Teams: read this."));
        Changes(c, 0, "--write");
        Assert.Contains("\n\nTeams: `pay`, `web`\n\nTeams: read this.\n", Read(c));
    }

    [Theory]
    [InlineData("git@gitlab.example.com:group/sdk.git", "https://gitlab.example.com/group/sdk/-/compare/pkg/1.0.0...pkg/1.1.0")]
    [InlineData("https://user:secret@github.com/contoso/sdk.git", "https://github.com/contoso/sdk/compare/pkg/1.0.0...pkg/1.1.0")]
    [InlineData("https://jane@contoso.example:made-up-token@github.com/contoso/sdk.git", "https://github.com/contoso/sdk/compare/pkg/1.0.0...pkg/1.1.0")]
    [InlineData("https://gitlab.example.com:8443/group/sdk", "https://gitlab.example.com:8443/group/sdk/-/compare/pkg/1.0.0...pkg/1.1.0")]
    [InlineData("https://github.com/contoso/sdk?token=made-up-token", null)]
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

        File.AppendAllText(At(c, "CHANGES.md"), "\n- It is made with DragoAnt.Build.Sdk.\n");
        r = TestKit.DaSdk("generate", c);
        Assert.Equal(2, r.Code);
        Assert.Matches(@"the kit's names are left in the package:\s+CHANGES\.md:\d+: - It is made with", r.Error);
        File.Delete(At(c, "CHANGES.md"));
        File.AppendAllText(c, "feature:\n  Packaging.Changes: off\n");
        Assert.EndsWith("CHANGES.md: created\n", Changes(c, 0, "--write"));
    }

    [Fact]
    public void A_later_version_is_no_start()
    {
        var c = Copy();
        Commit(c, "pkg/2.0.0", "other/1.1.1");
        Assert.StartsWith("from pkg/1.0.0 to 1.1.0", Changes(c, 1));
    }

    [Fact]
    public void The_version_is_no_comment()
    {
        var c = Copy();
        Write(c, "Directory.Version.props", "<Project>\n  <PropertyGroup>\n    <!-- <VersionPrefix>1.0.0</VersionPrefix> -->\n    <VersionPrefix>1.1.0</VersionPrefix>\n  </PropertyGroup>\n</Project>\n");
        Assert.Equal("1.1.0", Pack.VersionOf(Path.GetDirectoryName(c)!));
    }

    [Fact]
    public void A_version_that_is_released_has_to_be_raised_first()
    {
        var c = Copy();
        Commit(c, "pkg/1.1.0");
        var r = TestKit.DaSdk("changes", c);
        Assert.Equal(1, r.Code);
        Assert.Contains("1.1.0 is released already, as pkg/1.1.0: raise the VersionPrefix in Directory.Version.props first", r.Error);
    }

    /// <summary>With an index git cannot read, no new file would be listed.</summary>
    [Fact]
    public void A_git_that_fails_stops_the_command()
    {
        var c = Copy();
        File.WriteAllText(Path.Combine(scratch.Path, "repo", ".git", "index"), "broken");
        var r = TestKit.DaSdk("changes", c);
        Assert.Equal(1, r.Code);
        Assert.Contains("git add -N . fails", r.Error);
    }

    [Fact]
    public void Code_is_no_heading_and_a_v_is_no_part_of_the_version()
    {
        var c = Copy();
        const string text = "# Changes\n\n## [v1.0.0](https://example.com)\n\n### Everyone\n\n````sh\n## 9.9.9\n```\n### Nobody\n````\n\n```a``` is code in a line.\n\n### Team pay\n";
        Write(c, "CHANGES.md", text);
        Assert.Equal(["CHANGES.md:3: 1.0.0: 'Team pay' is empty; write what changes, or delete it", "CHANGES.md:3: 1.0.0 lacks the line '**Affected teams:** all'; da-sdk changes --write sets it"], DragoAnt.Build.Sdk.Tool.Changes.Problems(Config.Load(c, checkFiles: false), "1.0.0"));
        Changes(c, 0, "--write");
        Assert.Equal("# Changes\n\n## 1.1.0\n\n**Affected teams:** none\n\n" + text["# Changes\n\n".Length..], Read(c));
    }

    [Fact]
    public void Write_keeps_the_bytes_of_the_text()
    {
        var c = Copy();
        const string text = "# Änderungen\r\n\r\n## 1.0.0\r\n\r\n- Größer.\r\n";
        File.WriteAllText(At(c, "CHANGES.md"), text, new System.Text.UTF8Encoding(true));
        Changes(c, 0, "--write");
        var bytes = File.ReadAllBytes(At(c, "CHANGES.md"));
        Assert.Equal([0xEF, 0xBB, 0xBF, (byte)'#'], bytes[..4]);
        Assert.Equal(text.Replace("## 1.0.0", "## 1.1.0\r\n\r\n**Affected teams:** none\r\n\r\n## 1.0.0"), File.ReadAllText(At(c, "CHANGES.md")));
        bytes = System.Text.Encoding.Latin1.GetBytes(text);
        File.WriteAllBytes(At(c, "CHANGES.md"), bytes);
        Assert.Contains("CHANGES.md is no UTF-8 text", TestKit.DaSdk("changes", c, "--write").Error);
        Assert.Equal(bytes, File.ReadAllBytes(At(c, "CHANGES.md")));
    }

    [Fact]
    public void Without_a_release_the_command_asks_for_the_start()
    {
        var c = Copy();
        TestKit.Git(Path.GetDirectoryName(c)!, "tag", "-d", "pkg/0.9.0", "pkg/0.10.0", "pkg/1.0.0");
        var r = TestKit.DaSdk("changes", c);
        Assert.Equal(1, r.Code);
        Assert.Contains("no tag of a stable version up to 1.1.0 is reachable from HEAD: git fetch --tags, or name the start with --from", r.Error);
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
        const string gone = "## 1.1.0\n\n**Affected teams:** `plain`, `web`\n\n### Team plain\n\n- **Breaking:** it is `web` now.\n\n### Team web\n\n- New.\n";
        File.Move(At(c, "company/teams/plain.props"), At(c, "plain.props"));
        Write(c, "CHANGES.md", gone);
        Assert.Empty(Problems("1.1.0"));
        Commit(c, "pkg/1.1.0");
        Assert.Empty(Problems("1.1.0"));
        Write(c, "CHANGES.md", gone.Replace("plain", "plane"));
        Assert.Equal("CHANGES.md:1: 1.1.0: 'Team plane' is no team, and none that pkg/1.0.0 had", Assert.Single(Problems("1.1.0")));
        // A CI job's clone has no older tag.
        var folder = Path.GetDirectoryName(c)!;
        TestKit.Git(folder, "tag", "kept", "pkg/1.0.0");
        TestKit.Git(folder, "tag", "-d", "pkg/0.9.0", "pkg/0.10.0", "pkg/1.0.0");
        Assert.Empty(Problems("1.1.0"));
        TestKit.Git(folder, "tag", "pkg/1.0.0", "kept");
        File.Move(At(c, "plain.props"), At(c, "company/teams/plain.props"));

        Write(c, "CHANGES.md", good.Replace("`pay`, `plain`, `web`", "`plain`").Replace("Teams: `pay`, `web`\n\n- **Breaking:** new.\n", "<!-- Write here what changes, in place of this comment. Changed since a:\nb\n-->\n").Replace("Team plain\n\n- New.", "Team gone\n\n- New.").Replace("### Team gone\n\n- The first.", "### Web\n\n## 1.0.5\n"));
        Assert.Equal(["CHANGES.md:3: 1.1.0: 'Teams in shop' still has the list of files; write what changes in its place", "CHANGES.md:3: 1.1.0: 'Teams in shop' lacks the line 'Teams: `pay`, `web`'; da-sdk changes --write sets it",
            "CHANGES.md:3: 1.1.0: 'Team gone' is no team, and none that pkg/1.0.0 had",
            "CHANGES.md:3: 1.1.0 lacks the line '**Affected teams:** `gone`, `pay`, `web`'; da-sdk changes --write sets it",
            "CHANGES.md:17: 1.0.0: 'Web' is no team or folder of teams; a section is 'Everyone', 'Teams in <folder>' or 'Team <team>'", "CHANGES.md:17: 1.0.0: 'Web' is empty; write what changes, or delete it",
            "CHANGES.md:21: 1.0.5 stands below 1.0.0; the newest version is on top"], Problems("1.1.0"));
    }
}

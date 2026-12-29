using System.Text.RegularExpressions;

namespace DragoAnt.Build.Sdk.Tool;

/// <summary>
/// CHANGES.md beside the configuration: what each version of the copy changes, in sections for everyone, for the teams in a folder and for one team; the package carries
/// it (Generator.WritePackage). da-sdk changes lists the files changed since a release by section, names what is missing, and adds it with --write; a person writes the
/// text. da-sdk test reads the file (Problems).
/// </summary>
internal static class Changes
{
    public const string FileName = "CHANGES.md";
    const string Everyone = "Everyone", TeamsIn = "Teams in ", TeamIs = "Team ", Affected = "**Affected teams:** ", TeamsLine = "Teams: ", Placeholder = "<!-- Write here what changes, in place of this comment.";

    sealed record Section(string Name, List<string> Lines);
    sealed record Entry(string Version, string Heading, int Line, List<string> Lines, List<Section> Sections);

    static readonly Regex Heading = new(@"^## \[?(?<v>[0-9]+(?:\.[0-9]+){1,3})(?:\](?:\([^)]*\))?)?(?:\s.*)?$");
    static readonly Regex Release = new(@"^(?<prefix>(?:.*[^0-9.])?)(?<v>[0-9]{1,9}\.[0-9]{1,9}\.[0-9]{1,9})$");

    public static int Run(string configPath, string? from, bool write, TextWriter output)
    {
        var config = Config.Load(configPath, checkFiles: false);
        var version = Pack.VersionOf(config.Directory);
        var tree = TeamTree.Of(config);
        from = From(config, from);
        output.WriteLine($"from {from} to {version}, what is not committed included");
        var changed = Changed(config, tree, from).GroupBy(f => f.Section, f => f.File).OrderBy(g => Order(g.Key)).ToDictionary(g => g.Key, g => g.Order(StringComparer.Ordinal).ToList());
        foreach (var (section, files) in changed) output.WriteLine($"\n{section}\n{string.Join("\n", files.Select(f => "  " + f))}");
        output.WriteLine();

        var (before, entries) = Read(config);
        var entry = entries.FirstOrDefault(e => e.Version == version);
        var missing = changed.Keys.Where(s => entry == null || s != Everyone && entry.Sections.All(e => e.Name != s)).ToList();
        if (write)
        {
            if (entry == null)
            {
                entry = new Entry(version, Link(config, from, version) is { } link ? $"## [{version}]({link})" : $"## {version}", 0, [], []);
                entries.Insert(entries.FindIndex(e => Older(e.Version, version)) is >= 0 and var at ? at : entries.Count, entry);
                output.WriteLine($"{FileName}: added {version}");
            }
            foreach (var name in missing)
            {
                var after = entry.Sections.FindIndex(s => Order(s.Name).CompareTo(Order(name)) > 0);
                entry.Sections.Insert(after < 0 ? entry.Sections.Count : after, new Section(name, ["", $"{Placeholder} Changed since {from}:", .. changed[name], "-->", ""]));
                output.WriteLine($"{FileName}: added '{name}' to {version}");
            }
            Set(entry.Lines, Affected, AffectedBy(tree, entry));
            foreach (var section in entry.Sections.Where(s => s.Name.StartsWith(TeamsIn, StringComparison.Ordinal))) Set(section.Lines, TeamsLine, Names(Below(tree, section.Name)));
            if (Write(config, before, entries)) output.WriteLine($"{FileName}: created; da-sdk generate puts it into the package");
        }
        else if (entry == null) output.WriteLine($"{FileName}: no heading '## {version}'; --write adds it");
        else foreach (var name in missing) output.WriteLine($"{FileName}: {version} has no section '{name}'; --write adds it");
        if (changed.TryGetValue(Everyone, out var all) && entry?.Sections.All(s => s.Name != Everyone) == true) output.WriteLine($"notice: {version} has no section '{Everyone}', and {all.Count} file(s) of everyone changed; that is right when no repository sees it");
        return write || entry != null && missing.Count == 0 ? 0 : 1;
    }

    static (int, string) Order(string section) => (section == Everyone ? 0 : section.StartsWith(TeamsIn, StringComparison.Ordinal) ? 1 : 2, section);

    static (int Code, string Out) Git(Config config, params string[] args) => Migrate.Git(config.Directory, args);

    static string From(Config config, string? from)
    {
        if (from != null) return Git(config, "rev-parse", "--quiet", "--verify", "--end-of-options", from).Code == 0 ? from : throw new ConfigException($"--from: git knows no '{from}'");
        return Git(config, "tag", "--merged", "HEAD").Out.Split('\n', StringSplitOptions.TrimEntries).Select(t => Release.Match(t)).Where(m => m.Success).MaxBy(m => Version.Parse(m.Groups["v"].Value))?.Value
            ?? throw new ConfigException("no tag of a stable version is reachable from HEAD: git fetch --tags, or name the start with --from");
    }

    /// <summary>The files changed since then, and each team that is in another folder: it has other folders above it.</summary>
    static IEnumerable<(string Section, string File)> Changed(Config config, TeamTree tree, string from)
    {
        // On an index of its own that knows the new files too, git sees a move nobody has staged.
        var index = Path.Combine(Path.GetTempPath(), "da-sdk-index-" + Guid.NewGuid().ToString("N"));
        try
        {
            var own = Path.Combine(config.Directory, Git(config, "rev-parse", "--git-path", "index").Out.Trim());
            if (File.Exists(own)) File.Copy(own, index);
            Migrate.Git(config.Directory, null, ["add", "-N", "."], index);
            var r = Migrate.Git(config.Directory, null, ["diff", "-M", "--name-status", "-z", "--relative", from, "--", "company", GeneratedFolder.Name, Path.GetFileName(config.File)], index);
            if (r.Code != 0) throw new ConfigException($"git diff {from} fails");
            var parts = new Queue<string>(r.Out.Split('\0', StringSplitOptions.RemoveEmptyEntries));
            while (parts.TryDequeue(out var status))
            {
                var path = parts.Dequeue();
                if (status[0] is 'R' or 'C') path = parts.Dequeue();
                // The lists of the teams follow from company/teams/.
                if (status != "R100" && !Regex.IsMatch(path, $"^{GeneratedFolder.Name}/[^/]+/res/teams/")) yield return (SectionOf(tree, path), path);
            }
        }
        finally { File.Delete(index); }
        var before = Git(config, "ls-tree", "-r", "--name-only", "-z", from, "--", "company").Out.Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(f => f["company/".Length..]).ToList();
        // In the layout of 11.0 no team was in a folder.
        if (before.Any(f => f.StartsWith("chapters/", StringComparison.Ordinal))) yield break;
        var then = new TeamTree(before);
        foreach (var team in tree.Teams)
            if (then.Teams.FirstOrDefault(t => t.Name == team.Name) is { } old && old.Folder != team.Folder) yield return (TeamIs + team.Name, $"company/teams/{team.Folder}: it was in company/teams/{old.Folder}");
    }

    /// <summary>A file with the name of a team beside the team's is the team's, another one of the nearest folder above it that has teams, else everyone's.</summary>
    static string SectionOf(TeamTree tree, string path)
    {
        const string root = "company/teams/";
        if (!path.StartsWith(root, StringComparison.Ordinal)) return Everyone;
        var (folder, name) = (path[root.Length..(path.LastIndexOf('/') + 1)], path[(path.LastIndexOf('/') + 1)..]);
        if (tree.Teams.Where(t => t.Folder == folder && $".{name}".Contains($".{t.Name}.", StringComparison.Ordinal)).MaxBy(t => t.Name.Length) is { } team) return TeamIs + team.Name;
        while (folder.Length > 0 && !tree.Teams.Any(t => t.Folder.StartsWith(folder, StringComparison.Ordinal))) folder = folder[..(folder.TrimEnd('/').LastIndexOf('/') + 1)];
        return folder.Length > 0 ? TeamsIn + folder.TrimEnd('/') : Everyone;
    }

    static IEnumerable<string> Below(TeamTree tree, string section) => tree.Teams.Where(t => section == TeamIs + t.Name || section.StartsWith(TeamsIn, StringComparison.Ordinal) && t.Folder.StartsWith(section[TeamsIn.Length..] + "/", StringComparison.Ordinal)).Select(t => t.Name);

    static string Names(IEnumerable<string> teams) => string.Join(", ", teams.Distinct().Order(StringComparer.Ordinal).Select(t => $"`{t}`")) is { Length: > 0 } names ? names : "none";

    static string AffectedBy(TeamTree tree, Entry entry) => entry.Sections.Any(s => s.Name == Everyone) ? "all" : Names(entry.Sections.SelectMany(s => Below(tree, s.Name)));

    /// <summary>The line that starts so, right under its heading.</summary>
    static void Set(List<string> lines, string start, string value)
    {
        var at = lines.FindIndex(l => l.StartsWith(start.TrimEnd(), StringComparison.Ordinal));
        if (at >= 0) lines[at] = start + value;
        else lines.InsertRange(0, lines.Count > 0 && lines[0].Length == 0 ? ["", start + value] : ["", start + value, ""]);
    }

    static (List<string> Before, List<Entry> Entries) Read(Config config)
    {
        var (before, entries) = (new List<string>(), new List<Entry>());
        var number = 0;
        foreach (var line in File.Exists(config.FullPath(FileName)) ? File.ReadAllLines(config.FullPath(FileName)) : [$"# Changes of {config.PackageId}", ""])
        {
            number++;
            if (Heading.Match(line) is { Success: true } m) entries.Add(new Entry(m.Groups["v"].Value, line, number, [], []));
            else if (entries.Count > 0 && line.StartsWith("### ", StringComparison.Ordinal)) entries[^1].Sections.Add(new Section(line[4..].Trim(), []));
            else (entries.Count == 0 ? before : entries[^1].Sections.Count == 0 ? entries[^1].Lines : entries[^1].Sections[^1].Lines).Add(line);
        }
        return (before, entries);
    }

    /// <summary>Whether the file is new.</summary>
    static bool Write(Config config, List<string> before, List<Entry> entries)
    {
        var path = config.FullPath(FileName);
        var old = File.Exists(path) ? File.ReadAllText(path) : null;
        var lines = new List<string>();
        foreach (var block in entries.SelectMany(e => e.Sections.Select(s => s.Lines.Prepend("### " + s.Name)).Prepend(e.Lines.Prepend(e.Heading))).Prepend(before))
        {
            if (lines.Count > 0 && lines[^1].Trim().Length > 0) lines.Add("");
            lines.AddRange(block);
        }
        File.WriteAllText(path, string.Join(old?.Contains("\r\n", StringComparison.Ordinal) == true ? "\r\n" : "\n", lines.Append("")).TrimEnd() + (old?.Contains("\r\n", StringComparison.Ordinal) == true ? "\r\n" : "\n"));
        return old == null;
    }

    static bool Older(string a, string b) => Version.TryParse(a, out var x) && Version.TryParse(b.Split('-')[0], out var y) && x < y;

    /// <summary>The comparison of the two tags on GitHub or GitLab, by the address of the remote origin.</summary>
    static string? Link(Config config, string from, string version)
    {
        var remote = Regex.Match(Git(config, "remote", "get-url", "origin").Out.Trim(), @"^(?:https?://(?:[^@/]*@)?(?<host>[^/]+)/|ssh://(?:[^@/]*@)?(?<host>[^/:]+)(?::[0-9]+)?/|[^@/:]+@(?<host>[^/:]+):)(?<path>.+?)(?:\.git)?/?$");
        if (!remote.Success || Release.Match(from) is not { Success: true } tag || tag.Groups["v"].Value == version) return null;
        var host = remote.Groups["host"].Value;
        var gitLab = host.Contains("gitlab", StringComparison.OrdinalIgnoreCase) || !host.Contains("github", StringComparison.OrdinalIgnoreCase) && config.Ci.Contains("gitlab");
        return $"https://{host}/{remote.Groups["path"].Value}{(gitLab ? "/-" : "")}/compare/{from}...{tag.Groups["prefix"].Value}{version}";
    }

    /// <summary>What is wrong with the file. A package that is no release is on the way to the VersionPrefix beside the configuration. Teams change, so only the newest version has to name those of today.</summary>
    public static IEnumerable<string> Problems(Config config, string packageVersion)
    {
        var tree = TeamTree.Of(config);
        var entries = Read(config).Entries;
        var version = !packageVersion.Contains('-') ? packageVersion.Split('+')[0] : File.Exists(config.FullPath("Directory.Version.props")) ? Pack.VersionOf(config.Directory) : null;
        if (entries.Count == 0) yield return $"{FileName}: no heading '## <version>'";
        else if (version != null && entries[0].Version != version) yield return $"{FileName}:{entries[0].Line}: the first version is {entries[0].Version}, and the package is {version}";
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var at = $"{FileName}:{entry.Line}: {entry.Version}";
            if (i > 0 && !Older(entry.Version, entries[i - 1].Version)) yield return $"{at} stands below {entries[i - 1].Version}; the newest version is on top";
            foreach (var section in entry.Sections)
            {
                if (section.Name != Everyone && (i == 0 ? !Below(tree, section.Name).Any() : !Regex.IsMatch(section.Name, $"^({TeamsIn}|{TeamIs})."))) yield return $"{at}: '{section.Name}' is no team or folder of teams; a section is '{Everyone}', '{TeamsIn}<folder>' or '{TeamIs}<team>'";
                var text = string.Join("\n", section.Lines.Where(l => !l.StartsWith(TeamsLine, StringComparison.Ordinal)));
                if (text.Contains(Placeholder, StringComparison.Ordinal)) yield return $"{at}: '{section.Name}' still has the list of files; write what changes in its place";
                else if (Inventory.StripComments(text).Trim().Length == 0) yield return $"{at}: '{section.Name}' is empty; write what changes, or delete it";
                if (i == 0 && section.Name.StartsWith(TeamsIn, StringComparison.Ordinal) && !section.Lines.Contains(TeamsLine + Names(Below(tree, section.Name)))) yield return $"{at}: '{section.Name}' lacks the line '{TeamsLine}{Names(Below(tree, section.Name))}'; da-sdk changes --write sets it";
            }
            if (i == 0 && !entry.Lines.Contains(Affected + AffectedBy(tree, entry))) yield return $"{at} lacks the line '{Affected}{AffectedBy(tree, entry)}'; da-sdk changes --write sets it";
        }
    }
}

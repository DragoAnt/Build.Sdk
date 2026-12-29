using System.Text.RegularExpressions;

namespace DragoAnt.Build.Sdk.Tool;

/// <summary>A team: its name, and its folder below company/teams/, empty or with a slash at the end.</summary>
internal sealed record Team(string Name, string Folder);

/// <summary>
/// The folders of company/teams/, to any depth. A team is a .props file with any name but init, and a build loads it with the .targets beside it
/// (Sdk.props of the template). The rest is what these import, the init.* of a folder by custom: the tool only looks whether they do.
/// </summary>
internal sealed class TeamTree
{
    /// <summary>What stands beside a team; a team needs the first.</summary>
    public const string Props = ".props", Targets = ".targets", Rules = ".globalconfig", TestsRules = ".tests.globalconfig";
    const string Root = "teams/", Allowed = "^[a-z0-9._-]+$";
    static readonly Regex LevelFile = new(@"^teams/(?<folder>(?:[^/]+/)*)(?<name>[^/.][^/]*?)(?<kind>\.tests\.globalconfig|\.globalconfig|\.props|\.targets)$", RegexOptions.IgnoreCase);

    readonly HashSet<string> paths;
    readonly List<(string Path, string Folder, string Name, string Kind)> files;

    /// <summary>Of the paths of files, relative to company/.</summary>
    public TeamTree(IEnumerable<string> paths)
    {
        // The files of rules that 11.1 had are no teams (OldLayout.Rules).
        this.paths = paths.Where(p => p.StartsWith(Root, StringComparison.OrdinalIgnoreCase) && !p.EndsWith(".analyzers.props", StringComparison.OrdinalIgnoreCase)).ToHashSet(StringComparer.Ordinal);
        files = this.paths.Select(p => (Path: p, Match: LevelFile.Match(p))).Where(f => f.Match.Success).Select(f => (f.Path, f.Match.Groups["folder"].Value, f.Match.Groups["name"].Value, f.Match.Groups["kind"].Value)).OrderBy(f => f.Path, StringComparer.Ordinal).ToList();
        Teams = files.Where(f => f.Name != "init" && f.Kind is Props).Select(f => new Team(f.Name, f.Folder)).Distinct().OrderBy(t => t.Name, StringComparer.Ordinal).ToList();
    }

    public static TeamTree Of(Config config) => new(!Directory.Exists(Path.Combine(config.CompanyFolder, "teams")) ? []
        : Tree.Files(Path.Combine(config.CompanyFolder, "teams")).Select(f => Config.Normal(Path.GetRelativePath(config.CompanyFolder, f))));

    public IReadOnlyList<Team> Teams { get; }

    /// <summary>The files a build loads for the team by its name.</summary>
    public IEnumerable<string> Files(Team team, params string[] kinds) => kinds.Select(k => Root + team.Folder + team.Name + k).Where(paths.Contains);

    /// <summary>The files of a team or a folder that do not import the init file above them, nearest first, and the line that does. It can be on purpose.</summary>
    public IEnumerable<(string File, string Line)> WithoutFolder(Config config)
    {
        foreach (var kind in new[] { Props, Targets })
        {
            var folders = files.Where(f => f.Name == "init" && f.Kind == kind).Select(f => f.Folder).ToHashSet(StringComparer.Ordinal);
            foreach (var (folder, name) in Teams.Select(t => (t.Folder, t.Name)).Concat(folders.Select(f => (f, "init"))).OrderBy(f => f.Item1 + f.Item2, StringComparer.Ordinal))
            {
                var above = Enumerable.Range(0, folder.Count(c => c == '/') + 1).Skip(name == "init" ? 1 : 0).Select(n => (Up: n, Folder: string.Concat(folder.Split('/', StringSplitOptions.RemoveEmptyEntries).SkipLast(n).Select(f => f + "/"))));
                if (above.Where(a => folders.Contains(a.Folder)).Take(1).ToList() is not [var (up, at)]) continue;
                var file = Root + folder + name + kind;
                if (!paths.Contains(file) || !OwnChecks.Reached(config, [file]).Contains($"company/{Root}{at}init{kind}"))
                    yield return (file, $"<Import Project=\"{string.Concat(Enumerable.Repeat("../", up))}init{kind}\" /> as its last line{(paths.Contains(file) ? "" : ", in a new file")}");
            }
        }
    }

    /// <summary>Names the SDK would read as a part of a file's name.</summary>
    static readonly string[] Reserved = ["init", "tests"];

    public IEnumerable<string> Problems()
    {
        // Folders with files of a level; any other folder is the company's own.
        foreach (var folder in files.SelectMany(f => Enumerable.Range(0, f.Folder.Length).Where(i => f.Folder[i] == '/').Select(i => f.Folder[..(i + 1)])).Distinct().Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(folder[..^1]);
            if (name != name.ToLowerInvariant()) yield return $"company/{Root}{folder[..^1]}: rename it to {name.ToLowerInvariant()}: every name in company/teams/ is in lower case";
            else if (!Regex.IsMatch(name, Allowed)) yield return $"company/{Root}{folder[..^1]}: name it with letters, digits and . _ - only";
            else if (Reserved.Contains(name)) yield return $"company/{Root}{folder[..^1]}: '{name}' is no name for a folder of teams: the SDK gives it a meaning in the name of a file";
            if (files.Any(f => f.Name == "init" && f.Folder.StartsWith(folder, StringComparison.Ordinal)) && !Teams.Any(t => t.Folder.StartsWith(folder, StringComparison.Ordinal))) yield return $"company/{Root}{folder}: no team is in it or below it, so no build reads it";
        }
        foreach (var same in Teams.GroupBy(t => t.Name).Where(g => g.Count() > 1))
            yield return $"{string.Join(" and ", same.Select(t => $"company/{Root}{t.Folder}{t.Name}"))}: both are the team {same.Key}; a repository names its team alone, so each name can be there once";
        foreach (var (path, folder, name, kind) in files)
        {
            var file = Path.GetFileName(path);
            if (file != file.ToLowerInvariant()) yield return $"company/{path}: rename it to {file.ToLowerInvariant()}: the SDK looks for a team's files in lower case, and Linux finds no other";
            else if (!Regex.IsMatch(file, Allowed)) yield return $"company/{path}: name it with letters, digits and . _ - only";
            else if (name != "init" && Reserved.Contains(name)) yield return $"company/{path}: '{name}' is no name for a team: the SDK gives it a meaning in the name of a file";
            else if (Regex.Match(name, @"^(.+)\.tests$") is { Success: true } m) yield return $"company/{path}: a team is named so; rules for tests are in {m.Groups[1].Value}{TestsRules}, and MSBuild lines for them in {m.Groups[1].Value}{Targets}";
            else if (kind is Targets && name != "init" && !Teams.Contains(new Team(name, folder))) yield return $"company/{path}: {NoTeam(name)}";
        }
    }

    /// <summary>Where a file of a team belongs that stands where no team has its name.</summary>
    string NoTeam(string name) => Teams.FirstOrDefault(t => t.Name == name) is { } team ? $"the team {name} is in company/{Root}{team.Folder}, so no build reads it; move it there"
        : "no team has that name, so no build reads it; a team has a .props file, which can be an empty <Project />";
}

using System.Text.RegularExpressions;

namespace DragoAnt.Build.Sdk.Tool;

/// <summary>A team: its name, and its folder below company/teams/, empty or with a slash at the end.</summary>
internal sealed record Team(string Name, string Folder);

/// <summary>
/// The folders of company/teams/, to any depth: init.* counts for every team in its folder and below, any other name is a team.
/// The generator writes the chain of each team into the copy (Generator.WriteTeams), so no build searches a folder.
/// </summary>
internal sealed class TeamTree
{
    /// <summary>What a level can have; a team needs one of the first three.</summary>
    public const string Props = ".props", Targets = ".targets", Rules = ".globalconfig", TestsRules = ".tests.globalconfig", Analyzers = ".analyzers.props";
    const string Root = "teams/", Allowed = "^[a-z0-9._-]+$";
    static readonly Regex LevelFile = new(@"^teams/(?<folder>(?:[^/]+/)*)(?<name>[^/.][^/]*?)(?<kind>\.tests\.globalconfig|\.analyzers\.props|\.globalconfig|\.props|\.targets)$", RegexOptions.IgnoreCase);

    readonly HashSet<string> paths;
    readonly List<(string Path, string Folder, string Name, string Kind)> files;

    /// <summary>Of the paths of files, relative to company/.</summary>
    public TeamTree(IEnumerable<string> paths)
    {
        this.paths = paths.Where(p => p.StartsWith(Root, StringComparison.OrdinalIgnoreCase)).ToHashSet(StringComparer.Ordinal);
        files = this.paths.Select(p => (Path: p, Match: LevelFile.Match(p))).Where(f => f.Match.Success).Select(f => (f.Path, f.Match.Groups["folder"].Value, f.Match.Groups["name"].Value, f.Match.Groups["kind"].Value)).OrderBy(f => f.Path, StringComparer.Ordinal).ToList();
        Teams = files.Where(f => f.Name != "init" && (f.Kind is Props or Targets or Rules)).Select(f => new Team(f.Name, f.Folder)).Distinct().OrderBy(t => t.Name, StringComparer.Ordinal).ToList();
    }

    public static TeamTree Of(Config config) => new(!Directory.Exists(Path.Combine(config.CompanyFolder, "teams")) ? []
        : Tree.Files(Path.Combine(config.CompanyFolder, "teams")).Select(f => Config.Normal(Path.GetRelativePath(config.CompanyFolder, f))));

    public IReadOnlyList<Team> Teams { get; }

    /// <summary>The levels a team is in, from the outermost folder down to the team itself: a path below company/ without the ending of a file.</summary>
    static IEnumerable<string> Levels(Team team) => team.Folder.Split('/', StringSplitOptions.RemoveEmptyEntries).Aggregate(new List<string> { Root }, (l, f) => [.. l, l[^1] + f + "/"]).Select(f => f + "init").Append(Root + team.Folder + team.Name);

    /// <summary>The files of one kind the team loads, the outermost first.</summary>
    public IEnumerable<string> Files(Team team, string kind) => Levels(team).Select(l => l + kind).Where(paths.Contains);

    /// <summary>The lists of symbols of the analyzer BannedApi, the outermost first.</summary>
    public IEnumerable<string> BannedSymbols(Team team) => Levels(team).Select(l => l.Insert(l.LastIndexOf('/') + 1, "BannedSymbols.") + ".txt").Where(paths.Contains);

    /// <summary>The files of these kinds, level by level, the outermost first.</summary>
    public IEnumerable<IReadOnlyList<string>> ByLevel(Team team, params string[] kinds) => Levels(team).Select(l => kinds.Select(k => l + k).Where(paths.Contains).ToList());

    /// <summary>Names the SDK would read as a part of a file's name.</summary>
    static readonly string[] Reserved = ["init", "tests", "analyzers"];

    public IEnumerable<string> Problems(Config config)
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
            else if (Regex.Match(name, @"^(.+)\.(analyzers|tests)$") is { Success: true } m) yield return $"company/{path}: name it {m.Groups[1].Value}{(m.Groups[2].Value == "tests" ? TestsRules : Analyzers)}: the SDK looks for no other";
            else if (name != "init" && !Teams.Contains(new Team(name, folder))) yield return $"company/{path}: {NoTeam(name)}";
            else if (kind == Analyzers && !config.Modules.GetValueOrDefault("Analyzers")) yield return NeedsModule($"company/{path}");
        }
    }

    /// <summary>Where a file of a team belongs that stands where no team has its name.</summary>
    string NoTeam(string name) => Teams.FirstOrDefault(t => t.Name == name) is { } team ? $"the team {name} is in company/{Root}{team.Folder}, so no build reads it; move it there"
        : "no team has that name, so no build reads it; a team has a .props, .targets or .globalconfig file of its own";

    /// <summary>What is wrong with a list of symbols by where it stands, or null.</summary>
    public string? Misplaced(string path)
    {
        var (folder, name) = (path[..(path.LastIndexOf('/') + 1)], Path.GetFileName(path)["BannedSymbols.".Length..^".txt".Length]);
        var inTeams = folder.StartsWith(Root, StringComparison.Ordinal);
        if (name == "init") return folder.Length == 0 || inTeams && Teams.Any(t => (Root + t.Folder).StartsWith(folder, StringComparison.Ordinal)) ? null : "no team is in its folder or below it, so no build reads it";
        return inTeams && Teams.Contains(new Team(name, folder[Root.Length..])) ? null : NoTeam(name);
    }

    public static string NeedsModule(string file) => $"{file}: the module Analyzers loads it, and the configuration leaves the module out; add 'Analyzers: on' under module: or delete the file";
}

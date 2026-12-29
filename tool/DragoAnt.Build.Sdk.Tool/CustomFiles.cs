using System.Text.RegularExpressions;

namespace DragoAnt.Build.Sdk.Tool;

/// <summary>
/// The folder company/ beside the configuration: the package carries it whole, and the SDK imports
/// init.props, init.targets (Layout.HookFiles) and the files of a repository's team and of the folders above it (TeamTree). The rest is imported by them, or read by the company's own MSBuild.
/// </summary>
internal static class CustomFiles
{
    /// <summary>The company's MSBuild files, relative to the configuration.</summary>
    public static IReadOnlyList<string> Files(Config config) => !Directory.Exists(config.CompanyFolder) ? []
        : Tree.Files(config.CompanyFolder).Where(f => Path.GetExtension(f) is ".props" or ".targets")
            .Select(f => Config.Normal(Path.GetRelativePath(config.Directory, f))).Order(StringComparer.Ordinal).ToList();

    /// <summary>The names in company/teams/, which the generator writes into the copy: before it does.</summary>
    public static void CheckTeams(Config config)
    {
        if (OldLayout.Problem(config) is { } old) throw new ConfigException(old);
        if (TeamTree.Of(config).Problems(config).ToList() is { Count: > 0 } problems) throw new ConfigException(string.Join(Environment.NewLine, problems));
    }

    /// <summary>MSBuild lets a later file replace a target in silence, so a company file that defines one of the SDK's stops the run.</summary>
    public static void Check(Config config, Inventory copy)
    {
        var problems = new List<string>();
        foreach (var path in Files(config))
        {
            var text = Inventory.StripComments(File.ReadAllText(config.FullPath(path)));
            foreach (var (name, line) in Targets(text))
                // MSBuild reads the names of targets in any case.
                if (copy.Targets.FirstOrDefault(t => string.Equals(t.Key, name, StringComparison.OrdinalIgnoreCase)) is { Key: not null } sdks)
                    problems.Add($"{path}:{line}: redefines the SDK's target {sdks.Key} ({sdks.Value}); hook into it with BeforeTargets/AfterTargets instead");
        }
        problems.AddRange(CompanyValues.SetAgain(config));
        problems.AddRange(Families(config).Select(f => Path.GetFileName(f)).Where(f => !Regex.IsMatch(f, @"^[a-z0-9._-]+\.targets$")).Select(f => $"company/implicit-packages/{f}: name it <family>.targets, in lower case, with letters, digits and . _ - only"));
        problems.AddRange(RuleFileProblems(config));
        problems.AddRange(UnusedFiles(config));
        if (File.Exists(config.FullPath("company/" + CompanyAnalyzers)) && !config.Modules.GetValueOrDefault("Analyzers")) problems.Add(TeamTree.NeedsModule("company/" + CompanyAnalyzers));
        problems.AddRange(NeverLoaded(config));
        problems.AddRange(TwiceDefined(config).Distinct());
        if (config.Team.Length > 0 && !Teams(config).Contains(config.Team.ToLowerInvariant()))
            problems.Add($"team '{config.Team}': no file company/teams/{config.Team.ToLowerInvariant()}.props, .targets or .globalconfig; the teams: {(Teams(config) is { Count: > 0 } teams ? string.Join(", ", teams) : "none")}");
        if (problems.Count > 0) throw new ConfigException(string.Join(Environment.NewLine, problems));
    }

    static IEnumerable<(string Name, int Line)> Targets(string text) =>
        Regex.Matches(text, @"<Target\b[^>]*?\bName=""([^""]+)""", RegexOptions.Singleline).Select(m => (m.Groups[1].Value, Inventory.LineOf(text, m.Index)));

    /// <summary>A name the SDK looks for, spelled so that only a file system that ignores case finds it.</summary>
    public static IEnumerable<string> CaseProblems(Config config)
    {
        static IEnumerable<string> In(string dir, string at, params string[] names) => !Directory.Exists(dir) ? []
            : Directory.EnumerateFileSystemEntries(dir).Select(f => Path.GetFileName(f)).Where(f => !names.Contains(f) && names.Contains(f, StringComparer.OrdinalIgnoreCase)).Order(StringComparer.Ordinal)
                .Select(f => $"{at}{f}: rename it to {f.ToLowerInvariant()}: the SDK looks for it in lower case, and Linux finds no other");
        return In(config.Directory, "", "company").Concat(In(config.CompanyFolder, "company/", [.. Layout.HookFiles, CompanyAnalyzers, "init.globalconfig", "init.tests.globalconfig", "package.icon.png", "folder-readme.md", "teams", "implicit-packages"]));
    }

    /// <summary>The MSBuild files right in company/ that no other company file names, by an Import (wildcards and properties in it included) or a property.</summary>
    static IEnumerable<string> UnusedFiles(Config config)
    {
        var texts = Files(config).ToDictionary(f => f, f => Inventory.StripComments(File.ReadAllText(config.FullPath(f))));
        foreach (var file in texts.Keys.Where(f => f.Count(c => c == '/') == 1 && !Layout.HookFiles.Contains(Path.GetFileName(f)) && f != "company/" + CompanyAnalyzers))
        {
            var name = Path.GetFileName(file);
            bool Names(string text) => Regex.IsMatch(text, $@"(?<![A-Za-z0-9_.-]){Regex.Escape(name)}(?![A-Za-z0-9_.-])")
                || Regex.Matches(text, @"<Import\s[^>]*?\bProject=""([^""]+)""").Select(m => Regex.Replace(m.Groups[1].Value, @"\$\((?:[^()]|\([^()]*\))*\)", "*").Split('/', '\\')[^1])
                    .Any(p => p.Trim('*').Length > 0 && Regex.IsMatch(name, "^" + Regex.Escape(p).Replace(@"\*", ".*").Replace(@"\?", ".") + "$"));
            if (!texts.Any(t => t.Key != file && Names(t.Value))) yield return $"{file}: nothing imports it, so no build reads it; rename it to init{Path.GetExtension(name)} or import it";
        }
    }

    /// <summary>A list of symbols and a file of rules in a place where the SDK looks for none, and that no MSBuild file of the company names.</summary>
    static IEnumerable<string> NeverLoaded(Config config)
    {
        if (!Directory.Exists(config.CompanyFolder)) yield break;
        var tree = TeamTree.Of(config);
        var texts = string.Concat(Files(config).Select(f => Inventory.StripComments(File.ReadAllText(config.FullPath(f)))));
        var paths = Tree.Files(config.CompanyFolder).Select(f => Config.Normal(Path.GetRelativePath(config.CompanyFolder, f))).ToList();
        // The ending alone.
        foreach (var (path, m) in paths.Select(p => (p, Regex.Match(p, @"^(teams/(?:.+/)?)?(?:\.[^/]*)??(\.tests\.globalconfig|\.analyzers\.props|\.globalconfig|\.props|\.targets)$", RegexOptions.IgnoreCase))).Where(p => p.Item2.Success).OrderBy(p => p.p, StringComparer.Ordinal))
            yield return $"company/{path}: name it init{m.Groups[2].Value.ToLowerInvariant()}{(m.Groups[1].Success ? $", or <team>{m.Groups[2].Value.ToLowerInvariant()}" : "")}: a file of a level has a name before its ending";
        foreach (var path in paths.Where(f => !texts.Contains(Path.GetFileName(f), StringComparison.Ordinal)).Order(StringComparer.Ordinal))
            if (Regex.Match(Path.GetFileName(path), @"^BannedSymbols(?:\.(.+))?\.txt$", RegexOptions.IgnoreCase) is { Success: true } m)
            {
                var name = $"BannedSymbols.{m.Groups[1].Value.ToLowerInvariant()}.txt";
                if ((!m.Groups[1].Success ? "name it BannedSymbols.init.txt for its folder, or BannedSymbols.<team>.txt" : name != Path.GetFileName(path) ? $"rename it to {name}" : tree.Misplaced(path)) is { } why) yield return $"company/{path}: {why}";
            }
            else if (path.Contains('/') && !path.StartsWith("teams/", StringComparison.Ordinal) && path.EndsWith(TeamTree.Analyzers, StringComparison.Ordinal)) yield return $"company/{path}: no build reads it; the rules of a level are in company/ or company/teams/";
    }

    /// <summary>MSBuild keeps the target it reads last, the company's before a team's: no two files one repository loads define the same.</summary>
    static IEnumerable<string> TwiceDefined(Config config)
    {
        foreach (var team in Teams(config).Append(""))
        {
            var defined = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in OwnChecks.Reached(config, [.. Loaded(config), .. OfTeam(config, team, TeamTree.Props, TeamTree.Targets, TeamTree.Analyzers)], imports: true, []).Order(StringComparer.Ordinal))
                foreach (var (name, line) in Targets(Inventory.StripComments(File.ReadAllText(config.FullPath(file)))).DistinctBy(t => t.Name, StringComparer.OrdinalIgnoreCase))
                    if (!defined.TryAdd(name, $"{file}:{line}"))
                        yield return $"{defined[name]} and {file}:{line} both define the target {name}, and MSBuild keeps only the one read last; give each a name of its own";
        }
    }

    /// <summary>The names of the teams.</summary>
    public static IReadOnlyList<string> Teams(Config config) => TeamTree.Of(config).Teams.Select(t => t.Name).Distinct().ToList();

    /// <summary>The package families of the company, a file each, relative to the configuration.</summary>
    public static IReadOnlyList<string> Families(Config config) => Files(config).Where(f => f.StartsWith("company/implicit-packages/", StringComparison.Ordinal)).ToList();

    /// <summary>The files every repository loads, relative to company/: the hook files and the package families.</summary>
    public static string[] Loaded(Config config) => [.. Layout.HookFiles, CompanyAnalyzers, .. Families(config).Select(f => f["company/".Length..])];

    /// <summary>What a repository of the team loads, relative to company/, the outermost folder first.</summary>
    public static string[] OfTeam(Config config, string team, params string[] kinds)
    {
        var tree = TeamTree.Of(config);
        return tree.Teams.Where(t => t.Name == team).SelectMany(t => tree.ByLevel(t, kinds)).SelectMany(l => l).ToArray();
    }

    const string CompanyAnalyzers = "init" + TeamTree.Analyzers;
    static string TestsOf(string file) => Path.ChangeExtension(file, TeamTree.TestsRules);

    /// <summary>
    /// The rule files (.globalconfig) of company/: those of the company, of a folder and of a team by their names, any other one by the MSBuild file that includes it. For a
    /// rule two of them set the higher global_level wins, and on one level the compiler drops both, so of the files one repository loads each is above those of the levels
    /// over it, and a level's file for tests is above the level's own. The list of an analyzer package's rules (Rules= of its item) is below them all.
    /// </summary>
    static IEnumerable<string> RuleFileProblems(Config config)
    {
        const string company = "company/init.globalconfig";
        if (!Directory.Exists(config.CompanyFolder)) return [];
        var problems = new List<string>();
        var levels = new Dictionary<string, int>(StringComparer.Ordinal);
        var lists = Files(config).SelectMany(f => Named(config, f, @"\bRules=""")).ToHashSet(StringComparer.Ordinal);
        foreach (var file in Tree.Files(config.CompanyFolder).Where(f => Path.GetExtension(f) == ".globalconfig").Select(f => Config.Normal(Path.GetRelativePath(config.Directory, f))).Order(StringComparer.Ordinal))
        {
            var text = File.ReadAllText(config.FullPath(file));
            levels[file] = Regex.Match(text, @"(?im)^\s*global_level\s*=\s*(-?[0-9]+)") is { Success: true } m && int.TryParse(m.Groups[1].Value, out var level) ? level : 0;
            if (!Regex.IsMatch(text, @"(?im)^\s*is_global\s*=\s*true\s*$")) problems.Add($"{file}: no line 'is_global = true', so the compiler takes no rule of it");
            if (lists.Contains(file))
            {
                if (levels[file] is < -99 or > -1) problems.Add($"{file}: its global_level {levels[file]} is not between -99 and -1: it switches off the rules of an analyzer package, below the files that switch one on");
                levels.Remove(file);
            }
            else if (levels[file] is < 0 or > 98) problems.Add($"{file}: its global_level {levels[file]} is not between 0 and 98, above the SDK's rule files and below what the property for rules sets (99)");
        }

        var includes = Files(config).ToDictionary(f => f, f => Included(config, f).ToList());
        problems.AddRange(includes.SelectMany(i => i.Value.Where(r => !levels.ContainsKey(r)).Select(r => $"{i.Key}: includes {Path.GetFileName(r)}, and there is no such file")));
        problems.AddRange(includes.Where(i => i.Key.EndsWith(".targets", StringComparison.Ordinal) || i.Key == "company/" + CompanyAnalyzers || i.Key.StartsWith("company/teams/", StringComparison.Ordinal) && i.Key.EndsWith(TeamTree.Analyzers, StringComparison.Ordinal))
            .SelectMany(i => i.Value.Select(r => $"{i.Key}: includes {Path.GetFileName(r)} too late: the compiler's targets have read the list before a .targets or analyzers file of company/; move the line to the .props file of the level")));
        bool ByName(string file) => file == company || file == TestsOf(company) || file.StartsWith("company/teams/", StringComparison.Ordinal);
        problems.AddRange(includes.SelectMany(i => i.Value.Where(r => ByName(r) && levels.ContainsKey(r)).Select(r => $"{i.Key}: includes {Path.GetFileName(r)}, which the SDK loads by its name; delete the line: the compiler drops the rules of a file it reads twice")));
        problems.AddRange(levels.Keys.Where(f => !ByName(f) && !includes.Values.Any(i => i.Contains(f))).Select(f => $"{f}: no file of company/ includes it, so no build reads it; add <GlobalAnalyzerConfigFiles Include=\"$(MSBuildThisFileDirectory){Path.GetFileName(f)}\" /> to {Path.ChangeExtension(f, ".props")}"));

        List<string> With(IEnumerable<string> rules, params string[] msbuild) => rules.Concat(OwnChecks.Reached(config, msbuild, imports: true, []).SelectMany(f => includes[f])).Where(levels.ContainsKey).Distinct().ToList();
        var tree = TeamTree.Of(config);
        var top = With([company, TestsOf(company)], Loaded(config));
        foreach (var team in tree.Teams.Append(null))
        {
            var above = new List<string>();
            foreach (var level in team == null ? [top] : tree.ByLevel(team, TeamTree.Rules, TeamTree.TestsRules, TeamTree.Props).Select(l => With(l.Select(f => "company/" + f), l.Where(f => f.EndsWith(TeamTree.Props, StringComparison.Ordinal)).ToArray()).Except(above).ToList()).Prepend(top))
            {
                var lower = level.ToDictionary(f => f, f => above.Concat(level.Where(o => TestsOf(o) == f && o != f)).Where(o => levels[f] <= levels[o]).ToList());
                foreach (var (file, over) in lower.Where(l => l.Value.Count > 0).Select(l => (l.Key, l.Value.MaxBy(o => levels[o])!)))
                    problems.Add($"{file}: its global_level {levels[file]} does not win over {over}; write 'global_level = {levels[over] + 1}'");
                foreach (var same in level.Where(f => lower[f].Count == 0).GroupBy(f => levels[f]).Where(g => g.Count() > 1))
                    problems.Add($"{string.Join(" and ", same.Order(StringComparer.Ordinal))}: both have global_level {same.Key} and {(team != null ? $"the team {team.Name}" : "every repository")} loads both, so the compiler drops a rule that both set; give each a level of its own");
                above.AddRange(level);
            }
        }
        return problems.Distinct();
    }

    /// <summary>The rule files an MSBuild file of the company includes, relative to the configuration.</summary>
    static IEnumerable<string> Included(Config config, string file) => Named(config, file, @"<GlobalAnalyzerConfigFiles\s[^>]*?\bInclude=""");

    static IEnumerable<string> Named(Config config, string file, string attribute) =>
        Regex.Matches(Inventory.StripComments(File.ReadAllText(config.FullPath(file))), attribute + @"\$\(MSBuildThisFileDirectory\)([^""$;*]+)""")
            .Select(m => Config.Normal(Path.GetRelativePath(config.Directory, Path.GetFullPath(Path.Combine(Path.GetDirectoryName(config.FullPath(file))!, m.Groups[1].Value)))));
}

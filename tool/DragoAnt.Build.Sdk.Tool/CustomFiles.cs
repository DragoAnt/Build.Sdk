using System.Text.RegularExpressions;

namespace DragoAnt.Build.Sdk.Tool;

/// <summary>
/// The folder company/ beside the configuration: the package carries it whole, and the SDK imports
/// init.props, init.targets (Layout.HookFiles) and the files of a repository's team when they are there. The rest is imported by them, or read by the company's own MSBuild.
/// </summary>
internal static class CustomFiles
{
    /// <summary>The company's MSBuild files, relative to the configuration.</summary>
    public static IReadOnlyList<string> Files(Config config) => !Directory.Exists(config.CompanyFolder) ? []
        : Tree.Files(config.CompanyFolder).Where(f => Path.GetExtension(f) is ".props" or ".targets")
            .Select(f => Config.Normal(Path.GetRelativePath(config.Directory, f))).Order(StringComparer.Ordinal).ToList();

    /// <summary>MSBuild lets a later file replace a target in silence, so a company file that defines one of the SDK's stops the run.</summary>
    public static void Check(Config config, Inventory copy, string sdk)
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
        problems.AddRange(TeamFiles(config).Select(f => (Name: Path.GetFileName(f), Lower: Path.GetFileName(f).ToLowerInvariant())).Where(f => f.Name != f.Lower || !Regex.IsMatch(Path.GetFileNameWithoutExtension(f.Name), "^[a-z0-9._-]+$"))
            .Select(f => f.Name != f.Lower ? $"company/teams/{f.Name}: rename it to {f.Lower}: the SDK looks for a team's files in lower case, and Linux finds no other" : $"company/teams/{f.Name}: name it with letters, digits and . _ - only"));
        problems.AddRange(CompanyValues.SetAgain(config));
        problems.AddRange(Families(config).Select(f => Path.GetFileName(f)).Where(f => !Regex.IsMatch(f, @"^[a-z0-9._-]+\.targets$")).Select(f => $"company/implicit-packages/{f}: name it <family>.targets, in lower case, with letters, digits and . _ - only"));
        problems.AddRange(LevelProblems(config));
        problems.AddRange(UnusedFiles(config));
        problems.AddRange(AnalyzersProblems(config, ReadsNewNames(sdk)));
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
        return In(config.Directory, "", "company").Concat(In(config.CompanyFolder, "company/", [.. Layout.HookFiles, .. CompanyAnalyzers, "init.globalconfig", "init.tests.globalconfig", "package.icon.png", "folder-readme.md", "teams", "implicit-packages"]));
    }

    /// <summary>The MSBuild files right in company/ that no other company file names, by an Import (wildcards and properties in it included) or a property.</summary>
    static IEnumerable<string> UnusedFiles(Config config)
    {
        var texts = Files(config).ToDictionary(f => f, f => Inventory.StripComments(File.ReadAllText(config.FullPath(f))));
        foreach (var file in texts.Keys.Where(f => f.Count(c => c == '/') == 1 && !Layout.HookFiles.Contains(Path.GetFileName(f)) && !IsAnalyzers(f)))
        {
            var name = Path.GetFileName(file);
            bool Names(string text) => Regex.IsMatch(text, $@"(?<![A-Za-z0-9_.-]){Regex.Escape(name)}(?![A-Za-z0-9_.-])")
                || Regex.Matches(text, @"<Import\s[^>]*?\bProject=""([^""]+)""").Select(m => Regex.Replace(m.Groups[1].Value, @"\$\((?:[^()]|\([^()]*\))*\)", "*").Split('/', '\\')[^1])
                    .Any(p => p.Trim('*').Length > 0 && Regex.IsMatch(name, "^" + Regex.Escape(p).Replace(@"\*", ".*").Replace(@"\?", ".") + "$"));
            if (!texts.Any(t => t.Key != file && Names(t.Value))) yield return $"{file}: nothing imports it, so no build reads it; rename it to init{Path.GetExtension(name)} or import it";
        }
    }

    /// <summary>MSBuild keeps the target it reads last, the company's before a team's: no two files one repository loads define the same.</summary>
    static IEnumerable<string> TwiceDefined(Config config)
    {
        foreach (var team in Teams(config).Append(""))
        {
            var defined = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in OwnChecks.Reached(config, [.. Loaded(config), .. OfTeam(team)], imports: true, []).Order(StringComparer.Ordinal))
                foreach (var (name, line) in Targets(Inventory.StripComments(File.ReadAllText(config.FullPath(file)))).DistinctBy(t => t.Name, StringComparer.OrdinalIgnoreCase))
                    if (!defined.TryAdd(name, $"{file}:{line}"))
                        yield return $"{defined[name]} and {file}:{line} both define the target {name}, and MSBuild keeps only the one read last; give each a name of its own";
        }
    }

    /// <summary>The teams of company/teams/, by the name of their files.</summary>
    public static IReadOnlyList<string> Teams(Config config) => TeamFiles(config).Select(f => Path.GetFileNameWithoutExtension(f)).Distinct().Order(StringComparer.Ordinal).ToList();

    /// <summary>The package families of the company, a file each, relative to the configuration.</summary>
    public static IReadOnlyList<string> Families(Config config) => Files(config).Where(f => f.StartsWith("company/implicit-packages/", StringComparison.Ordinal)).ToList();

    /// <summary>The files every repository loads, relative to company/: the hook files and the package families.</summary>
    public static string[] Loaded(Config config) => [.. Layout.HookFiles, .. CompanyAnalyzers, .. Families(config).Select(f => f["company/".Length..])];

    /// <summary>What a repository of the team loads, relative to company/.</summary>
    public static string[] OfTeam(string team) => [$"teams/{team}.props", $"teams/{team}.targets", $"teams/{team}.analyzers.props", $"teams/analyzers.{team}.props"];

    /// <summary>What a level says of analyzers: company/init.analyzers.props, and &lt;name&gt;.analyzers.props beside the file of a team or a chapter. The module Analyzers loads them.
    /// The names of content 11.0, analyzers.&lt;name&gt;.props, are deprecated: a later content reads one where the new name is missing.</summary>
    static readonly string[] CompanyAnalyzers = ["init.analyzers.props", "analyzers.init.props"];
    static readonly Regex AnalyzersFile = new(@"^company/(?:(?:teams|chapters)/(?:(?<level>.+)\.analyzers|(?<old>analyzers)\.(?<level>.+))|(?<level>init)\.analyzers|(?<old>analyzers)\.(?<level>init))\.[^./]+$", RegexOptions.IgnoreCase);
    public static bool IsAnalyzers(string file) => AnalyzersFile.IsMatch(file);

    static bool ReadsNewNames(string sdk) => Directory.EnumerateFiles(sdk, "Levels.targets", SearchOption.AllDirectories).Any(f => File.ReadAllText(f).Contains(CompanyAnalyzers[0], StringComparison.Ordinal));

    /// <summary>A line per file with a deprecated name, when the copy reads the new one too.</summary>
    public static IEnumerable<string> OldNames(Config config, string sdk) => !ReadsNewNames(sdk) ? [] : Files(config).Select(f => (File: f, Match: AnalyzersFile.Match(f))).Where(f => f.Match.Groups["old"].Success)
        .Select(f => $"{f.File}: this name is deprecated, and the SDK still reads it; rename it to {f.Match.Groups["level"].Value}.analyzers.props");

    static IEnumerable<string> AnalyzersProblems(Config config, bool newNames)
    {
        // A chapter's props file says its name, and with a dot in it the part before is the chapter above.
        var chapters = Files(config).SelectMany(f => Regex.Matches(Inventory.StripComments(File.ReadAllText(config.FullPath(f))), $@"<{Regex.Escape(config.PropertyPrefix)}Chapter\b[^>]*>([^<]*)<").Select(m => m.Groups[1].Value.Trim()))
            .SelectMany(c => new[] { c, c.Split('.')[0] }).ToHashSet(StringComparer.Ordinal);
        foreach (var file in Files(config).Where(IsAnalyzers))
        {
            var name = Path.GetFileName(file);
            var match = AnalyzersFile.Match(file);
            var (level, old) = (match.Groups["level"].Value, match.Groups["old"].Success);
            if (!config.Modules.GetValueOrDefault("Analyzers")) yield return $"{file}: the module Analyzers loads it, and the configuration leaves the module out; add 'Analyzers: on' under module: or delete the file";
            else if (name != name.ToLowerInvariant()) yield return $"{file}: rename it to {name.ToLowerInvariant()}: the SDK looks for it in lower case, and Linux finds no other";
            else if (Path.GetExtension(name) != ".props") yield return $"{file}: name it {Path.ChangeExtension(name, ".props")}: the SDK looks for no other";
            else if (file.StartsWith("company/chapters/", StringComparison.Ordinal) && !chapters.Contains(level))
                yield return $"{file}: no chapter has that name, so no build reads it; add <{config.PropertyPrefix}Chapter Condition=\"'$({config.PropertyPrefix}Chapter)'==''\">{level}</{config.PropertyPrefix}Chapter> to company/chapters/{level}.props";
            else if (file.StartsWith("company/teams/", StringComparison.Ordinal) && !Teams(config).Contains(level)) yield return $"{file}: no team has that name, so no build reads it; a team has a .props, .targets or .globalconfig file of its own";
            else if (!old && !newNames) yield return $"{file}: the content of this copy does not read it; pin 'sdk: 11.1.0' or later, or name it analyzers.{level}.props";
            else if (old && newNames && File.Exists(Path.Combine(Path.GetDirectoryName(config.FullPath(file))!, $"{level}.analyzers.props")))
                yield return $"{file}: delete it: the SDK reads {level}.analyzers.props beside it, and never both";
        }
    }

    static IEnumerable<string> TeamFiles(Config config) => !Directory.Exists(Path.Combine(config.CompanyFolder, "teams")) ? []
        : Directory.EnumerateFiles(Path.Combine(config.CompanyFolder, "teams")).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".props" or ".targets" or ".globalconfig").Where(f => !IsTests(f) && !IsAnalyzers("company/teams/" + Path.GetFileName(f))).Order(StringComparer.Ordinal);

    /// <summary>A level's rules for test projects alone, <c>&lt;level&gt;.tests.globalconfig</c> beside its <c>&lt;level&gt;.globalconfig</c>.</summary>
    const string TestsRules = ".tests.globalconfig";
    static bool IsTests(string file) => file.EndsWith(TestsRules, StringComparison.OrdinalIgnoreCase);
    static string TestsOf(string file) => Path.ChangeExtension(file, TestsRules);

    /// <summary>
    /// The rule files (.globalconfig) of company/: init's, a team's by its name, any other one by the MSBuild file that includes it. For a rule two of them set the
    /// higher global_level wins, and on one level the compiler drops both, so of the files one repository loads each is above those of the levels its own file imports,
    /// and a level's file for tests is above the level's own. The list of an analyzer package's rules (Rules= of its item) is below them all.
    /// </summary>
    static IEnumerable<string> LevelProblems(Config config)
    {
        const string company = "company/init.globalconfig";
        string[] companys = [company, TestsOf(company)];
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
        problems.AddRange(includes.Where(i => i.Key.EndsWith(".targets", StringComparison.Ordinal) || IsAnalyzers(i.Key)).SelectMany(i => i.Value.Select(r => $"{i.Key}: includes {Path.GetFileName(r)} too late: the compiler's targets have read the list before a .targets or analyzers file of company/; move the line to the .props file of the level")));
        problems.AddRange(levels.Keys.Where(f => f.StartsWith("company/teams/", StringComparison.Ordinal) && (IsAnalyzers(f) || IsTests(f) && !Teams(config).Contains(Path.GetFileName(f)[..^TestsRules.Length])))
            .Select(f => $"{f}: no team has that name, so no build reads it; a team has a .props, .targets or .globalconfig file of its own"));
        bool Loads(string file) => companys.Contains(file) || file.StartsWith("company/teams/", StringComparison.Ordinal) || includes.Values.Any(i => i.Contains(file));
        problems.AddRange(levels.Keys.Where(f => !Loads(f)).Select(f => $"{f}: no file of company/ includes it, so no build reads it; add <GlobalAnalyzerConfigFiles Include=\"$(MSBuildThisFileDirectory){Path.GetFileName(f)}\" /> to {(IsTests(f) ? f[..^TestsRules.Length] + ".props" : Path.ChangeExtension(f, ".props"))}"));

        List<string> Of(IEnumerable<string> files) => files.SelectMany(f => includes[f]).Where(levels.ContainsKey).ToList();
        HashSet<string> Reached(params string[] files) => OwnChecks.Reached(config, files, imports: true, []);
        foreach (var team in Teams(config).Append(""))
        {
            var chain = Reached(OfTeam(team));
            var everyones = Of(Reached(Loaded(config)).Except(chain)).Concat(companys).Where(levels.ContainsKey).ToList();
            var own = $"company/teams/{team}.globalconfig";
            var owns = new[] { own, TestsOf(own) }.Where(levels.ContainsKey).ToList();
            var above = chain.SelectMany(f => includes[f].Where(levels.ContainsKey).SelectMany(r => Of(Reached(f["company/".Length..]).Where(b => b != f)).Concat(everyones).Select(b => (Upper: r, Lower: b)))).ToList();
            above.AddRange(owns.SelectMany(o => Of(chain).Concat(everyones).Select(b => (o, b))));
            var loaded = Of(chain).Concat(everyones).Concat(owns).Distinct().ToList();
            above.AddRange(loaded.Where(f => loaded.Contains(TestsOf(f))).Select(f => (TestsOf(f), f)));
            foreach (var pairs in above.Where(p => p.Upper != p.Lower && levels[p.Upper] <= levels[p.Lower]).GroupBy(p => p.Upper))
            {
                var over = pairs.MaxBy(p => levels[p.Lower]).Lower;
                problems.Add($"{pairs.Key}: its global_level {levels[pairs.Key]} does not win over {over}; write 'global_level = {levels[over] + 1}'");
            }
            foreach (var same in Of(chain).Concat(everyones).Distinct().Where(f => !above.Any(p => p.Upper == f && levels[p.Lower] == levels[f])).GroupBy(f => levels[f]).Where(g => g.Count() > 1))
                problems.Add($"{string.Join(" and ", same.Order(StringComparer.Ordinal))}: both have global_level {same.Key} and {(team.Length > 0 ? $"the team {team}" : "every repository")} loads both, so the compiler drops a rule that both set; give each a level of its own");
        }
        return problems.Distinct();
    }

    /// <summary>The rule files an MSBuild file of the company includes, relative to the configuration.</summary>
    static IEnumerable<string> Included(Config config, string file) => Named(config, file, @"<GlobalAnalyzerConfigFiles\s[^>]*?\bInclude=""");

    static IEnumerable<string> Named(Config config, string file, string attribute) =>
        Regex.Matches(Inventory.StripComments(File.ReadAllText(config.FullPath(file))), attribute + @"\$\(MSBuildThisFileDirectory\)([^""$;*]+)""")
            .Select(m => Config.Normal(Path.GetRelativePath(config.Directory, Path.GetFullPath(Path.Combine(Path.GetDirectoryName(config.FullPath(file))!, m.Groups[1].Value)))));
}

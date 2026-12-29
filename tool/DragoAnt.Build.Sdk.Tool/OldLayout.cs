using System.Text.RegularExpressions;

namespace DragoAnt.Build.Sdk.Tool;

/// <summary>The company folder as 11.0 had it: a file per chapter in company/chapters/, which a team's file imports, and rule files named analyzers.&lt;name&gt;.props. One problem gives the way into the folders of 11.1.</summary>
internal static class OldLayout
{
    const string Chapters = "company/chapters/";

    public static string? Problem(Config config)
    {
        var files = !Directory.Exists(config.CompanyFolder) ? [] : Tree.Files(config.CompanyFolder).Select(f => Config.Normal(Path.GetRelativePath(config.Directory, f))).Order(StringComparer.Ordinal).ToList();
        var texts = CustomFiles.Files(config).ToDictionary(f => f, f => Inventory.StripComments(File.ReadAllText(config.FullPath(f))));
        var chapter = $"{config.PropertyPrefix}Chapter";
        if (!files.Any(f => f.StartsWith(Chapters, StringComparison.Ordinal) || Regex.IsMatch(f, @"^company/(teams/)?analyzers\.[^/]+\.props$")) && !texts.Values.Any(t => t.Contains($"<{chapter}", StringComparison.Ordinal))) return null;

        // The first chapter a file imports is the one above it; without an import the part of a name before the dot is.
        string? Imported(string file) => texts.TryGetValue(file, out var text) && Regex.Match(text, @"<Import\s[^>]*?chapters/([^""/]+)\.props""|<Import\s[^>]*?\$\(MSBuildThisFileDirectory\)([^""/]+)\.props""") is { Success: true } m ? m.Groups[1].Success ? m.Groups[1].Value : file.StartsWith(Chapters, StringComparison.Ordinal) ? m.Groups[2].Value : null : null;
        string Folder(string? name, int depth = 0)
        {
            if (name == null || depth > 20) return "";
            var above = Imported($"{Chapters}{name}.props") ?? (name.Contains('.') ? name[..name.LastIndexOf('.')] : null);
            return Folder(above, depth + 1) + (above != null && name.StartsWith(above + ".", StringComparison.Ordinal) ? name[(above.Length + 1)..] : name) + "/";
        }
        var teams = files.Select(f => Regex.Match(f, @"^company/teams/([^/]+?)\.(props|targets|globalconfig)$")).Where(m => m.Success).Select(m => m.Groups[1].Value).Where(n => !Regex.IsMatch(n, @"^analyzers\.|\.(tests|analyzers)$")).ToHashSet(StringComparer.Ordinal);
        var chapters = files.Select(f => Regex.Match(f, @"^company/chapters/([^/]+?)\.(props|targets|globalconfig)$")).Where(m => m.Success).Select(m => m.Groups[1].Value).Where(n => !Regex.IsMatch(n, @"^analyzers\.|\.(tests|analyzers)$")).ToHashSet(StringComparer.Ordinal);

        var moves = new List<(string From, string To)>();
        foreach (var file in files.Where(f => !f[8..].Contains('/') || Regex.IsMatch(f, "^company/(teams|chapters)/[^/]+$")))
        {
            var name = Path.GetFileName(file);
            var inChapters = file.StartsWith(Chapters, StringComparison.Ordinal);
            // The name of the level stands first, or after analyzers. or BannedSymbols.; the longest that fits.
            var parts = Regex.Match(name, @"^(?<head>analyzers\.|BannedSymbols\.)?(?<rest>.+)$");
            var (head, rest) = (parts.Groups["head"].Value, parts.Groups["rest"].Value);
            var level = !file[8..].Contains('/') ? "init" : (inChapters ? chapters : teams).Where(l => rest.StartsWith(l + ".", StringComparison.Ordinal)).MaxBy(l => l.Length);
            if (level == null || !rest.StartsWith(level + ".", StringComparison.Ordinal)) continue;
            var ending = head == "analyzers." ? ".analyzers" + rest[level.Length..] : rest[level.Length..];
            var to = level == "init" ? $"company/init{ending}" : $"company/teams/{Folder(inChapters ? level : Imported($"company/teams/{level}.props"))}{(head == "analyzers." ? "" : head)}{(inChapters ? "init" : level)}{ending}";
            if (to != file && (level != "init" || head == "analyzers.")) moves.Add((file, to));
        }
        var lines = texts.SelectMany(t => Regex.Matches(t.Value, $@"<{Regex.Escape(chapter)}\b[^>]*>[^<]*</{Regex.Escape(chapter)}>|<Import\s[^>]*chapters/[^>]*>|<(?:GlobalAnalyzerConfigFiles|AdditionalFiles)\s[^>]*\$\(MSBuildThisFileDirectory\)(?:\.\./chapters/)?[^"";*/]+\.(?:globalconfig|txt)""[^>]*>")
            .Concat(t.Key.StartsWith(Chapters, StringComparison.Ordinal) ? Regex.Matches(t.Value, @"<Import\s[^>]*\$\(MSBuildThisFileDirectory\)[^""/]+\.props""[^>]*>") : Enumerable.Empty<Match>())
            .Select(m => (t.Key, Line: Inventory.LineOf(t.Value, m.Index), m.Value))).Distinct().OrderBy(l => l.Key, StringComparer.Ordinal).ThenBy(l => l.Line);
        var left = files.Where(f => f.StartsWith(Chapters, StringComparison.Ordinal) && moves.All(m => m.From != f));
        return $"company/ has the layout of 11.0. From 11.1.0 on a level between company and team is a folder of company/teams/, and its files are named init.*. Move the files, delete the lines, then generate:"
            + string.Concat(moves.Select(m => m.To[..m.To.LastIndexOf('/')]).Distinct().Where(d => d is not ("company" or "company/teams")).Select(d => $"\nmkdir -p {d}")) + string.Concat(moves.Select(m => $"\ngit mv {m.From} {m.To}"))
            + string.Concat(lines.Select(l => $"\ndelete {moves.FirstOrDefault(m => m.From == l.Key).To ?? l.Key}:{l.Line}: {l.Value}")) + string.Concat(left.Select(f => $"\nmove {f} by hand: no chapter has its name"));
    }
}

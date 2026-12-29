using System.Net;
using System.Text.RegularExpressions;

namespace DragoAnt.Build.Sdk.Tool;

/// <summary>A check of the company's: an Error or Warning of its MSBuild files, or an error of its scripts, with the comment that says when it fires.</summary>
internal sealed record CompanyCheck(string Kind, string File, int Line, string Text, string When);

/// <summary>The checks a company file raises. Each has a code of its own: one of the SDK's is refused, since the copy is the same whatever company/ holds.</summary>
internal static class OwnChecks
{
    static Regex Element(Config config) => new(@"[ \t]*" + Checks.Element(config) + @"(?<a>(?:[^""/>]|""[^""]*"")*)/>[ \t]*\r?\n?", RegexOptions.Singleline);

    /// <summary>The codes of the SDK that the company's MSBuild files raise too.</summary>
    public static IEnumerable<string> OfTheSdk(Config config, Inventory copy) => Raised(config).Where(c => !c.Value.File.EndsWith(".ps1", StringComparison.Ordinal) && copy.Codes.ContainsKey(c.Key))
        .Select(c => $"{c.Value.File}:{c.Value.Line}: raises {c.Key}, a code of the SDK, whose check stays; give yours a code of its own, or switch the feature of the SDK's off in {Path.GetFileName(config.File)}");

    /// <summary>The text without comments and without what a condition of false switches off, every position kept.</summary>
    static string Live(string text) => Regex.Replace(Inventory.StripComments(text), @"<(?<n>[A-Za-z]+)\b(?=(?:[^""'>]|""[^""]*""|'[^']*')*?\bCondition=(?:""\s*'?false'?\s*""|'\s*""?false""?\s*'))(?:[^""'>/]|/(?!>)|""[^""]*""|'[^']*')*(?:/>|>.*?</\k<n>\s*>)",
        m => Regex.Replace(m.Value, @"[^\n]", " "), RegexOptions.Singleline | RegexOptions.IgnoreCase);

    /// <summary>The company's MSBuild files some of them lead to, by an Import.</summary>
    public static HashSet<string> Reached(Config config, string[] from)
    {
        var all = CustomFiles.Files(config);
        var reached = new HashSet<string>(StringComparer.Ordinal);
        var next = new Stack<string>(from.Select(h => "company/" + h).Where(all.Contains));
        while (next.TryPop(out var file))
        {
            if (!reached.Add(file)) continue;
            var text = Live(File.ReadAllText(config.FullPath(file)));
            var folder = Path.GetDirectoryName(config.FullPath(file))!;
            foreach (Match m in Regex.Matches(text, @"<Import\s(?:[^""'>]|""[^""]*""|'[^']*')*>"))
            {
                // An Import with Sdk is of another package.
                if (Regex.IsMatch(m.Value, @"\sSdk=")) continue;
                foreach (var path in Regex.Match(m.Value, @"\sProjects?=(?:""(?<p>[^""]*)""|'(?<p>[^']*)')").Groups["p"].Value.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    var to = Config.Normal(Path.GetRelativePath(config.Directory, Path.GetFullPath(Path.Combine(folder, Config.Normal(path.Replace("$(MSBuildThisFileDirectory)", folder + "/").Replace("$(MSBuildThisFileFullPath)", config.FullPath(file)))))));
                    var pattern = new Regex("^" + Regex.Escape(to).Replace(@"\*\*/", "(.*/)?").Replace(@"\*", "[^/]*").Replace(@"\?", "[^/]") + "$");
                    foreach (var found in all.Where(f => pattern.IsMatch(f))) next.Push(found);
                }
            }
        }
        return reached;
    }

    /// <summary>
    /// Every code the company's files raise: an Error or Warning, comments aside, with the comment right above it
    /// ("doc: ..." or "&lt;code&gt;: ..."); a script's error, a quoted code and then its text, with the comment "# &lt;code&gt;: ...".
    /// </summary>
    public static IReadOnlyDictionary<string, CompanyCheck> Raised(Config config)
    {
        var result = new SortedDictionary<string, CompanyCheck>(StringComparer.Ordinal);
        var element = Element(config);
        foreach (var file in CustomFiles.Files(config))
        {
            var text = File.ReadAllText(config.FullPath(file));
            foreach (Match m in element.Matches(Inventory.StripComments(text)))
            {
                var code = Regex.Match(m.Groups["a"].Value, Checks.CodeAttribute + @"([^""]+)""");
                if (!code.Success) continue;
                var message = WebUtility.HtmlDecode(Regex.Match(m.Groups["a"].Value, @"\bText=""([^""]*)""").Groups[1].Value);
                // StripComments keeps every position, so the comment above is in the file's own text.
                var when = Regex.Match(text[..(m.Index + m.Value.IndexOf('<'))], $@"<!--\s*(?:doc|{Regex.Escape(code.Groups[1].Value)}):\s*(?<d>(?:(?!-->).)*?)\s*-->\s*$", RegexOptions.Singleline);
                result.TryAdd(code.Groups[1].Value, new CompanyCheck(m.Groups["k"].Value.ToLowerInvariant(), file, Inventory.LineOf(text, m.Index + m.Value.IndexOf('<')), message, Regex.Replace(when.Groups["d"].Value, @"\s+", " ")));
            }
        }
        if (!Directory.Exists(config.CompanyFolder)) return result;
        foreach (var file in Tree.Files(config.CompanyFolder).Where(f => Path.GetExtension(f) == ".ps1").Order(StringComparer.Ordinal))
        {
            var text = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(text, $@"['""](?<c>{Regex.Escape(config.CodePrefix)}[A-Z]+[0-9]{{3}})['""]\s+""(?<t>(?:[^""`]|`.)*)"""))
                result.TryAdd(m.Groups["c"].Value, new CompanyCheck("error", Config.Normal(Path.GetRelativePath(config.Directory, file)), Inventory.LineOf(text, m.Index), Regex.Replace(m.Groups["t"].Value, "`(.)", "$1"),
                    Regex.Match(text, $@"^\s*#\s*{m.Groups["c"].Value}:\s*(.*?)\s*$", RegexOptions.Multiline).Groups[1].Value));
        }
        return result;
    }
}

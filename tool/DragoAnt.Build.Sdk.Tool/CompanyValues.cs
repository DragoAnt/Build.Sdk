using System.Xml;
using System.Xml.Linq;

namespace DragoAnt.Build.Sdk.Tool;

/// <summary>The values of company/init.props.</summary>
internal static class CompanyValues
{
    /// <summary>The literal text of a property, conditional or not; null when the file does not set it.</summary>
    public static string? Of(Config config, string name)
    {
        if (!File.Exists(config.Values)) return null;
        try { return XDocument.Load(config.Values).Root!.Elements().Where(g => g.Name.LocalName == "PropertyGroup").SelectMany(g => g.Elements()).FirstOrDefault(p => p.Name.LocalName == name)?.Value; }
        catch (XmlException e) { throw new ConfigException($"company/init.props: {e.Message}"); }
    }

    static HashSet<string> Lists(Config config) => new[] { "Analyzers", "RulesError", "RulesWarn", "RulesSkip" }.Select(n => Generator.CopyName(config, n)).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The properties the company's files set while a project loads, with their place.</summary>
    static IEnumerable<(string At, XElement Property)> Sets(Config config)
    {
        foreach (var file in CustomFiles.Files(config))
        {
            XDocument text;
            try { text = XDocument.Load(config.FullPath(file), LoadOptions.SetLineInfo); }
            catch (XmlException e) { throw new ConfigException($"{file}: {e.Message}"); }
            foreach (var p in text.Descendants().Where(e => e.Parent?.Name.LocalName == "PropertyGroup" && !e.Ancestors().Any(a => a.Name.LocalName == "Target"))) yield return ($"{file}:{((IXmlLineInfo)p).LineNumber}: ", p);
        }
    }

    /// <summary>The lists of rules in a copy without the module that reads them.</summary>
    public static IEnumerable<string> WithoutModule(Config config) => config.Modules.GetValueOrDefault("Analyzers") ? []
        : Sets(config).Where(s => Lists(config).Contains(s.Property.Name.LocalName))
            .Select(s => $"{s.At}sets {s.Property.Name.LocalName}: the module Analyzers reads it, and the configuration leaves the module out; add 'Analyzers: on' under module: or delete the line");

    /// <summary>Lines about analyzers and rules that may not do what they say: everybody adds to the same lists, and the set of Microsoft's rules is a default by custom.</summary>
    public static IEnumerable<string> RuleHints(Config config)
    {
        var (lists, set) = (Lists(config), Generator.CopyName(config, "MicrosoftRules"));
        foreach (var (at, p) in Sets(config))
        {
            var (name, value, condition) = (p.Name.LocalName, p.Value.Trim(), p.Attribute("Condition"));
            if (p.AncestorsAndSelf().Any(a => a.Attribute("Condition")?.Value.Replace(" ", "").Contains($"'$({name})'==''", StringComparison.OrdinalIgnoreCase) == true)) continue;
            if (lists.Contains(name) && !value.Contains($"$({name})", StringComparison.OrdinalIgnoreCase))
                yield return $"{at}sets {name} without what others put in, so theirs is lost; to add, write <{name}{(condition != null ? $" {condition}" : "")}>$({name}){(value.Length > 0 ? ";" + value : "")}</{name}>";
            else if (string.Equals(name, set, StringComparison.OrdinalIgnoreCase))
                yield return $"{at}sets {name} without the condition of a default, so it wins over what others chose; for a default, write <{name} {new XAttribute("Condition", $"'$({name})'==''" + (condition != null ? $" AND ({condition.Value})" : ""))}>{value}</{name}>";
        }
    }
}

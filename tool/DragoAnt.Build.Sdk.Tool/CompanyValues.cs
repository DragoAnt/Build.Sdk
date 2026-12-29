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

    /// <summary>Lines of company/ about analyzers and rules that would not do what they say: everybody adds to the same lists, and the set of Microsoft's rules is a default.</summary>
    public static IEnumerable<string> RuleProblems(Config config)
    {
        var lists = new[] { "Analyzers", "RulesError", "RulesWarn", "RulesSkip" }.Select(n => Generator.CopyName(config, n)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var set = Generator.CopyName(config, "MicrosoftRules");
        foreach (var file in CustomFiles.Files(config))
        {
            XDocument text;
            try { text = XDocument.Load(config.FullPath(file), LoadOptions.SetLineInfo); }
            catch (XmlException e) { throw new ConfigException($"{file}: {e.Message}"); }
            foreach (var p in text.Descendants().Where(e => e.Parent?.Name.LocalName == "PropertyGroup" && !e.Ancestors().Any(a => a.Name.LocalName == "Target")))
            {
                var (name, value, at) = (p.Name.LocalName, p.Value.Trim(), $"{file}:{((IXmlLineInfo)p).LineNumber}: ");
                var isDefault = p.AncestorsAndSelf().Any(a => a.Attribute("Condition")?.Value.Replace(" ", "").Contains($"'$({name})'==''", StringComparison.OrdinalIgnoreCase) == true);
                if (lists.Contains(name) && !config.Modules.GetValueOrDefault("Analyzers"))
                    yield return $"{at}sets {name}: the module Analyzers reads it, and the configuration leaves the module out; add 'Analyzers: on' under module: or delete the line";
                else if (lists.Contains(name) && !isDefault && !value.Contains($"$({name})", StringComparison.OrdinalIgnoreCase))
                    yield return $"{at}sets {name} without what others put in, so theirs is lost; write <{name}>$({name}){(value.Length > 0 ? ";" + value : "")}</{name}>";
                else if (string.Equals(name, set, StringComparison.OrdinalIgnoreCase) && !isDefault)
                    yield return $"{at}sets {name} without the condition of a default, so no repository can choose another; write <{name} Condition=\"'$({name})'==''\">{value}</{name}>";
            }
        }
    }
}

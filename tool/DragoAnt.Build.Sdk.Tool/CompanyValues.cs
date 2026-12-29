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
        catch (System.Xml.XmlException e) { throw new ConfigException($"company/init.props: {e.Message}"); }
    }
}

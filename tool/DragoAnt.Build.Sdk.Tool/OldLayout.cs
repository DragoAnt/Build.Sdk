using System.Text.RegularExpressions;

namespace DragoAnt.Build.Sdk.Tool;

/// <summary>The company folder as 11.0 had it: company/chapters/ with a property for the chapter's name, and rule files named analyzers.&lt;name&gt;.props. A person moves it, by the table of the docs.</summary>
internal static class OldLayout
{
    const string Table = "https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/customizing.md#from-the-layout-of-110";

    public static string? Problem(Config config)
    {
        if (!Directory.Exists(config.CompanyFolder)) return null;
        var found = Tree.Files(config.CompanyFolder).Select(f => Config.Normal(Path.GetRelativePath(config.Directory, f))).Where(f => Regex.IsMatch(f, @"^company/(chapters/|(teams/(.+/)?)?analyzers\.[^/]+\.props$)"))
            .Concat(CustomFiles.Files(config).Where(f => Regex.IsMatch(Inventory.StripComments(File.ReadAllText(config.FullPath(f))), $@"[<(]{Regex.Escape(config.PropertyPrefix)}Chapter(?![A-Za-z0-9_.-])")).Select(f => $"{config.PropertyPrefix}Chapter in {f}"))
            .Order(StringComparer.Ordinal).ToList();
        return found.Count == 0 ? null : $"company/ has the layout of 11.0, which this content does not read. From 11.1.0 on a level between company and team is a folder of company/teams/, and its files are named init.*. Move the files by the table in {Table}. Found:{string.Concat(found.Select(f => "\n" + f))}";
    }
}

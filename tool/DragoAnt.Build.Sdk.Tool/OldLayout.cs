using System.Text.RegularExpressions;

namespace DragoAnt.Build.Sdk.Tool;

/// <summary>The company folder as 11.0 had it: company/chapters/ with a property for the chapter's name, and rule files named analyzers.&lt;name&gt;.props; and the files of rules, &lt;name&gt;.analyzers.props, that 11.1 had. A person moves it, by the docs.</summary>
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

    /// <summary>What a person has to write when Sdk/ still has the lists of files that a content before 11.2 had for each team; else empty.</summary>
    public static string Teams(Config config) => LockFile.Read(config.File)?.Files.ContainsKey($"{config.Prefix}.Core/res/teams.props") != true || TeamTree.Of(config).WithoutFolder(config).ToList() is not { Count: > 0 } files ? ""
        : $"From 11.2 on a build loads the file of its team alone, and that file imports what it builds on. No line imports the file of the folder in:{string.Concat(files.Select(f => $"{Environment.NewLine}  company/{f.File}: add {f.Line}"))}";

    /// <summary>The files of rules that no build loads any more: init.analyzers.props, and each one in company/teams/, where its name would make it a team.</summary>
    public static string? Rules(Config config)
    {
        if (!Directory.Exists(config.CompanyFolder)) return null;
        var files = Tree.Files(config.CompanyFolder).Select(f => Config.Normal(Path.GetRelativePath(config.Directory, f))).Where(f => Regex.IsMatch(f, @"^company/(init|teams/.+)\.analyzers\.props$", RegexOptions.IgnoreCase)).Order(StringComparer.Ordinal).ToList();
        if (files.Count == 0) return null;
        string To(string file) => file["company/".Length..] is "init.analyzers.props" ? "company/init.targets" : $"{file[..^".analyzers.props".Length]}.props, but a line that asks what the csproj says, $(IsTestsProject) for one, to {Path.GetFileName(file)[..^".analyzers.props".Length]}.targets";
        return $"From 11.2 on no build loads a file of rules of its own: a level has its .props and its .targets. Move the lines and delete the file. Of several lists that name a rule, Skip wins over Error, and Error over Warn, whoever wrote it:{string.Concat(files.Select(f => $"\n{f}: to {To(f)}"))}";
    }
}

namespace DragoAnt.Build.Sdk.Tool;

/// <summary>da-sdk: the tool of an SDK's maintainers. A repository that only uses an SDK needs it once, to migrate.</summary>
internal static class Program
{
    const string Usage = """
usage: da-sdk generate <config> [--check] [--force] [--kit <checkout>]
       da-sdk update <config> [<version>]
       da-sdk test <config> [--package <nupkg>] [--kit <checkout>]
       da-sdk pack <config> [<version>] [--out <dir>]
       da-sdk changes <config> [--from <tag>] [--write]
       da-sdk migrate <repository> [--migration <file>] [--dry-run] [--force]
                                   [--kit <checkout>]
       da-sdk --version

Makes and maintains a company's own copy of DragoAnt.Build.Sdk, and moves a
repository to an SDK.

Example:
  da-sdk update sdk.yml
  da-sdk test sdk.yml

  generate  writes Sdk/ beside the configuration: an MSBuild SDK package
            project, from the configuration and the content it pins (sdk); its
            reference pages, Sdk/docs/codes.md and properties.md; and the lock
            (the tool, the content, the hash of each file). Lists the files
            that change.
            --check writes nothing and exits 1 when a file would change.
            A file changed by hand stops the run (exit 3); --force discards it.
  update    pins another content, the version named or the newest stable one,
            and generates. Exit 1, 2 or 3: nothing changed.
  test      checks the copy as its CI does: generate --check; the package,
            packed to a scratch folder, or --package; a repository that restores
            it; the one shape of every check, with a docs section per code; and
            the test projects in tests/ (with DA_SDK_PACKAGE and DA_SDK_VERSION
            set). Exit 1: a check failed.
  pack      packs Sdk/ and company/ into <out>/<id>.<version>.nupkg. Default
            out: dist/ beside the configuration. Default version: the
            VersionPrefix of Directory.Version.props beside it.
  changes   lists the files changed since the last stable version tag (or
            --from) by who gets them: everyone, the teams in a folder, one team.
            Exit 1: CHANGES.md beside the configuration has no heading for the
            version (the VersionPrefix of Directory.Version.props), or no
            section for one of them. --write adds both, and you write the text.
  migrate   changes a git repository to the SDK as a migration.yml says:
            folders, names, check codes, switches. Without --migration: from the
            releases before 11.0.0 to the version its global.json pins.
            Files that ship in a package are only reported (exit 3), and so are
            what conflicts, left in place (exit 4). --dry-run writes nothing;
            --force takes a repository with uncommitted changes.
  --kit     the content of a checkout instead of the pinned package
            DragoAnt.Build.Sdk, which NuGet restores with the repository's own
            sources and credentials.

Exit code: 0 done; 1 wrong arguments, a wrong configuration or a failed check;
2 it cannot be done; 3 and 4 as named above.
Docs: https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/generate-sdk.md
""";

    public static int Main(string[] args) => Run(args, Console.Out, Console.Error);

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            (args.Length == 0 ? error : output).Write(Usage);
            return args.Length == 0 ? 1 : 0;
        }
        if (args.Skip(1).Any(a => a is "-h" or "--help"))
        {
            output.Write(Usage);
            return 0;
        }
        if (args[0] == "--version")
        {
            output.WriteLine(Kit.ToolVersion);
            return 0;
        }
        int Wrong(string what)
        {
            error.WriteLine($"da-sdk: {what} (see da-sdk --help)");
            return 1;
        }
        (string[] Values, string[] Flags, int Most) takes = args[0] switch
        {
            "generate" => ([], ["--check", "--force"], 1),
            "update" => ([], [], 2),
            "test" => (["--package"], [], 1),
            "pack" => (["--out"], [], 2),
            "changes" => (["--from"], ["--write"], 1),
            "migrate" => (["--migration"], ["--dry-run", "--force"], 1),
            _ => ([], [], 0),
        };
        if (takes.Most == 0) return Wrong($"unknown command '{args[0]}'");
        var values = new Dictionary<string, string>();
        var positional = new List<string>();
        for (var i = 1; i < args.Length; i++)
        {
            var a = args[i];
            if (a == "--kit" && args[0] != "update" || takes.Values.Contains(a))
            {
                if (i + 1 >= args.Length) return Wrong($"{a} needs a value");
                values[a] = args[++i];
            }
            else if (takes.Flags.Contains(a)) values[a] = "";
            else if (a.StartsWith('-')) return Wrong($"{args[0]} has no option '{a}'");
            else positional.Add(a);
        }
        if (positional.Count == 0 || positional.Count > takes.Most) return Wrong($"{args[0]}: name one {(args[0] == "migrate" ? "repository" : "configuration file")}");
        try
        {
            if (args[0] == "update") return Content.Update(positional[0], positional.ElementAtOrDefault(1), output, error);
            var checkout = values.GetValueOrDefault("--kit");
            // Packs what generate wrote, so it needs no content.
            if (args[0] == "pack") return Pack.Run(positional[0], positional.ElementAtOrDefault(1), values.GetValueOrDefault("--out"), output, error);
            if (args[0] == "changes") return Changes.Run(positional[0], values.GetValueOrDefault("--from"), values.ContainsKey("--write"), output);
            if (args[0] == "migrate")
                return Migrate.Run(positional[0], values.GetValueOrDefault("--migration") ?? Path.Combine((checkout != null ? Kit.OfCheckout(checkout) : Kit.OfPackage(Content.PinnedBy(positional[0]), positional[0])).Root, Migration.FileName),
                    values.ContainsKey("--dry-run"), values.ContainsKey("--force"), output);
            // Before anything else of the configuration is read: a tool too old for the content says so and nothing more.
            var kit = Kit.Of(positional[0], checkout);
            return args[0] == "generate" ? Generator.Run(new GenerateOptions(positional[0], kit, values.ContainsKey("--check"), values.ContainsKey("--force")), output, error)
                : TestSdk.Run(positional[0], values.GetValueOrDefault("--package"), kit, output);
        }
        catch (ConfigException e)
        {
            error.WriteLine("da-sdk: " + e.Message);
            return 1;
        }
        catch (CannotException e)
        {
            error.WriteLine("da-sdk: " + e.Message);
            return 2;
        }
    }
}

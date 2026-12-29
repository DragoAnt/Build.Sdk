using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace DragoAnt.Build.Sdk.Tool;

internal sealed record Outcome(bool Ok, string What, string Detail = "")
{
    /// <summary>Said, and no failure: it can be on purpose.</summary>
    public static Outcome Warning(string what, IEnumerable<string> lines) => new(true, what, string.Join("\n", lines)) { Warns = true };

    public bool Warns { get; init; }

    public static Outcome Listed(string what, IReadOnlyCollection<string> problems) => new(problems.Count == 0, what, string.Join("\n", problems));
}

/// <summary>
/// da-sdk test: everything a copy's CI and its maintainer check, in one command: the generated folder is what the
/// configuration generates; the package, packed here or given, holds its files; a repository that restores it, from a feed
/// and into a package folder of its own, gets the modules and the company's hooks; what company/ holds arrives there (Consumer,
/// CompanyContent); every check has the one shape (Shape) and its docs section; then the company's own test projects in tests/, with DA_SDK_PACKAGE and DA_SDK_VERSION set.
/// The scratch builds see no CI variable. One line per check. Exit 0: all passed.
/// </summary>
internal static class TestSdk
{
    public static int Run(string configPath, string? package, Kit kit, TextWriter output)
    {
        var config = Config.Load(configPath);
        var failed = 0;
        void Say(Outcome o)
        {
            output.WriteLine((o.Warns ? "warn: " : o.Ok ? "ok:   " : "FAIL: ") + o.What + (o.Ok && !o.Warns || o.Detail.Trim().Length == 0 ? "" : "\n      " + o.Detail.Trim().Replace("\n", "\n      ")));
            if (!o.Ok) failed++;
        }
        int Result()
        {
            output.WriteLine(failed == 0 ? "da-sdk test: every check passed" : $"da-sdk test: {failed} check(s) failed");
            return failed == 0 ? 0 : 1;
        }

        var log = new StringWriter();
        Say(new Outcome(Generator.Run(new GenerateOptions(configPath, kit, Check: true, Force: false), log, log) == 0, $"{GeneratedFolder.Name}/ is what {Path.GetFileName(config.File)} generates", log.ToString()));
        if (!File.Exists(Path.Combine(config.GeneratedPath, "Sdk.props"))) return Result();
        if (CustomFiles.Hints(config) is { Count: > 0 } hints) Say(Outcome.Warning("a line or a file in company/ may not do what it says", hints));

        var scratch = Path.Combine(Path.GetTempPath(), "da-sdk-test-" + Guid.NewGuid().ToString("N")[..12]);
        try
        {
            if (package == null)
            {
                log = new StringWriter();
                var version = File.Exists(Path.Combine(config.Directory, "Directory.Version.props")) ? null : "0.0.1-test";
                var packed = Pack.Run(configPath, version, Path.Combine(scratch, "dist"), log, log) == 0;
                Say(new Outcome(packed, "it packs", log.ToString()));
                if (!packed) return Result();
                package = log.ToString().Trim();
            }
            else if (!File.Exists(package)) throw new ConfigException($"da-sdk test: no package '{package}'");
            package = Path.GetFullPath(package);
            var unpacked = Path.Combine(scratch, "unpacked");
            ZipFile.ExtractToDirectory(package, unpacked);
            var nuspec = File.ReadAllText(Directory.EnumerateFiles(unpacked, "*.nuspec").Single());
            var id = Regex.Match(nuspec, "<id>([^<]+)</id>").Groups[1].Value;
            var packageVersion = Regex.Match(nuspec, "<version>([^<]+)</version>").Groups[1].Value;

            var consumer = new Consumer(kit, config, scratch, package, id, packageVersion);
            var tests = Directory.Exists(Path.Combine(config.Directory, "tests"))
                ? Tree.Entries(Path.Combine(config.Directory, "tests")).Where(e => Regex.IsMatch(e.Extension, @"^\.(cs|fs|vb)proj$") && !Tree.IsLink(e)).Select(e => e.FullName).Where(f => !Regex.IsMatch(Config.Normal(f), "/(bin|obj)/")).Order(StringComparer.Ordinal).ToList() : [];
            // Independent of each other: each works in a folder of its own.
            Func<IEnumerable<Outcome>>[] checks =
            [
                () => Content(config, unpacked, nuspec, id),
                () => [Outcome.Listed("every check has the one shape", Shape.Problems(config))],
                () => [Outcome.Listed("every code has its docs section", Undocumented(config))],
                () => File.Exists(config.FullPath(Changes.FileName)) ? [Outcome.Listed($"{Changes.FileName} starts with this version, and says what changes for whom", Changes.Problems(config, packageVersion).ToList())] : [],
                () => [Outcome.Listed("no value of company/init.props is written in Sdk/", CompanyContent.Leaks(kit, config)), Outcome.Listed("no package is in two lists", CompanyContent.Twice(config))],
                () => CompanyContent.Pipeline(configPath, config, Path.Combine(scratch, "pipeline")),
                consumer.Modules, consumer.Teams, consumer.Families, consumer.Banned, consumer.LegacyFolder, consumer.Readme,
                // One after the other: they may build the same project.
                () => tests.Select(t => CompanyTests(config, t, package, packageVersion)),
            ];
            foreach (var outcomes in checks.Select(c => Task.Run(() => c().ToList())).ToList().Select(t => t.GetAwaiter().GetResult()))
                foreach (var o in outcomes) Say(o);
        }
        finally
        {
            try { Directory.Delete(scratch, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return Result();
    }

    static IEnumerable<Outcome> Content(Config config, string unpacked, string nuspec, string id)
    {
        yield return new(id == config.PackageId && nuspec.Contains("<packageType name=\"MSBuildSdk\"", StringComparison.Ordinal), $"the package is the MSBuild SDK {config.PackageId}", $"it is {id}");
        var want = Layout.PackageFiles(config).ToDictionary(f => f.PackagePath, f => f.File);
        var got = new[] { "Sdk", "company" }.Select(d => Path.Combine(unpacked, d)).Where(Directory.Exists).SelectMany(d => Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories)).ToDictionary(f => Config.Normal(Path.GetRelativePath(unpacked, f)));
        var differ = want.Keys.Union(got.Keys).Order(StringComparer.Ordinal).Where(p => !want.TryGetValue(p, out var a) || !got.TryGetValue(p, out var b) || !File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b))).ToList();
        yield return Outcome.Listed($"it holds {GeneratedFolder.Name}/ and the company's files, byte for byte", differ);
    }

    /// <summary>A code of the SDK has its section in the generated page, one of company/ a heading in a page of docs/, when the repository has that folder.</summary>
    static List<string> Undocumented(Config config)
    {
        var page = File.ReadAllText(Path.Combine(config.GeneratedPath, "docs", "codes.md"));
        var docs = config.FullPath("docs");
        var pages = Directory.Exists(docs) ? string.Concat(Tree.Files(docs).Where(f => Path.GetExtension(f) == ".md").Select(f => File.ReadAllText(f) + "\n")) : null;
        IEnumerable<string> Codes(string from) => Layout.PackageFiles(config).Where(f => f.PackagePath.StartsWith(from, StringComparison.Ordinal) && Path.GetExtension(f.File) is (".props" or ".targets" or ".ps1"))
            .SelectMany(f => Regex.Matches(Inventory.StripComments(File.ReadAllText(f.File)), $@"(?:(?:Code|Include)=""|['""]){Regex.Escape(config.CodePrefix)}[A-Z]+[0-9]{{3}}(?=['"":])"))
            .Select(m => m.Value[m.Value.IndexOf(config.CodePrefix, StringComparison.Ordinal)..]).Distinct().Where(c => !page.Contains($"\n### {c}\n", StringComparison.Ordinal)).Order(StringComparer.Ordinal);
        return [.. Codes("Sdk/").Select(c => $"{c}: no section in {GeneratedFolder.Name}/docs/codes.md"),
            .. Codes("company/").Where(c => pages != null && !Regex.IsMatch(pages, $@"(?m)^#+ .*(?<![A-Za-z0-9]){c}(?![A-Za-z0-9])")).Select(c => $"{c}: a check of company/, and no page of docs/ has a heading with it: write '### {c}' and what a reader has to do")];
    }

    /// <summary>A property of what msbuild -getProperty prints: JSON, at times below a line of MSBuild's own.</summary>
    static string Property(string output, string name) => output.IndexOf('{') is >= 0 and var start && output.LastIndexOf('}') is var end && end > start
        ? JsonNode.Parse(output[start..(end + 1)])?["Properties"]?[name]?.ToString() ?? "" : "";

    static Outcome CompanyTests(Config config, string project, string package, string version)
    {
        var name = Config.Normal(Path.GetRelativePath(config.Directory, project));
        var env = new Dictionary<string, string> { ["DA_SDK_PACKAGE"] = package, ["DA_SDK_VERSION"] = version };
        // Built whole, so a test never passes on the program of the run before.
        var r = Exec("dotnet", config.Directory, env, "build", project, "--no-incremental", "-nologo");
        // Known after the restore: a Microsoft.Testing.Platform project is a program that runs its tests, and Microsoft.NET.Test.Sdk makes a VSTest project a program that runs none.
        string Properties(string framework) => Exec("dotnet", config.Directory, null, ["msbuild", project, "-nologo", "-getProperty:OutputType", "-getProperty:IsTestProject", "-getProperty:IsTestingPlatformApplication", "-getProperty:TargetFramework", "-getProperty:TargetFrameworks", .. framework.Length > 0 ? [$"-p:TargetFramework={framework}"] : Array.Empty<string>()]).Output;
        var all = Properties("");
        // Also a project that names one of its frameworks: dotnet run wants to hear it.
        var frameworks = Property(all, "TargetFrameworks");
        foreach (var framework in (frameworks.Length > 0 && Property(all, "TargetFramework") is { Length: > 0 } named ? named : frameworks).Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).DefaultIfEmpty(""))
        {
            if (r.Code != 0) break;
            var kind = Properties(framework);
            bool Is(string property, string value) => Regex.IsMatch(Property(kind, property), $"^{value}$", RegexOptions.IgnoreCase);
            string[] only = framework.Length > 0 ? ["--framework", framework] : [];
            if (!Is("IsTestingPlatformApplication", "true") && Is("IsTestProject", "true")) r = Exec("dotnet", config.Directory, env, ["test", project, "--no-build", .. only, "--", "RunConfiguration.TreatNoTestsAsError=true"]);
            else if (Is("OutputType", "(Win)?Exe")) r = Exec("dotnet", config.Directory, env, ["run", "--project", project, "--no-build", .. only]);
            else r = (1, $"It is no program and no test project, so nothing ran. MSBuild says:\n{kind}");
            // The runner inside an xunit.v3 program passes without a test; the others fail.
            if (r.Code == 0 && Regex.IsMatch(r.Output, @"=== TEST EXECUTION SUMMARY ===\s+\S.*? Total: 0\b")) r = (1, r.Output + "It ran no test.");
        }
        return new(r.Code == 0, $"{name} passes", string.Join("\n", r.Output.Split('\n').TakeLast(60)));
    }

    /// <summary>Runs a program; with clean prefixes, without the CI's variables and those of the prefixes.</summary>
    internal static (int Code, string Output) Exec(string file, string dir, IReadOnlyDictionary<string, string>? env, params string[] args) => Exec(file, dir, env, args, clean: []);

    internal static (int Code, string Output) Exec(string file, string dir, IReadOnlyDictionary<string, string>? env, string[] args, params string[] clean)
    {
        var psi = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = dir };
        foreach (var a in args) psi.ArgumentList.Add(a);
        if (clean.Length > 0) CiEnvironment.Clean(psi, clean);
        foreach (var (name, value) in env ?? new Dictionary<string, string>()) psi.Environment[name] = value;
        using var p = Process.Start(psi)!;
        var error = p.StandardError.ReadToEndAsync();
        var o = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return (p.ExitCode, o + error.Result);
    }
}

using System.Text.Json.Nodes;

namespace DragoAnt.Build.Sdk.Tool.Tests;

/// <summary>Defects a review of a company's copy found: what a project gets by its framework, its symbols and its own files.</summary>
public sealed class ThirdReviewTests : IDisposable
{
    readonly Scratch scratch = new();

    public void Dispose() => scratch.Dispose();

    string Copy()
    {
        var c = TestKit.Config(scratch, "c", [.. TestKit.Minimal, "module Roslyn on"]);
        Assert.Equal(0, TestKit.DaSdk("generate", c).Code);
        return c;
    }

    static List<JsonNode> Items(string dir, string project, string type)
    {
        var o = ConsumerWinsTests.Run(dir, null, "msbuild", project, "-nologo", "-getItem:" + type).Output;
        return [.. JsonNode.Parse(o[o.IndexOf('{')..])!["Items"]![type]!.AsArray().Select(i => i!)];
    }

    [Theory]
    [InlineData("netstandard2.0", 0)]
    [InlineData("netstandard2.1", 0)]
    [InlineData("net48", 0)]
    [InlineData("net8.0", 1)]
    [InlineData("net10.0-windows", 1)]
    public void The_using_of_the_trimming_members_comes_where_the_framework_has_them(string framework, int count)
    {
        var dir = RepositoryWinsTests.Repo(Copy(), "repo", "App.csproj", $"<TargetFramework>{framework}</TargetFramework>", "", "");
        Assert.Equal(count, Items(dir, "App.csproj", "Using").Count(i => $"{i["Identity"]}" == "System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes"));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("<DebugType>embedded</DebugType>", false)]
    [InlineData("<DebugType>none</DebugType>", false)]
    public void An_analyzer_packs_its_symbol_file_when_its_build_writes_one(string debugType, bool packs)
    {
        var dir = RepositoryWinsTests.Repo(Copy(), "repo", "App.csproj", debugType, "<Import Project=\"$(CodeAnalyzerCommonPropsPath)\" />", "");
        Assert.Equal(packs, Items(dir, "App.csproj", "None").Any(i => $"{i["Identity"]}".EndsWith("App.pdb", StringComparison.Ordinal) && $"{i["Pack"]}" == "true"));
        Assert.Contains(Items(dir, "App.csproj", "None"), i => $"{i["Identity"]}".EndsWith("App.dll", StringComparison.Ordinal) && $"{i["Pack"]}" == "true");
    }

    [Fact]
    public void The_runner_configuration_beside_a_test_project_is_copied()
    {
        var dir = RepositoryWinsTests.Repo(Copy(), "repo", "App.Tests.csproj", "<TargetFramework>net10.0</TargetFramework>", "", "");
        Assert.DoesNotContain(Items(dir, "App.Tests.csproj", "Content"), i => $"{i["Identity"]}" == "xunit.runner.json");
        File.WriteAllText(Path.Combine(dir, "xunit.runner.json"), "{}\n");
        Assert.Equal("PreserveNewest", $"{Assert.Single(Items(dir, "App.Tests.csproj", "Content"), i => $"{i["Identity"]}" == "xunit.runner.json")["CopyToOutputDirectory"]}");
    }
}

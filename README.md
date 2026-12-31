# DragoAnt.Build.Sdk

[![CI](https://img.shields.io/github/actions/workflow/status/DragoAnt/Build.Sdk/ci.yml?branch=main)](https://github.com/DragoAnt/Build.Sdk/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/DragoAnt/Build.Sdk?filter=v*)](https://github.com/DragoAnt/Build.Sdk/releases)
[![NuGet](https://img.shields.io/nuget/v/DragoAnt.Build.Sdk)](https://www.nuget.org/packages/DragoAnt.Build.Sdk)
[![License](https://img.shields.io/github/license/DragoAnt/Build.Sdk)](./LICENSE)

Shared MSBuild settings for .NET repositories that publish NuGet packages: nuget.org-ready package metadata, versions from release tags, and [Microsoft.Testing.Platform](https://learn.microsoft.com/dotnet/core/testing/microsoft-testing-platform-intro) tests with coverage. Delivered as an [MSBuild project SDK](https://learn.microsoft.com/visualstudio/msbuild/how-to-use-project-sdk) pinned in `global.json`.

## Use it

One repository needs three files and no tool ([the complete files, the author properties and the module switches](./docs/how-tos/direct-use.md)).

`global.json` pins the version:

```json
{
  "sdk": { "version": "11.0.100", "rollForward": "latestFeature" },
  "msbuild-sdks": { "DragoAnt.Build.Sdk": "11.2.0" },
  "test": { "runner": "Microsoft.Testing.Platform" }
}
```

`Directory.Build.props` says who you are and imports the SDK; `Directory.Build.targets` imports its other half:

```xml
<!-- Directory.Build.props -->
<Project>
  <PropertyGroup>
    <ManufacturerName>Jane Doe</ManufacturerName>
    <PackageLicenseExpression>Apache-2.0</PackageLicenseExpression>
  </PropertyGroup>
  <Import Project="Sdk.props" Sdk="DragoAnt.Build.Sdk" />
</Project>

<!-- Directory.Build.targets -->
<Project>
  <Import Project="Sdk.targets" Sdk="DragoAnt.Build.Sdk" />
</Project>
```

A library that ships as a package sets `<IsPackable>true</IsPackable>` in its csproj. The package is neutral: what you build carries your name, license and icon or none, and no rule about your code is switched on for you. Version 11.0 supports the .NET SDK 11 and 10 ([Supported .NET SDKs](./docs/concepts/sdk.md#supported-net-sdks)).

[The quickstart](./docs/quickstart.md) walks through the first build, test and pack; [`samples/MinimalLibrary`](./samples/MinimalLibrary) is a complete repository with every check passing.

## Requirements

| What | Needed |
| --- | --- |
| .NET SDK | 10 or 11. The oldest one the tests run with is 10.0.116, the newest 11.0.101; an SDK before 10 is not tested |
| System | Windows or Linux. macOS is not tested |
| Projects | SDK-style (`<Project Sdk="Microsoft.NET.Sdk">`), built with `dotnet`; the MSBuild of Visual Studio is not tested. Test projects of xUnit v3 target `net8.0` or later |
| Files | a `global.json` that pins the version and has `"test": { "runner": "Microsoft.Testing.Platform" }`, without which `dotnet test` fails on SDK 11, and the two `Directory.Build` files above |
| NuGet feed | nuget.org, or a feed of yours that has the package, reachable before the first build |
| Git | not needed to build. With it a package names its commit and repository |
| For a [copy of your own](./docs/how-tos/generate-sdk.md) only | the tool `DragoAnt.Build.Sdk.Tool`, which runs on .NET 10 or later |

## Releases

The table needs no configuration. `VersionPrefix` is the version you release next, here `1.4.0`; it is optional.

| What you do | Version of the packages | With no `VersionPrefix` | Published |
| --- | --- | --- | --- |
| Build on your machine | `9999.0.0` | `9999.0.0` | never |
| Open pull request 15 | `1.4.0-pr.15.<run>` | `0.0.0-pr.15.<run>` | no |
| Push to `main` | `1.4.0-ci.<run>` | `0.0.0-ci.<run>` | no |
| Publish the GitHub release `v1.4.0` | `1.4.0` | `1.4.0` | by your release workflow |
| `dotnet pack -c Release -p:Version=1.4.0-beta.1` | `1.4.0-beta.1` | `1.4.0-beta.1` | by you, by hand |

The two workflows and the push of a beta: [Release it](./docs/how-tos/direct-use.md#release-it).

## Key features

- **Packages that pass nuget.org's rules by default.** Your name, license and icon from three properties, README, [Source Link](https://learn.microsoft.com/dotnet/standard/library-guidance/sourcelink), symbols, repository and release-notes links, [package validation](https://learn.microsoft.com/dotnet/fundamentals/apicompat/package-validation/overview) and [NuGet audit](https://learn.microsoft.com/nuget/concepts/auditing-packages). [Packaging](./docs/reference/packaging.md)
- **Versions from release tags.** Publish the release `v1.4.0` and the packages are `1.4.0`; nothing to configure ([above](#releases)). [Versioning](./docs/reference/versioning.md)
- **Tests on Microsoft.Testing.Platform v2.** Projects named `*.Tests` become [xUnit v3](https://xunit.net/docs/getting-started/v3/microsoft-testing-platform) test projects with coverage, TRX and JUnit reports, an assertion library and [NSubstitute](https://nsubstitute.github.io/). [Testing](./docs/reference/testing.md)
- **Build checks that keep a repository consistent.** Target frameworks declared once, banned packages, prerelease dependencies on a stable branch, `TreatWarningsAsErrors` drift. [Build defaults and checks](./docs/reference/build.md)
- **Rules for the code, off until you ask.** Microsoft's analyzers by one property, and seven analyzer packages by name; a company, a group of teams and a team can each choose rules, for test projects too, and add packages of their own. [Analyzers and rule severities](./docs/how-tos/analyzers.md)
- **A few modules, switched by one property each.** Core, the CI vendors (GitHub, GitLab), CI metadata, local files, packaging, testing, Roslyn components, EF migrations, central versions for Microsoft packages, and a check of a repository's own versions. [Modules](./docs/reference/modules.md)
- **One version line to update.** The [`DragoAnt.Build.Sdk`](https://www.nuget.org/packages/DragoAnt.Build.Sdk) package is pinned to an exact version in `global.json` and imported by two lines; optional modules are switched on with a property. The SDK is downloaded while projects load, so a clean machine needs your NuGet feed. [SDK delivery](./docs/concepts/sdk.md)

## Several repositories

| Your repositories share | Do |
| --- | --- |
| an owner, an icon and a few defaults | publish a small [company SDK](./docs/how-tos/company-sdk.md) that sets them and imports this one |
| the rule that every package they load is your own | generate [a copy of your own](./docs/how-tos/generate-sdk.md): your names, the modules you want, your teams' settings and your own checks, from one file, with no name of this SDK |

A copy is written by the `da-sdk` tool ([`DragoAnt.Build.Sdk.Tool`](https://www.nuget.org/packages/DragoAnt.Build.Sdk.Tool)) from the version of `DragoAnt.Build.Sdk` its `sdk.yml` pins. The two have versions of their own: a new SDK seldom needs a new tool, and a newer tool reads every older SDK ([the promise](./docs/how-tos/generate-sdk.md#the-tool-and-the-content)). Only the maintainers of a copy need the tool. [Company modes](./docs/concepts/company-modes.md) compares the two ways.

## Agent skills

Two skills in the open [Agent Skills](https://agentskills.io) format teach a coding agent to work with the SDK:

| Skill | For |
| --- | --- |
| [`dragoant-build-sdk`](./skills/dragoant-build-sdk/SKILL.md) | a repository that uses the published SDK: set it up, version, rules, read a `DASDK…` code, update, remove |
| [`dragoant-build-sdk-company`](./skills/dragoant-build-sdk-company/SKILL.md) | a company's own copy made with `da-sdk`, and whether one is needed |

The package has them in `skills/`, at the version you use: `~/.nuget/packages/dragoant.build.sdk/<version>/skills/`. Copy the folder of the skill you need. For Claude Code it goes into `.claude/skills/` of the repository, or `~/.claude/skills/` for all of yours; another agent that reads the format has a skills folder of its own.

## Documentation

[docs/README.md](./docs/README.md) lists the pages: how-tos, concepts, reference and troubleshooting. Every property is in the [property reference](./docs/reference/properties.md), every warning and error in the [code reference](./docs/reference/codes.md). Moving a repository from the plain-files kit of 0.4.0 and earlier to the SDK: [migration guide](./docs/how-tos/migrating-to-sdk.md). Coming from MSBuild.Routine: [migration guide](./docs/how-tos/migrating-from-msbuild-routine.md).

## Contributing

See [CONTRIBUTING.md](./CONTRIBUTING.md). Changes are listed in [CHANGELOG.md](./CHANGELOG.md).

## License

[MIT](./LICENSE)

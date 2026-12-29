---
name: dragoant-build-sdk
description: Use the published DragoAnt.Build.Sdk MSBuild SDK in a .NET repository. Use when global.json or Directory.Build.props names DragoAnt.Build.Sdk, when a build reports a DASDK code such as DASDKVER006, or when somebody wants to add the SDK to a repository, set package metadata, versions from release tags, test projects, analyzers or rule severities with it, update it, or remove it. For a company's own renamed copy made with da-sdk, use dragoant-build-sdk-company.
---

# DragoAnt.Build.Sdk in one repository

One package, pinned in `global.json` and imported by two files, gives a repository package metadata, versions from release tags, Microsoft.Testing.Platform tests and build checks. No tool, no generated files.

Documentation: <https://github.com/DragoAnt/MSBuildKit/tree/main/docs>.

## Before you change anything

1. Read `global.json`, every `Directory.*.props` and `Directory.*.targets`, and one library and one test csproj.
2. `msbuild-sdks` names **another** SDK that imports this one or is a copy of it: the version, the owner and the property prefix come from there. Do not add `DragoAnt.Build.Sdk` beside it.
3. Check the .NET SDK: version 11.x supports the .NET SDK 11 and 10 ([supported SDKs](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/concepts/sdk.md#supported-net-sdks)).

## Add it

Three files at the root. Take the newest version: `dotnet package search DragoAnt.Build.Sdk --exact-match`. It is exact, never a range.

`global.json`:

```json
{
  "sdk": { "version": "11.0.100", "rollForward": "latestFeature" },
  "msbuild-sdks": { "DragoAnt.Build.Sdk": "11.2.0" },
  "test": { "runner": "Microsoft.Testing.Platform" }
}
```

`Directory.Build.props`, with the repository's own values **above** the import:

```xml
<Project>
  <PropertyGroup>
    <ManufacturerName>Jane Doe</ManufacturerName>
    <PackageLicenseExpression>Apache-2.0</PackageLicenseExpression>
  </PropertyGroup>
  <Import Project="Sdk.props" Sdk="DragoAnt.Build.Sdk" />
</Project>
```

`Directory.Build.targets`:

```xml
<Project>
  <Import Project="Sdk.targets" Sdk="DragoAnt.Build.Sdk" />
</Project>
```

Then:

- **A library that ships** has `<IsPackable>true</IsPackable>`, a `<Description>` and a `package.readme.md` beside its csproj. `IsPackable` is `false` by default.
- **A test project** is one by its name, `*.Tests`, `*.UnitTests` or `*.IntegrationTests`. It needs only its `TargetFramework` and the `ProjectReference`: xUnit v3, coverage, AwesomeAssertions and NSubstitute come with the SDK. Remove the repository's own references and versions of these ([testing](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/reference/testing.md)).
- **An existing repository**: delete what the SDK now sets, one group at a time, and compare the packages from before and after.

Check it: `dotnet build -c Release`, `dotnet test --solution <name>.slnx -c Release`, `dotnet pack -c Release -o artifacts`. The packages are `9999.0.0`; that is right on a developer machine. [All files of a minimal repository](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/direct-use.md#the-files).

### A .NET tool

The csproj has what makes it a tool and nothing the SDK knows already: no authors, license, icon, repository URL or readme items.

```xml
<PropertyGroup>
  <OutputType>Exe</OutputType>
  <PackAsTool>true</PackAsTool>
  <ToolCommandName>acme</ToolCommandName>
  <RollForward>Major</RollForward>
  <DASDK_PackageReadmeSourcePath>$(MSBuildProjectDirectory)/../../README.md</DASDK_PackageReadmeSourcePath>
</PropertyGroup>
```

- The last line takes the repository's README as the package readme. Its links must be absolute then.
- `<command> --version` prints `9999.0.0` on a developer machine. Install the packed tool from a local folder once and run it: a file that is missing in the package shows only then.

### Move a repository to it

1. Pack before and after with the same version, `dotnet pack -c Release -p:Version=1.2.3 -o <folder>`, and compare the file lists and the `.nuspec` of each package. Only `commit` and `branch` may differ, and the year of `Copyright` when it was written by hand.
2. Delete from `Directory.Build.props` what the SDK sets: `Copyright`, `Nullable`, `ImplicitUsings`, `LangVersion`, `EnforceCodeStyleInBuild`; from `Directory.Packages.props` the versions the build reports as `DASDKDUP001`.
3. `global.json` stays at the root of the git repository, also when the solution is in `src/`. The command line does not find `msbuild-sdks` in a `global.json` below the folder it runs in.
4. What several repositories repeat after that belongs into [a company SDK](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/company-sdk.md), not into each of them.

## What the repository sets

| Want | Set, above the import | More |
| --- | --- | --- |
| who owns the packages | `ManufacturerName`, `PackageLicenseExpression`, `PackageIconPath` | [who you are](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/direct-use.md#say-who-you-are) |
| a module on or off | `DASDK_Module_EF`, `DASDK_Module_Roslyn`, … `true` or `false` | [the switches](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/direct-use.md#switch-modules) |
| another assertion or mocking library | `DASDK_TestsAssertions`, `DASDK_TestsMocking` | [testing](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/reference/testing.md#what-a-test-project-gets) |
| more stable branches than `main` | `DASDK_IsStableBranchRegex` | [defaults](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/direct-use.md#what-it-sets-and-what-it-leaves-to-you) |
| anything else | the first value set wins | [customizing](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/customizing.md#overriding-a-default), [all properties](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/reference/properties.md) |

A module switch below the import or in a csproj has no effect. The root is the folder of the **nearest** `global.json`: a second one in a subfolder needs the same `msbuild-sdks` entry ([the root](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/concepts/sdk.md#the-repository-root)).

## Versions

Nothing to configure. The release tag `v1.4.0` packs `1.4.0`, `main` packs `<VersionPrefix>-ci.<run>`, pull request 15 packs `<VersionPrefix>-pr.15.<run>`, a developer machine always `9999.0.0`.

- `VersionPrefix` is the next version to release. It is optional and goes into `Directory.Version.props`. Never write `<Version>` into a csproj.
- A beta by hand: `dotnet pack -c Release -p:Version=1.4.0-beta.1`.
- See what a CI would compute: `dotnet msbuild <csproj> -getProperty:PackageVersion -p:DASDK_IsDevEnv=False`.
- [The CI and release workflows](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/direct-use.md#release-it), [other strategies and CI systems](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/reference/versioning.md).

## Analyzers and rules

No rule is on until somebody asks. In `Directory.Build.props`, above the import:

```xml
<DASDK_MicrosoftRules>recommended</DASDK_MicrosoftRules>
<DASDK_Analyzers>$(DASDK_Analyzers);Meziantou</DASDK_Analyzers>
<DASDK_RulesError>$(DASDK_RulesError);CA1305;MA0002</DASDK_RulesError>
```

- `DASDK_RulesError`, `DASDK_RulesWarn` and `DASDK_RulesSkip` hold rule ids alone. Write them always with `$(DASDK_RulesError);` in front, or the line drops what the others put in. Everybody adds to them; `Skip` wins over `Error`, and `Error` over `Warn`, whoever wrote it.
- A named analyzer reports only the rules in a list. To look at all of them once: `dotnet build --no-incremental -p:DASDK_Analyzers=Meziantou -p:DASDK_AnalyzerRules=all`.
- What counts in a project: `dotnet build <csproj> -getProperty:DASDK_Rules` prints `CA1305=error;MA0002=error`.
- A severity in `.editorconfig` beats the lists, with the warning `DASDKRULE004`. Keep a rule in one place, the lists.
- [The analyzers by name, rule files, one finding silenced](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/analyzers.md).

## A `DASDK…` code

The message is one line and says what to do. Read it to its end:

| Part | Do |
| --- | --- |
| `Fix:` | the change to make; prefer it |
| `Or:` | another way, when the build is meant to be as it is |
| `Silence:` | a warning only: `<NoWarn>$(NoWarn);CODE</NoWarn>`. Say why in a comment |
| `Skip:` | an error that may be allowed on purpose: `DASDK_SkipErrors` with the code |
| `Cannot be switched off.` | an error: fix the cause, do not look for a switch |
| `Docs:` | the section of the code in the [code reference](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/reference/codes.md) |

Codes met most often:

| Code | Cause and fix |
| --- | --- |
| `DASDKVER001` | a csproj sets `<Version>`: delete it, use `VersionPrefix` |
| `DASDKVER006` | the release tag is no SemVer version: tag again as `v2.1.0` or `v2.1.0-beta.1` |
| `DASDKVER009` | a CI the SDK does not know packs `9999.x`: pass `-p:Version`, or set `DASDK_IsDevEnv` and `DASDK_BuildNumber` from its variables |
| `DASDKDUP001` | the repository pins a package the SDK gives a version: delete its `PackageVersion` line |
| `DASDKPACK001` | a CI packs without an owner or a repository URL: set `ManufacturerName` |
| `DASDKRES001` | a banned package: use what the message names. For an agreed exception, `DASDK_SkipErrors="DASDKRES001"` on that `PackageReference` |
| `DASDKCORE005` | a name of a release before 11.0.0: [migrate](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/migrating-to-sdk.md) |

No code, but the build is wrong: `MSB4236` means that `global.json` pins a version the feeds do not have, or the feed cannot be reached; for the rest see [troubleshooting](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/troubleshooting.md). A default that is wrong for the repository: set the property above the import.

## Tests that start builds

A test that runs `dotnet` inherits the variables of the CI, and MSBuild reads a variable as a property. Remove `NUGET_PACKAGES`, `VERSION` and `CONFIGURATION` from the environment of the child process, or the test passes on your machine and fails on the CI. Give each test a `nuget.config` with a package folder of its own.

## Update it

1. Read the [releases](https://github.com/DragoAnt/MSBuildKit/releases) between the two versions.
2. Change the one version in `global.json`; build, test and pack. The next command-line build takes it; an IDE has to reopen the solution.
3. Which version a project loaded: `dotnet msbuild <csproj> -getProperty:TestsProjectCommonPropsPath` prints a path with the version in it.

## Take it out again

1. Record what it gives: for each kind of project `dotnet msbuild <csproj> -getProperty:Authors -getProperty:Copyright -getProperty:ImplicitUsings -getProperty:Nullable -getProperty:LangVersion -getProperty:NoWarn`, for a test project also `dotnet list <csproj> package`.
2. Delete both imports, the `msbuild-sdks` entry and every `DASDK_` property (`git grep DASDK`).
3. Write the values you want to keep into `Directory.Build.props` yourself: at least `Authors`, `ImplicitUsings`, `Nullable` and `LangVersion`, and `GenerateDocumentationFile` for a library.
4. Give each test project `<OutputType>Exe</OutputType>`, `<IsPackable>false</IsPackable>`, the packages from step 1 with their versions, and `<Using Include="Xunit" />`, with one more for each assertion or mocking library.
5. The version is `1.0.0` now, also on a tag: pass `-p:Version` in the release workflow.
6. Build, test and pack; compare the packages with the ones from before.

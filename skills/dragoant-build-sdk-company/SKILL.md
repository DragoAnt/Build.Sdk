---
name: dragoant-build-sdk-company
description: Make and maintain a company's own copy of DragoAnt.Build.Sdk with the da-sdk tool (DragoAnt.Build.Sdk.Tool). Use when a repository has an sdk.yml, an sdk.lock and a company/ folder, when somebody wants a build SDK under the company's own package id and property names, company, group or team defaults and analyzer rules, or asks about da-sdk generate, test, pack, update, changes or migrate. Also use to decide whether a copy is needed at all. For a repository that only uses the published SDK, use dragoant-build-sdk.
---

# A company's own copy of DragoAnt.Build.Sdk

`da-sdk` writes an MSBuild SDK package under your names from one file, `sdk.yml`, and your own files in `company/`. Your repositories then load your package and nothing of `DragoAnt.Build.Sdk`.

Documentation: <https://github.com/DragoAnt/MSBuildKit/tree/main/docs>.

## First: is a copy right?

| The company | Take |
| --- | --- |
| has one repository, or a few that share little | the published SDK as it is ([direct use](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/direct-use.md)) |
| wants its owner, icon, defaults and modules in every repository | a [company SDK](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/company-sdk.md): a package of a few lines that sets them and imports the published one |
| may load only packages of its own, or needs its own names and codes, or teams with values of their own | a copy, this page |

A copy gets no fix until you update, test and publish it, and its names differ from the public ones, so every repository has to be renamed. If nobody will own that work, do not make one. [The two compared](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/concepts/company-modes.md).

## Make it

In a new git repository:

```sh
dotnet new tool-manifest
dotnet tool install --local DragoAnt.Build.Sdk.Tool
# write sdk.yml, below
dotnet tool run da-sdk generate sdk.yml   # the first run also writes company/init.props: fill it in
dotnet tool run da-sdk generate sdk.yml
dotnet tool run da-sdk test sdk.yml
dotnet tool run da-sdk pack sdk.yml 1.0.0 # dist/Contoso.Build.Sdk.1.0.0.nupkg
```

`sdk.yml`; the first five keys are required:

```yaml
sdk: 11.2.0                 # the version of DragoAnt.Build.Sdk to generate from, exact
prefix: Contoso.Build       # the package is Contoso.Build.Sdk
property-prefix: CTSDK_
code-prefix: CTSDK
ci: github                  # github, gitlab, a list of both, or none
help-url: https://contoso.example/build/codes.html
module:
  Analyzers: on
  EF: off
```

- `off` leaves a module or a feature out of the copy completely. The optional modules (`Roslyn`, `Analyzers`, `EF`, `Parity`) are `off` unless you name them. For a module that repositories switch on themselves, write `on` here and a default `false` in `company/init.props` ([modules and features](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/generate-sdk.md#modules-and-features)).
- Owner, license and defaults are **no keys**: they are properties in `company/init.props`. An unknown key stops the run and prints the list. [Every key](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/generate-sdk.md#the-configuration).
- Commit `sdk.yml`, `sdk.lock`, `company/`, `Sdk/` and the tool manifest (`dotnet-tools.json`); ignore `dist/`.
- The package keeps the MIT notice of the original, `Sdk/THIRD-PARTY-NOTICES.txt`. Leave it there ([the license](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/generate-sdk.md#the-license)).

## Never edit `Sdk/`

It is the public SDK under your names, with nothing of `company/` in it, and it is written again on every run. `generate` stops with exit `3` when a file in it was changed by hand. Move the change into `company/` or `sdk.yml`; `--force` throws it away.

## The files in `company/`

The SDK finds them by their names, all in lower case:

| File | Holds |
| --- | --- |
| `init.props` | the company's values, before everything else. `ManufacturerName` is required |
| `init.targets` | checks and properties that need the csproj; imports your other `.targets` files |
| `teams/<team>.props` | all of one team: values, analyzers, rules. Its repositories set `<CTSDK_Team>payments</CTSDK_Team>` above the import. Folders to any depth |
| `teams/<team>.targets` | only the lines of the team that need the csproj, `$(IsTestsProject)` for one |
| `teams/<folder>/init.props` | what the teams of a folder share. **The last line of each team's file imports it**: `<Import Project="init.props" />`; from a folder to the one above, `../init.props` |
| `init.globalconfig` | options of rules; `global_level` is 10 for the company and 10 more for each level. In `teams/` the `.props` beside such a file adds it as an item |
| `implicit-packages/<family>.targets` | package ids that share one version property |

How a line is written decides who wins:

```xml
<!-- company/init.props -->
<Project>
  <PropertyGroup>
    <!-- The company's word: it wins over the repository's Directory.Build.props, in silence. -->
    <ManufacturerName>Contoso</ManufacturerName>
    <!-- A default: the repository wins, then its team, then the company. -->
    <IsPackable Condition="'$(IsPackable)'==''">True</IsPackable>
    <!-- A list: every level adds. -->
    <PackageTags>$(PackageTags);contoso</PackageTags>
  </PropertyGroup>
</Project>
```

```xml
<!-- company/teams/shop/payments.props: the lists need the module Analyzers -->
<Project>
  <PropertyGroup>
    <CTSDK_Analyzers>$(CTSDK_Analyzers);Meziantou</CTSDK_Analyzers>
    <CTSDK_RulesError>$(CTSDK_RulesError);CA1305;MA0002</CTSDK_RulesError>
  </PropertyGroup>
  <Import Project="init.props" />
</Project>
```

Everybody adds to the lists of rules, the company in `init.targets`. When several name a rule, `Skip` wins over `Error`, and `Error` over `Warn`. So the rules live in the SDK, and repositories need none in their `.editorconfig`. Start a rule as a warning in one team, and move it up when others have it too.

More: [company and team files](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/customizing.md#company-and-team-files), [analyzers and rules](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/analyzers.md#rules), [a check of your own](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/generate-sdk.md#a-check-of-your-own), [package families](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/reference/implicit-packages.md#a-family-of-your-own).

## After every change

1. `dotnet tool run da-sdk generate sdk.yml`, and read `git diff`.
2. `dotnet tool run da-sdk test sdk.yml`. It packs the copy, restores it into scratch repositories, and checks every team, code and company value; each line says `ok:` or what is wrong. `warn:` names a team that does not import the file of its folder. Your own test projects go into `tests/`, and it runs them too.
3. Raise the `VersionPrefix` in `Directory.Version.props`, which `pack` uses when you name no version.
4. Write what changes, below.

Exit codes of `generate`: `1` an error in the configuration or a company file, with the file and line; `2` a name that cannot be renamed; `3` changes in `Sdk/` that a run would lose.

## Write what a version changes

`CHANGES.md` beside `sdk.yml` is for the people who raise the version in their repository. The package carries it, unless the copy leaves out `Packaging.Changes`; so it names nothing of the original SDK, as every file of the package.

1. `dotnet tool run da-sdk changes sdk.yml` lists the files changed since the last release under `Everyone`, `Teams in <folder>` and `Team <team>`.
2. `--write` adds the version and its sections, each with its files in a comment, and the lines that name the teams.
3. Read the diff of each group (`git diff <tag> -- <file>`), and for `Sdk/` the changelog of the new content. Put the entry in the place of the comment.
4. Delete a section whose change no repository notices, and run `--write` again for the lines with the teams, then `da-sdk test`.

A good entry:

- is one line for one change: first what a repository sees, in bold, then what to do;
- begins with **Breaking:** when a build stops or somebody has to edit a file, and names the property to set or the check code;
- says the difference to the last release, not the steps on the way: no tickets, reviews or refactorings;
- stands in one section only, the smallest group that gets the change.

[The form, and what the command compares](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/generate-sdk.md#the-changes-of-a-version).

## CI

Pack first, then test the package you will publish:

```sh
dotnet tool restore
dotnet tool run da-sdk pack sdk.yml "$VERSION"
dotnet tool run da-sdk test sdk.yml --package dist/*.nupkg
```

`VERSION` is the tag, or `0.0.0-ci.<run>` without one. Push `dist/*.nupkg` on a tag only. [Complete files for GitHub and GitLab](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/reference/company-repository.md#the-ci). The feeds of the repository's `nuget.config` have to hold `DragoAnt.Build.Sdk`, which `generate` reads; the feeds of your consumers do not.

## Update the content

```sh
dotnet tool run da-sdk update sdk.yml     # the newest stable version, or name one after sdk.yml
dotnet tool run da-sdk test sdk.yml
```

It changes `sdk` in `sdk.yml` and generates. Read the changelog of the release and `git diff`: a changed default is in there. The tool has a version of its own and seldom needs an update; when it is too old, it says so: `dotnet tool update --local DragoAnt.Build.Sdk.Tool`, then generate ([the tool and the content](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/generate-sdk.md#the-tool-and-the-content)).

## Move a repository to the copy

1. Record the values of one library and one test project with `dotnet msbuild <csproj> -getProperty:…` ([which ones](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/switching-company-modes.md#switching-from-extension-to-copy)), and pack once.
2. List your old names in one `migration.yml` for all repositories (`names`, `codes`, `folders`, `removed`, … [the form](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/generate-sdk.md#moving-a-repository)).
3. `dotnet tool run da-sdk migrate <repository> --migration migration.yml --dry-run`, read it, then run it without `--dry-run`. The repository must have nothing uncommitted. `left:`, `review:` and `conflict` lines need a person.
4. Pin the copy in `global.json` under `msbuild-sdks`, and import `Sdk.props` and `Sdk.targets` with `Sdk="Contoso.Build.Sdk"`. Add `<CTSDK_Team>` above the first import. Coming from the published SDK, [rename its prefixes](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/switching-company-modes.md#renaming-a-repository).
5. Delete what the company now sets. A company that wants a build to stop at such a value [checks it itself](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/customizing.md#a-fixed-value).
6. Build, test and pack, and compare with step 1.

A repository that uses the copy needs no tool. Its daily work is in the skill `dragoant-build-sdk`, with your names in place of `DASDK_` and `DASDK`.

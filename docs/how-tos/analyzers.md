# Analyzers and rule severities

An analyzer reads the code while it compiles and reports what breaks a rule. A company, a chapter, a team and a repository can each bring rules, and none of it is on until one of them says so: a repository that sets nothing here builds as if this page did not exist.

| What | How | Where |
| --- | --- | --- |
| Microsoft's rules (`CA…`) | [one property](#microsofts-rules) | any level, or a repository |
| an analyzer package: Meziantou, Roslynator, StyleCop and others | [by its name](#analyzer-packages), one list | any level, a repository or a project |
| the severity of one rule | [a rule file](#rule-files) | any level |
| rules of your own | [your analyzer package](#an-analyzer-package-of-your-own), by the same list | any level, a repository or a project |

The levels are the [files of a company SDK](./customizing.md#company-and-team-files): `company/init.*`, a file per chapter, a file per team. The rules live in the company's SDK, so one new version of it changes them for every repository at once: **a company's repository has no rule in its `.editorconfig`**. A repository on `DragoAnt.Build.Sdk` itself has no level above it, and sets its rules there.

## Microsoft's rules

The [code-quality rules](https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/) are part of the .NET SDK, so there is no package to add. `DASDK_MicrosoftRules` (the feature `Core.MicrosoftRules`) switches them on:

| Value | Rules |
| --- | --- |
| nothing, or `off` | the .NET SDK's default: a handful of warnings, the rest hints of the IDE |
| `recommended` | about 150, the set Microsoft recommends |
| `all` | about 280, among them rules that contradict each other's style: a list to choose from rather than one to keep |

```xml
<!-- company/teams/payments.props: the team tries them -->
<DASDK_MicrosoftRules Condition="'$(DASDK_MicrosoftRules)'==''">recommended</DASDK_MicrosoftRules>
```

```xml
<!-- Directory.Build.props of one of its repositories, above the Sdk.props import: not here -->
<DASDK_MicrosoftRules>off</DASDK_MicrosoftRules>
```

The first that sets it wins: the project, the repository, its team, its chapter, the company. Another word stops the build with [`DASDKRULE001`](../reference/codes.md#dasdkrule001).

- **A finding is a warning**, also where `TreatWarningsAsErrors` is on, so switching a set on breaks no build. A rule that `WarningsAsErrors` or a rule file makes an error stays one. The few rules the .NET SDK warns of without a set, such as `CA2200` (a rethrow that loses the stack trace), stay the errors they were. `<CodeAnalysisTreatWarningsAsErrors>true</CodeAnalysisTreatWarningsAsErrors>` beside the property makes the whole set errors; [one at a time](#from-warning-to-error) is the usual way.
- **Test projects** and their helper libraries have no `CA1707`: the name of a test is a sentence with underscores.
- **Every target framework** gets the rules, .NET Standard and .NET Framework too, where the .NET SDK alone runs none.
- **Code style** (`IDE…`) stays as it is.
- The set follows the target framework: a move to a new .NET can bring new rules, as warnings.

What you set of the .NET SDK's own properties, [`AnalysisMode`](https://learn.microsoft.com/dotnet/core/project-sdk/msbuild-props#analysismode) or `AnalysisLevel`, wins over the value this switch gives it.

## Analyzer packages

The module `Analyzers` knows seven packages by a name. None is referenced, restored or run until a level, a repository or a project names it:

| Name | What it finds | Bad | Good | Time | Licence |
| --- | --- | --- | --- | --- | --- |
| `Threading` | blocked and forgotten async calls | [`task.Result`](#threading) | `await task` | +0.1 s | MIT |
| `BannedApi` | what your own list forbids | [`DateTime.Now`](#bannedapi) | `time.GetLocalNow()` | under 0.1 s | MIT |
| `Meziantou` | defects and slow code in the use of .NET: cultures, comparers, tokens | [`new Dictionary<string, int>()`](#meziantou) | `new(StringComparer.Ordinal)` | +0.4 s | MIT |
| `Roslynator` | code that can be simpler; most rules are suggestions | [`.Where(f).Any()`](#roslynator) | `.Any(f)` | under 0.1 s | Apache-2.0 |
| `StyleCop` | layout, order, names and documentation comments | [`if (x) return;`](#stylecop) | braces | +0.5 s | MIT |
| `NSubstitute` | a mock that cannot work; test projects alone | [`Returns` on a member that is not virtual](#nsubstitute) | an interface | under 0.1 s | MIT |
| `IDisposable` | an object nobody disposes, or somebody twice | [`File.OpenRead(path)`](#idisposable) | `using` | under 0.1 s | MIT |

*Time: what `all` rules add to the compiler's work on 3,200 lines, 0.4 s without them, on a developer machine. A rule that is `none` does not run, so with three chosen rules it is next to nothing.*

`SonarAnalyzer` is not on the list: its licence forbids use together with AI tools.

### Try one

One command, in any repository, and nothing to commit:

```sh
dotnet build --no-incremental -p:DASDK_Analyzers=Meziantou -p:DASDK_AnalyzerRules=all
```

| `DASDK_AnalyzerRules` | What a named analyzer reports |
| --- | --- |
| `chosen`, the default | the rules a [rule file](#rule-files) sets, and no other: a name alone reports nothing |
| `all` | what the package has on by itself, each finding a warning, so the build passes also with `TreatWarningsAsErrors`: for a look |

A suggestion is for the IDE and is not in the build's output; `all` of `Roslynator` prints little. Several names on the command line need `%3B` between them: `-p:DASDK_Analyzers=Meziantou%3BIDisposable`, and the names there replace the list of the levels for that run.

### Keep it

Name the package and give the rules you want a severity, both in the files of the level:

```xml
<!-- company/teams/payments.props: the list grows, whatever another level named -->
<DASDK_Analyzers>$(DASDK_Analyzers);Meziantou;IDisposable</DASDK_Analyzers>
```

```ini
# company/teams/payments.globalconfig
is_global = true
global_level = 40

# A stream nobody closed held the export files open.
dotnet_diagnostic.IDISP001.severity = warning
dotnet_diagnostic.MA0002.severity = error
```

- `warning` stays a warning under `TreatWarningsAsErrors`; `error` stops the build.
- An unknown name stops the build with [`DASDKRULE002`](../reference/codes.md#dasdkrule002), which lists the names.
- The versions come with the SDK. `<DASDK_PackageVersion_MeziantouAnalyzer>` takes another one, and `off` drops the analyzer from a repository whose level names it. A `PackageVersion` or `PackageReference` of the repository's own wins ([the properties](../reference/properties.md#analyzer-packages)).
- The reference has `PrivateAssets="all"`: no package you publish brings an analyzer to its consumers.
- With its mocking on, the module `Testing` references the NSubstitute analyzer already, with the package's own rules. Naming `NSubstitute` puts it under your choice as well; its version stays `DASDK_PackageVersion_NSubstituteAnalyzersCSharp`.

### Fix the findings

Many rules have a code fix, and the .NET SDK applies it to a whole project:

```sh
dotnet format analyzers src/App/App.csproj --diagnostics MA0002 RCS1077
```

The rule has to be on: a rule file sets it, or for one run the environment does, `DASDK_AnalyzerRules=all dotnet format analyzers …`. A rule that is a `suggestion` needs `--severity info` too. It changes nothing for a rule whose fix cannot be applied to all findings at once; those stay for the IDE. Build and read the diff before you commit.

### Examples

#### Threading

```csharp
public string Load(string url) => client.GetStringAsync(url).Result;              // VSTHRD002: can deadlock
public async Task<string> LoadAsync(string url) => await client.GetStringAsync(url);
```

#### BannedApi

```csharp
public DateTime Paid() => DateTime.Now;                                           // RS0030, with the text of your list
public DateTimeOffset Paid() => time.GetLocalNow();                               // a TimeProvider
```

The analyzer reads the files `BannedSymbols.*.txt`, one line per symbol: `P:System.DateTime.Now;Use TimeProvider`. A level has one beside its rule file, and all of them count together:

| Level | File | Loaded by |
| --- | --- | --- |
| company | `company/BannedSymbols.init.txt` | its name |
| chapter | `company/chapters/BannedSymbols.shop.txt` | `<AdditionalFiles Include="$(MSBuildThisFileDirectory)BannedSymbols.shop.txt" />` in `shop.props` |
| team | `company/teams/BannedSymbols.payments.txt` | its name |

It needs three things: the name `BannedApi`, a list, and `dotnet_diagnostic.RS0030.severity` in a rule file. Without any list the build says so in a message.

#### Meziantou

```csharp
var prices = new Dictionary<string, decimal>();                                   // MA0002: which comparison?
var prices = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
```

#### Roslynator

```csharp
if (orders.Where(o => o.IsOpen).Any())                                            // RCS1077
if (orders.Any(o => o.IsOpen))
```

#### StyleCop

```csharp
if (total < 0) return;                                                            // SA1503
if (total < 0)
{
    return;
}
```

Its settings are `company/stylecop.json`, when the file is there.

#### NSubstitute

```csharp
Substitute.For<Clock>().Now.Returns(noon);                                        // NS1000: Clock.Now is not virtual
Substitute.For<IClock>().Now.Returns(noon);
```

#### IDisposable

```csharp
var file = File.OpenRead(path);                                                   // IDISP001
using var file = File.OpenRead(path);
```

## Rule files

A `.globalconfig` file gives rules a severity: `error`, `warning`, `suggestion` (the IDE alone shows it) or `none`. It works for every rule: Microsoft's, the compiler's (`CS…`) and an analyzer package's.

```ini
# company/teams/payments.globalconfig
is_global = true
global_level = 40

# Money is written with the culture of the shop, never with the server's.
dotnet_diagnostic.CA1305.severity = error
```

A severity here also runs a rule that `DASDK_MicrosoftRules` or an [analyzer package](#analyzer-packages) leaves off, so a level can have two rules and no set.

**Who wins.** For a rule in two files the higher `global_level` counts, and when the numbers are the same the compiler takes **neither**. So each level has a fixed number:

| Level | File | `global_level` | Loaded by |
| --- | --- | --- | --- |
| company | `company/init.globalconfig` | `10` | its name |
| chapter | `company/chapters/shop.globalconfig` | `20` | a line in `shop.props`, below |
| part of a chapter | `company/chapters/shop.checkout.globalconfig` | `30` | a line in `shop.checkout.props` |
| team | `company/teams/payments.globalconfig` | `40` | its name |
| repository | `.globalconfig` in its root | `100`, by its name | the .NET SDK |
| repository | `.editorconfig` | above every number | the .NET SDK |

A severity in an `.editorconfig` beats all levels, in this version of the SDK and in every later one. When it sets a rule that a level sets, the build says so with the file and the lines ([`DASDKRULE004`](../reference/codes.md#dasdkrule004)). An `error` in one of its sections keeps the rule an error in the whole project.

The SDK knows no chapters: the [file of a chapter](./customizing.md#levels-between-team-and-company), which its teams import, names the rule file beside it:

```xml
<!-- company/chapters/shop.props -->
<Project>
  <PropertyGroup>
    <PackageTags>$(PackageTags);shop</PackageTags>
  </PropertyGroup>
  <ItemGroup>
    <GlobalAnalyzerConfigFiles Include="$(MSBuildThisFileDirectory)shop.globalconfig" />
  </ItemGroup>
</Project>
```

### Rules for tests

Beside its rule file a level can have one more, for test projects and their helper libraries alone. Its number is one above:

| Level | File | `global_level` |
| --- | --- | --- |
| company | `company/init.tests.globalconfig` | `11` |
| chapter | `company/chapters/shop.tests.globalconfig`, with its own `GlobalAnalyzerConfigFiles` line in `shop.props` | `21` |
| part of a chapter | `company/chapters/shop.checkout.tests.globalconfig` | `31` |
| team | `company/teams/payments.tests.globalconfig` | `41` |

```ini
# company/init.tests.globalconfig
is_global = true
global_level = 11

# A test disposes nothing on purpose.
dotnet_diagnostic.IDISP001.severity = none
```

It counts for every analyzer that reaches a test project, also one that comes in through a reference to another project.

`da-sdk generate` follows these imports for every team and refuses a file whose number does not win over the level above it, two files of one repository with the same number, a number outside `0` to `99`, a file without `is_global = true`, and one that nothing includes.

## From warning to error

1. Switch the set on for one team, and build. The list of what it finds, most frequent first:

    ```sh
    dotnet build --no-incremental | grep -oE 'warning CA[0-9]+' | sort | uniq -c | sort -rn
    ```

2. Switch off what the team will never fix, `severity = none` in the team's file, with the reason in a comment. A warning nobody acts on hides the one somebody should.
3. Take a rule that finds real defects and has few findings. Fix them in every repository of the team, then write `severity = error` in the same file. A new finding now stops the build.
4. Move a rule that two teams have into the file of their chapter or of the company, and delete the two lines.

A repository that is not ready writes `<NoWarn>$(NoWarn);CA1305</NoWarn>` in its `Directory.Build.props` and removes the line later.

## Silencing one finding

The rule stays on, the reason stays beside the code:

```csharp
[SuppressMessage("Globalization", "CA1305", Justification = "A log line, read by us alone.")]
```

`#pragma warning disable CA1305` and `restore` do it for a few lines. `NoWarn` silences a rule in a whole project, and no file above can switch it on again.

## An analyzer package of your own

An analyzer is a package like any other ([building one](./roslyn.md)). An item gives it a name for the list, in a `.targets` file of the company:

```xml
<!-- company/init.targets -->
<Project>
  <PropertyGroup>
    <ACME_QueryTagVersion Condition="'$(ACME_QueryTagVersion)'==''">1.4.0</ACME_QueryTagVersion>
  </PropertyGroup>
  <ItemGroup>
    <DASDK_Analyzer Include="EFQueryTag" Package="Acme.EF.QueryTag.Analyzers"
                    Version="$(ACME_QueryTagVersion)" VersionProperty="ACME_QueryTagVersion"
                    For="production" With="Microsoft.EntityFrameworkCore;Microsoft.EntityFrameworkCore.Relational"
                    Rules="$(MSBuildThisFileDirectory)query-tag.chosen.globalconfig" />
  </ItemGroup>
</Project>
```

From then on `<DASDK_Analyzers>$(DASDK_Analyzers);EFQueryTag</DASDK_Analyzers>` switches it on, like the seven above, which are such items too:

| Metadata | Says | Left out |
| --- | --- | --- |
| `Package` | the package id | needed |
| `Version` | the version, from a property a repository can set, also to `off`; `VersionProperty` is its name | a [package family](../reference/implicit-packages.md#a-family-of-your-own) or the repository gives the version |
| `For` | `production`: never in test projects and their helper libraries; `tests`: there alone | both |
| `With` | only in a project that itself references one of these packages | every project |
| `Rules` | a `.globalconfig` that has every rule of the package as `none`, with a `global_level` from `-99` to `-1` | the package's own severities count at once, also for `chosen`, and a warning is an error under `TreatWarningsAsErrors` |

A company SDK that leaves the module `Analyzers` out can bring its package as a [package family](../reference/implicit-packages.md#a-family-of-your-own) with a `PackageReference` of its own.

## A review comment you keep writing

Said for the third time, it is a rule. The cheapest home first:

1. **A rule that exists.** Look in [Microsoft's list](https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/) and set its severity in the team's file. "Pass the cancellation token on" is `CA2016`.
2. **A package nobody should use.** [`DASDK_RestrictPackageReference`](../reference/build.md#reference-checks), one line.
3. **A type or method nobody should call.** [`BannedApi`](#bannedapi) and a line in the list of the level.
4. **Anything else** is an analyzer of your own: a `Roslyn` project, a test with the code from the review, a `suggestion` at first.

Start every new rule as a warning in one team, and write the reason beside its severity: the comment you no longer have to give.

## An example company

Acme has the chapter `shop` with the teams `payments` and `web`:

| File | Says |
| --- | --- |
| `init.targets` | the item `ShopRules` of its own package |
| `init.globalconfig` (`10`) | `CA2016` is an error: every service has to stop when it is told to |
| `chapters/shop.props` | `DASDK_Analyzers` with `ShopRules`, and the line for `shop.globalconfig` |
| `chapters/shop.globalconfig` (`20`) | `SHOP001` is an error |
| `teams/payments.props` | imports `shop.props`; `DASDK_MicrosoftRules` is `recommended` |
| `teams/payments.globalconfig` (`40`) | `CA1305` is an error, `CA1848` is `none` |
| `teams/web.props` | imports `shop.props` |

| A repository of | `CA2016` | `SHOP001` | `CA1305` | the other recommended rules |
| --- | --- | --- | --- | --- |
| `payments` | error | error | error | warnings, but for `CA1848` |
| `web` | error | error | off | off |
| no team | error | off | off | off |

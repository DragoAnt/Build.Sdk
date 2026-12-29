# Analyzers and rule severities

An analyzer reads the code while it compiles and reports what breaks a rule. A company, a team, a repository and a project can each bring rules, and none of it is on until one of them says so: a repository that sets nothing here builds as if this page did not exist.

| What | How | Where |
| --- | --- | --- |
| Microsoft's rules (`CA…`) | [one property](#microsofts-rules) | any level, or a repository |
| an analyzer package: Meziantou, Roslynator, StyleCop and others | [by its name](#analyzer-packages), one list | any level, a repository or a project |
| the severity of a rule | [three lists of ids](#rules): error, warn, skip | any level, a repository or a project |
| options of a rule | [a rule file](#rule-files) | any level |
| rules of your own | [your analyzer package](#an-analyzer-package-of-your-own), by the same list | any level, a repository or a project |

The levels are the [files of a company SDK](./customizing.md#company-and-team-files): `company/init.props` and `init.targets`, and a file per team, which imports what its folder shares. The rules live in the company's SDK, so one new version of it changes them for every repository at once: **a company's repository has no rule in its `.editorconfig`**. A repository on `DragoAnt.Build.Sdk` itself has no level above it, and sets its rules there.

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

The first that sets it wins: the project, the repository, its team, the company. Another word stops the build with [`DASDKRULE001`](../reference/codes.md#dasdkrule001).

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
| `chosen`, the default | the rules a [list](#rules) sets, and no other: a name alone reports nothing |
| `all` | what the package has on by itself, each finding a warning, so the build passes also with `TreatWarningsAsErrors`: for a look |

A suggestion is for the IDE and is not in the build's output; `all` of `Roslynator` prints little. Several names on the command line need `%3B` between them: `-p:DASDK_Analyzers=Meziantou%3BIDisposable`, and the names there replace the list of the levels for that run.

### Keep it

Name the package and list the rules you want, in the file of the level:

```xml
<!-- company/teams/shop/payments.props -->
<Project>
  <PropertyGroup>
    <DASDK_Analyzers>$(DASDK_Analyzers);Meziantou;IDisposable</DASDK_Analyzers>
    <DASDK_RulesError>$(DASDK_RulesError);MA0002</DASDK_RulesError>
    <!-- A stream nobody closed held the export files open. -->
    <DASDK_RulesWarn>$(DASDK_RulesWarn);IDISP001</DASDK_RulesWarn>
  </PropertyGroup>
</Project>
```

- An unknown name stops the build with [`DASDKRULE002`](../reference/codes.md#dasdkrule002), which lists the names.
- The versions come with the SDK. `<DASDK_PackageVersion_MeziantouAnalyzer>` takes another one, and `off` drops the analyzer from a repository whose level names it. A `PackageVersion` or `PackageReference` of the repository's own wins ([the properties](../reference/properties.md#analyzer-packages)).
- The reference has `PrivateAssets="all"`: no package you publish brings an analyzer to its consumers.
- With its mocking on, the module `Testing` references the NSubstitute analyzer already, with the package's own rules. Naming `NSubstitute` puts it under your choice as well; its version stays `DASDK_PackageVersion_NSubstituteAnalyzersCSharp`.

### Fix the findings

Many rules have a code fix, and the .NET SDK applies it to a whole project:

```sh
dotnet format analyzers src/App/App.csproj --diagnostics MA0002 RCS1077
```

The rule has to be on: a list of a level sets it, or for one run the environment does, `DASDK_AnalyzerRules=all dotnet format analyzers …`. A rule that is a `suggestion` needs `--severity info` too. It changes nothing for a rule whose fix cannot be applied to all findings at once; those stay for the IDE. Build and read the diff before you commit.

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

The analyzer reads the files `BannedSymbols.*.txt`, one line per symbol: `P:System.DateTime.Now;Use TimeProvider`. The SDK takes the company's by its name; a team or a folder adds its own in its `.props`. All of them count together:

| Level | File | Read by |
| --- | --- | --- |
| company | `company/BannedSymbols.init.txt` | its name |
| team | `company/teams/shop/BannedSymbols.payments.txt` | `<AdditionalFiles Include="$(MSBuildThisFileDirectory)BannedSymbols.payments.txt" />` in `payments.props` |

It needs three things: the name `BannedApi`, a list, and `RS0030` in one of the [lists of rules](#rules). Without any list the build says so in a message.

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

## Rules

Three lists of rule ids, for every rule: Microsoft's, the compiler's (`CS…`) and an analyzer package's.

| List | The rules in it |
| --- | --- |
| `DASDK_RulesError` | stop the build |
| `DASDK_RulesWarn` | warn, and stay warnings under `TreatWarningsAsErrors` |
| `DASDK_RulesSkip` | are off |

They also run a rule that `DASDK_MicrosoftRules` or an [analyzer package](#analyzer-packages) leaves off, so a level can have two rules and no set.

**Everybody adds to the same lists, always with `$(…)`**: `<DASDK_RulesWarn>$(DASDK_RulesWarn);CA1822</DASDK_RulesWarn>`. A line without it replaces what everybody before it put in, in a csproj the company's rules, the team's and the repository's. `da-sdk generate` gives a hint for such a line in `company/`; in a repository nothing says so.

| Who | File |
| --- | --- |
| company | `company/init.targets`, where the build knows already which project is a test |
| team | `company/teams/shop/payments.props`, and what that imports; a line that asks what the csproj says in `payments.targets` |
| repository | `Directory.Build.props` |
| project | the csproj |

**When several name a rule, `Skip` wins over `Error`, and `Error` over `Warn`**, whoever wrote it. So everybody can switch a rule off or make a warning an error, and nobody weakens an error to a warning or brings back what another one skips.

The company makes `CA1305` an error, and the team `payments` is not ready for it:

```xml
<!-- company/teams/shop/payments.props -->
<DASDK_RulesSkip>$(DASDK_RulesSkip);CA1305</DASDK_RulesSkip>
```

- **What counts in a project**: `dotnet build -getProperty:DASDK_Rules` prints `CA1305=none;MA0002=error`.
- **One run**: `-p:DASDK_RulesSkip=CA1305` replaces that list, for everybody, and the other two stay.
- **An item beside the lists**, a `PackageReference` or a `Using` that only an analyzer needs, has the condition `'$(DASDK_Module_Analyzers)'=='true'`: a repository can switch the module off, and the files of the company and the team are read all the same.
- An entry that is no rule id, such as `CA1305=error`, stops the build with [`DASDKRULE005`](../reference/codes.md#dasdkrule005).
- `DASDK_Analyzers` grows the same way. `DASDK_MicrosoftRules` is one value: a default, with the condition [above](#microsofts-rules).

The compiler takes severities from files alone, so the build writes the lists into `obj/<project>.rules.globalconfig`, with the `global_level` `99`: above every [rule file](#rule-files) of a level.

### Rules for tests

A condition on the line, in a `.targets` file of the company or a team, since a `.props` is read before the csproj:

```xml
<!-- in company/init.targets: a test disposes nothing on purpose -->
<DASDK_RulesSkip Condition="'$(IsTestsProject)'=='True' OR '$(IsTestsLibProject)'=='True'">$(DASDK_RulesSkip);IDISP001</DASDK_RulesSkip>
```

It counts for every analyzer that reaches a test project, also one that comes in through a reference to another project.

## Rule files

The lists have a severity and nothing else. What a rule needs beyond it, an option such as `dotnet_code_quality.CA1062.exclude_extension_method_this_parameter`, or the severity `suggestion` that the IDE alone shows, stands in a `.globalconfig` file of the level. For a rule in both, the list wins. The SDK takes the company's by its name; a team or a folder adds its own in the `.props` beside it:

```xml
<!-- company/teams/shop/payments.props -->
<ItemGroup Condition="'$(MSBuildProjectExtension)'=='.csproj'">
  <GlobalAnalyzerConfigFiles Include="$(MSBuildThisFileDirectory)payments.globalconfig" />
</ItemGroup>
```

```ini
# company/teams/shop/payments.globalconfig
is_global = true
global_level = 30

# Money is written with the culture of the shop, never with the server's.
dotnet_diagnostic.CA1305.severity = error
```

**Who wins.** For a rule in two files the higher `global_level` counts, and when the numbers are the same the compiler takes **neither**. So the numbers rise from the company to the team, 10 more for each level:

| Level | File | `global_level` | Loaded by |
| --- | --- | --- | --- |
| company | `company/init.globalconfig` | `10` | its name |
| folder | `company/teams/shop/init.globalconfig` | `20` | the `.props` beside it |
| folder in it | `company/teams/shop/checkout/init.globalconfig` | `30` | the `.props` beside it |
| team | `company/teams/shop/checkout/payments.globalconfig` | `40` | the `.props` beside it |
| repository | `.globalconfig` in its root | `100`, by its name | the .NET SDK |
| every level | the [lists of rules](#rules) | `99` | the SDK |
| repository | `.editorconfig` | above every number | the .NET SDK |

A severity in an `.editorconfig` beats all levels, in this version of the SDK and in every later one. When it sets a rule that a level or a list sets, the build says so with the file and the lines ([`DASDKRULE004`](../reference/codes.md#dasdkrule004)). An `error` in one of its sections keeps the rule an error in the whole project.

### Rule files for tests

Beside its rule file a level can have one more, for test projects and their helper libraries alone, by its ending `.tests.globalconfig`. It is added the same way. Its number is one above:

| Level | File | `global_level` |
| --- | --- | --- |
| company | `company/init.tests.globalconfig` | `11` |
| folder | `company/teams/shop/init.tests.globalconfig` | `21` |
| folder in it | `company/teams/shop/checkout/init.tests.globalconfig` | `31` |
| team | `company/teams/shop/checkout/payments.tests.globalconfig` | `41` |

```ini
# company/init.tests.globalconfig
is_global = true
global_level = 11

# A test disposes nothing on purpose.
dotnet_diagnostic.IDISP001.severity = none
```

`da-sdk generate` follows the levels of every team and refuses a file whose number does not win over the levels above it, with the number to write. It also refuses two files of one repository with the same number, a number outside `0` to `98`, and a file without `is_global = true`. For one that nothing includes it prints a hint, `warn:`.

## From warning to error

1. Switch the set on for one team, and build. The list of what it finds, most frequent first:

    ```sh
    dotnet build --no-incremental | grep -oE 'warning CA[0-9]+' | sort | uniq -c | sort -rn
    ```

2. Switch off what the team will never fix, in `DASDK_RulesSkip` of the team's file, with the reason in a comment. A warning nobody acts on hides the one somebody should.
3. Take a rule that finds real defects and has few findings. Fix them in every repository of the team, then add it to `DASDK_RulesError` in the same file. A new finding now stops the build.
4. Move a rule that two teams have into the `init.props` of their folder or the company's `init.targets`, and delete the two lines.

A repository that is not ready writes `<DASDK_RulesSkip>$(DASDK_RulesSkip);CA1305</DASDK_RulesSkip>` in its `Directory.Build.props` and removes the line later.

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

1. **A rule that exists.** Look in [Microsoft's list](https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/) and add it to a list in the team's file. "Pass the cancellation token on" is `CA2016`.
2. **A package nobody should use.** [`DASDK_RestrictPackageReference`](../reference/build.md#reference-checks), one line.
3. **A type or method nobody should call.** [`BannedApi`](#bannedapi) and a line in the list of the level.
4. **Anything else** is an analyzer of your own: a `Roslyn` project, a test with the code from the review, a `suggestion` at first.

Start every new rule as a warning in one team, and write the reason beside its severity: the comment you no longer have to give.

## An example company

Acme has the folder `shop` with the teams `payments` and `web`:

| File | Says |
| --- | --- |
| `init.targets` | the item `ShopRules` of its own package; `CA2016` is an error: every service has to stop when it is told to |
| `teams/shop/init.props` | the analyzer `ShopRules`; `SHOP001` is an error |
| `teams/shop/payments.props` | `DASDK_MicrosoftRules` is `recommended`, `CA1305` an error, `CA1848` skipped; imports `init.props` |
| `teams/shop/web.props` | imports `init.props`, and nothing else: it makes `web` a team |

| A repository of | `CA2016` | `SHOP001` | `CA1305` | the other recommended rules |
| --- | --- | --- | --- | --- |
| `payments` | error | error | error | warnings, but for `CA1848` |
| `web` | error | error | off | off |
| no team | error | off | off | off |

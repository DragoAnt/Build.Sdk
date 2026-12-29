# Customizing the defaults

Three ways to change what the kit does without editing its files (an SDK update replaces them): set a property, add one of the extension files the kit looks for, or hook your own file in around the kit. A company does it once for all its repositories, and for each team, in [files of its own](#company-and-team-files). To use the kit for another owner, publish a [company SDK](./company-sdk.md) on top of it.

## Overriding a default

Almost every default is written as `<X Condition="'$(X)'==''">`, so the first value set wins ([load order](../reference/modules.md#load-order)):

| Where you set it | Effect |
| --- | --- |
| `Directory.Build.props`, above the kit import | every project, before the kit's defaults — the place for repository-wide choices such as `DASDK_VersionStrategy` or `DASDK_TestsAssertions` |
| `Directory.Build.props`, below the kit import | every project, after the kit's props-phase defaults — for values the kit sets unconditionally |
| the csproj | one project; it runs after all props, so it wins except for what the kit decides in the props phase (test-project detection, Roslyn role detection, `TargetFramework` shape) |
| `-p:Name=Value` | one build; a global property beats everything |

## Company and team files

A company SDK, a [generated copy](./generate-sdk.md), carries its defaults in `company/`. The SDK finds these files by their names; each is optional:

| File | Loaded | Holds |
| --- | --- | --- |
| `company/init.props` | in every repository, before the SDK's props | the company's values: owner, licence, version strategy, warnings, `NoWarn`, banned packages. It names at least `ManufacturerName` |
| `company/init.targets` | in every repository, before the SDK's targets | what needs the csproj: checks, properties that follow from it |
| `company/implicit-packages/<family>.targets` | in every repository, after `init.targets` | the ids and the version property of one [package family](../reference/implicit-packages.md#a-family-of-your-own) |
| `company/init.analyzers.props` | after the csproj, before the ones of the team | [analyzers and rules](./analyzers.md#rules) |
| `company/init.globalconfig`, `init.tests.globalconfig` | in every C# project, in every test project | [rule severities](./analyzers.md#rule-files) |
| `company/teams/<team>.props`, `.targets`, `.analyzers.props`, `.globalconfig`, `.tests.globalconfig` | the same, in a repository of that team | the team's values |
| `company/teams/<folder>/init.*`, the same five | the same, in a repository of every team in the folder and below it | the values these [teams share](#folders-of-teams) |
| `company/package.icon.png` | | the icon of the SDK package, and the default one of the packages built on it |
| `company/folder-readme.md` | | the text of `<local-folder>/README.md` instead of the kit's; `da-sdk generate` writes the finished text into `Sdk/`, with `{docs-url}`, `{package}` and `{folder}` filled in from `sdk.yml` (without a docs site, no line that names `{docs-url}`), and a build only copies it |

**A value is fixed or a default**, by the way `company/init.props` writes it:

- **Without a condition it is fixed**, the same in every repository: the owner's name, the GitLab host, the stable branches. A repository, a csproj or a `-p:` that sets it stops with [`DASDKFIX001`](../reference/codes.md#dasdkfix001); a variable of the environment with that name is ignored. `generate` refuses a team, a folder or another company file that sets it, and a fixed value that the SDK itself changes later (`DASDK_VersionStrategy`, `IsPackable`, `VersionPrefix`, `NoWarn`, `PackageTags`): write those as a default or a list. It reads the names from `init.props` itself, not from a file that one imports, so generate after a change there.
- **With the condition `'$(X)'==''` it is a default**, and goes to the first that sets it: the repository, its team, the folders above the team, the company, the SDK.

In a `.targets` file the csproj has already spoken: there a property without the condition wins over the csproj, and the company's, read last, over the team's. **Lists add up**: `NoWarn`, `WarningsNotAsErrors` and items such as `DASDK_RestrictPackageReference` keep what the levels before put in.

```xml
<!-- company/init.props -->
<Project>
  <PropertyGroup>
    <ManufacturerName>Acme</ManufacturerName>
    <FullManufacturerName>Acme Ltd</FullManufacturerName>
    <PackageLicenseExpression Condition="'$(PackageLicenseExpression)'=='' AND '$(PackageLicenseFile)'==''">MIT</PackageLicenseExpression>
    <TreatWarningsAsErrors Condition="'$(TreatWarningsAsErrors)'==''">true</TreatWarningsAsErrors>
    <WarningsNotAsErrors>$(WarningsNotAsErrors);NU1901;NU1902;NU1903;NU1904</WarningsNotAsErrors>
  </PropertyGroup>
</Project>
```

Write a value once. `Authors` and `LegalTrademarks` follow `ManufacturerName`, `Company` and `Copyright` follow `FullManufacturerName`, and that is `ManufacturerName` when nothing else sets it; each can still be set by itself. A setting of the SDK package alone, its `Description` or `PackageTags`, goes under `Condition="'$(MSBuildProjectName)'=='Acme.Build.Sdk'"`.

### Teams

A repository names its team above the `Sdk.props` import, in any case; the files under `company/teams/` have lower-case names:

```xml
<PropertyGroup>
  <DASDK_Team>payments</DASDK_Team>
</PropertyGroup>
<Import Project="Sdk.props" Sdk="Acme.Build.Sdk" />
```

```xml
<!-- company/teams/payments.props -->
<Project>
  <PropertyGroup>
    <DASDK_VersionStrategy Condition="'$(DASDK_VersionStrategy)'==''">SemVer</DASDK_VersionStrategy>
    <PackageTags>$(PackageTags);team:payments</PackageTags>
  </PropertyGroup>
</Project>
```

**Tags** add up in `PackageTags`, as every list in MSBuild: a repository, a team, a [folder of teams](#folders-of-teams) and the company each write `<PackageTags>$(PackageTags);money</PackageTags>`, without a condition; the SDK adds none for a team. A csproj adds in the same form, and one that writes `<PackageTags>api</PackageTags>` has that tag alone. Only a project whose csproj leaves `PackageTags` alone also gets the tags of its [Roslyn kind](./roslyn.md) and of the ticket of its branch. No tag is packed twice.

A name without a file, or one set too late, stops the build with [`DASDKTEAM001`](../reference/codes.md#dasdkteam001), which lists the teams. A repository without a team gets the company's defaults; `<DASDK_TeamRequired>true</DASDK_TeamRequired>` in `company/init.props` asks every package that is packed on a CI for one ([Packaging](../reference/packaging.md#what-a-package-needs)).

### Folders of teams

A chapter, a department, a group of teams: make it a folder in `company/teams/`, inside another one if you like, to any depth. One rule: **`init.*` counts for every team in its folder and below, and any other name is a team.**

```text
company/
  init.props  init.analyzers.props  init.globalconfig      everyone
  teams/
    platform.props                                         the team platform
    shop/
      init.props  init.analyzers.props  init.globalconfig  every team in shop/ and below
      shop-api.props                                       the team shop-api
      checkout/
        init.props                                         every team in checkout/
        payments.props  payments.targets                   the team payments
```

- **A repository names only its team**, `payments`; so a name is in the whole tree once. `generate` names both files when it is not.
- **The order for `payments`**: a value goes to the first that sets it, of the repository, `payments.props`, `checkout/init.props`, `shop/init.props` and `company/init.props`. Of the [rules](./analyzers.md#rules) the last one counts: the company, `shop`, `checkout`, `payments`, the repository, the csproj.
- **That holds for a default, a value with the condition `'$(X)'==''`.** Without one the outermost level that writes the value wins, over the team and over what the repository sets above the import. Only a value in `company/init.props` is guarded: a repository that sets it again stops with [`DASDKFIX001`](../reference/codes.md#dasdkfix001).
- **A folder needs no file of its own**, but a team in it or below it. A team has a `.props`, `.targets` or `.globalconfig` file, which can be an empty `<Project />`. All names are in lower case; `init`, `tests` and `analyzers` name no team and no folder of teams.
- **Every `.props`, `.targets` or `.globalconfig` file in `teams/` is a team or an `init.*`.** MSBuild files that several levels import go into another folder of `company/`. Scripts and texts can stand anywhere.
- **Generate after you add, move or delete a file there.** `da-sdk generate` writes the files of each team as a plain list of imports, `Sdk/<prefix>.Core/res/teams/payments.props`, so a build searches nothing and a binary log shows the order. `generate --check` fails when a list is old.

```xml
<!-- company/teams/shop/init.props -->
<Project>
  <PropertyGroup>
    <PackageTags>$(PackageTags);shop</PackageTags>
  </PropertyGroup>
</Project>
```

A package of the team `payments` has the tags `team:payments` and `shop`.

### From the layout of 11.0

11.0 had a file per chapter in `company/chapters/`, which its teams import. `da-sdk generate` refuses that layout and names what it found. Move the files with `git mv`:

| 11.0 | From 11.1.0 on |
| --- | --- |
| `company/analyzers.init.props` | `company/init.analyzers.props` |
| `company/chapters/shop.props`, `.globalconfig`, `.tests.globalconfig` | `company/teams/shop/init.props`, `.globalconfig`, `.tests.globalconfig` |
| `company/chapters/shop.checkout.props`, a part of `shop` | `company/teams/shop/checkout/init.props` |
| `company/chapters/analyzers.shop.props` | `company/teams/shop/init.analyzers.props` |
| `company/chapters/BannedSymbols.shop.txt` | `company/teams/shop/BannedSymbols.init.txt` |
| `company/teams/payments.*` of a team that imports `shop` | `company/teams/shop/payments.*` |
| `company/teams/analyzers.payments.props` | `company/teams/shop/payments.analyzers.props` |

These lines are no longer needed:

- the `Import` of a chapter, in a team's file and in another chapter's;
- the property with the name of the chapter, `…_Chapter`;
- the `GlobalAnalyzerConfigFiles` and `AdditionalFiles` lines of a chapter's `.globalconfig` and `BannedSymbols` file. Any other line of that kind stays.

A team that imports two chapters goes into the folder of one, and its own file gets what it needs of the other. A path in a moved file that starts with `$(MSBuildThisFileDirectory)..` needs one more `../` for each folder.

### Rule severities

Which code rules warn, stop the build or are off is in a file of its own per level, `init.analyzers.props` or `<team>.analyzers.props`, and the last level that names a rule wins: [Analyzers and rule severities](./analyzers.md#rules).

```xml
<!-- company/teams/shop/payments.analyzers.props -->
<Project>
  <PropertyGroup>
    <DASDK_RulesError>$(DASDK_RulesError);CA1305</DASDK_RulesError>
  </PropertyGroup>
</Project>
```

## The owner layer

The published package is neutral: it gives a repository no name, licence, icon or rule. A switch loads the defaults of the kit's owner:

| Default | Neutral: `DragoAnt.Build.Sdk` as it is | With `DASDK_OwnerDefaults=true` |
| --- | --- | --- |
| `ManufacturerName`, `FullManufacturerName` | none | `DragoAnt` |
| `PackageLicenseExpression` | none | `MIT` |
| `PackageIconPath` | none | the kit's icon |
| `IsPackable` | `false` | `True` |
| `TreatWarningsAsErrors` | not set | `True` |
| `DASDK_IsStableBranchRegex` | `^main$` | `^(main\|release/.+)$` |
| `DASDK_VersionStrategy` | `ReleaseTag` | `ReleaseTag` |
| `DASDK_PrereleasePackagePrefix` | none | `DragoAnt.` |
| `NoWarn` | nothing added | `CS1591;xUnit1051` |
| `WarningsNotAsErrors` | nothing added | `NU1901` to `NU1904`: a newly disclosed vulnerability stays a warning, so the fix can be scheduled |

The right column is the kit's own [`company/init.props`](https://github.com/DragoAnt/MSBuildKit/blob/main/company/init.props), for the repositories of its owner; the kit's sample uses it. In a generated copy the company's file takes that place, with no switch. Set the switch, like every value here, above the import.

**Another owner:** publish a [company SDK](./company-sdk.md) that sets your owner, icon and defaults and imports this one; nothing is forked. When your builds may load only packages of your own, [your own copy of the SDK](./generate-sdk.md) renames the whole kit. No module names an owner.

## Extension files

The kit imports these from the solution folder (`DASDK_SlnFileDirectory`) when they exist:

| File | Phase | Use |
| --- | --- | --- |
| `Directory.Version.props` | props | `VersionPrefix` ([Versioning](../reference/versioning.md)) |
| `Directory.GlobalUsings.props`, `Directory.GlobalUsings.targets` | props, targets | your own `<Using>` items |
| `Directory.Packages.Metadata.targets` | targets | `PackageReference Update` items with metadata such as `PrivateAssets` |

## Hooks around the kit

Name your own files in `Directory.Build.props` above the kit import; each is imported only when it exists (the feature `Core.InitHooks`; a generated copy can leave the four properties out):

| Property | Imported |
| --- | --- |
| `DASDK_BeforeInitProps` | after the company's files, before every module's props |
| `DASDK_AfterInitProps` | after every module's props, the version engine included |
| `DASDK_BeforeInitTargets` | before every module's targets |
| `DASDK_AfterInitTargets` | after every module's targets and audits |

```xml
<PropertyGroup>
  <DASDK_AfterInitTargets>$(MSBuildThisFileDirectory)build/after-kit.targets</DASDK_AfterInitTargets>
</PropertyGroup>
<Import Project="Sdk.props" Sdk="DragoAnt.Build.Sdk" />
```

`DASDK_BeforeInitTargets` and `DASDK_AfterInitTargets` are read in the targets phase, so they can also be set in the csproj.

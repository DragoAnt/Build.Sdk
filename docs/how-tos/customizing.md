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

An empty line in a csproj switches a default off where it does so in plain .NET ([the list](../troubleshooting.md#a-value-is-wrong-fix-it-in-your-repository-first)).

## Company and team files

A company SDK, a [generated copy](./generate-sdk.md), carries its defaults in `company/`. The SDK finds these files by their names; each is optional:

| File | Loaded | Holds |
| --- | --- | --- |
| `company/init.props` | in every repository, before the SDK's props | the company's values: owner, license, version strategy, warnings, `NoWarn`, banned packages. It names at least `ManufacturerName` |
| `company/init.targets` | in every repository, after the csproj and before the SDK's targets | what needs the csproj: checks, properties that follow from it, [analyzers and rules](./analyzers.md#rules) |
| `company/implicit-packages/<family>.targets` | in every repository, after `init.targets` | the ids and the version property of one [package family](../reference/implicit-packages.md#a-family-of-your-own) |
| `company/init.globalconfig`, `init.tests.globalconfig` | in every C# project, in every test project | [options of rules](./analyzers.md#rule-files) |
| `company/teams/**/<team>.props` | before `init.props`, in a repository of that team | all of the team: its values, analyzers and rules, and the import of [what it shares](#folders-of-teams) |
| `company/teams/**/<team>.targets` | before `init.targets`, in a repository of that team | only the lines of the team that need the csproj, `$(IsTestsProject)` for one |
| `company/package.icon.png` | | the icon of the SDK package, and the default one of the packages built on it |

**A value is a default or the company's word**, by the way `company/init.props` writes it:

- **With the condition `'$(X)'==''` it is a default**, and goes to the first that sets it: the repository, its team, the company, the SDK.
- **Without a condition it wins** over the repository's `Directory.Build.props` and the team, and nothing says so. A csproj and a `-p:` still win over it. A company that wants a build to stop there [checks it itself](#a-fixed-value).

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

### A fixed value

`init.props` is read after the repository's `Directory.Build.props` and before the csproj, so it can keep what was there before, and `init.targets` can compare:

```xml
<!-- company/init.props, the first lines and the last one of the group -->
<_CTSDK_Co_Before>$(ManufacturerName)$(CTSDK_GitLabHost)</_CTSDK_Co_Before>
<ManufacturerName>Contoso</ManufacturerName>
<CTSDK_GitLabHost>git.contoso.example</CTSDK_GitLabHost>
<_CTSDK_Co_Fixed>$(ManufacturerName)|$(CTSDK_GitLabHost)</_CTSDK_Co_Fixed>
```

```xml
<!-- company/init.targets -->
<Project InitialTargets="_CTSDK_Co_FixedValues">
  <Target Name="_CTSDK_Co_FixedValues" Condition="'$(_CTSDK_IsSdkPackage)'!='true'">
    <!-- CTSDKFIX001: a repository, a csproj or a -p: sets a value the company fixes. -->
    <Error Condition="'$(_CTSDK_Co_Before)'!='' OR '$(_CTSDK_Co_Fixed)'!='$(ManufacturerName)|$(CTSDK_GitLabHost)'"
           Code="CTSDKFIX001" File="$(MSBuildProjectFullPath)" ContinueOnError="$(_CTSDK_DesignTime)" HelpLink="https://contoso.example/build/company-codes.html#ctsdkfix001"
           Text="$(MSBuildProjectName) sets ManufacturerName or CTSDK_GitLabHost, which the company fixes. Fix: delete the line in Directory.Build.props or the csproj, or the -p: argument. Cannot be switched off. Docs: https://contoso.example/build/company-codes.html#ctsdkfix001" />
  </Target>
</Project>
```

`ContinueOnError` makes it a warning in the design-time build of an IDE, which would get no package and no reference otherwise. A variable of the environment with such a name counts as set too. [`samples/CompanyCopy`](https://github.com/DragoAnt/Build.Sdk/blob/main/samples/CompanyCopy/company/init.targets) has the check whole.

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

The build looks for `payments.props` in `company/teams/` and every folder in it, so a team needs that file, and nothing is generated for it. A name without a file, or one set too late, stops the build with [`DASDKTEAM001`](../reference/codes.md#dasdkteam001), which lists the teams. A repository without a team gets the company's defaults; `<DASDK_TeamRequired>true</DASDK_TeamRequired>` in `company/init.props` asks every package that is packed on a CI for one ([Packaging](../reference/packaging.md#what-a-package-needs)).

### Folders of teams

A chapter, a department, a group of teams: make it a folder in `company/teams/`, inside another one if you like. What its teams share stands in an `init.props`, **and the file of each team imports it**:

```text
company/
  init.props  init.targets          everyone
  teams/
    platform.props                  the team platform
    shop/
      init.props                    what the teams in shop/ share
      shop-api.props                the team shop-api
      checkout/
        init.props                  imports ../init.props
        payments.props              the team payments, imports init.props
        payments.targets            its lines that need the csproj
```

```xml
<!-- company/teams/shop/checkout/payments.props -->
<Project>
  <PropertyGroup>
    <PackageTags>$(PackageTags);team:payments</PackageTags>
  </PropertyGroup>
  <Import Project="init.props" />
</Project>
```

```xml
<!-- company/teams/shop/checkout/init.props -->
<Project>
  <PropertyGroup>
    <PackageTags>$(PackageTags);checkout</PackageTags>
  </PropertyGroup>
  <Import Project="../init.props" />
</Project>
```

- **The SDK loads the file of the team alone.** `init.props` is a name by custom: a team that leaves the import out gets nothing of its folder, and `da-sdk test` names it with `warn:`, no failure, since that can be meant.
- **The import is the last line**, so the team's defaults come first: a value goes to the first that sets it, of the repository, `payments.props`, `checkout/init.props`, `shop/init.props` and `company/init.props`.
- **`payments.targets` is loaded beside `payments.props`**, and imports an `init.targets` of its folder the same way. Rule files and lists of banned symbols are [items the team's `.props` adds](./analyzers.md#rule-files).
- **A repository names only its team**, `payments`; so a name is in the whole tree once, in lower case. `generate` names both files when it is not. `init` and `tests` name no team and no folder of teams.
- **Every `.props` file in `teams/` is a team or an `init.props`.** What several teams import from elsewhere goes into another folder of `company/`. Scripts and texts can stand anywhere.
- **A team moves with `git mv`**, with its import line set to the new place.

### From the layout of 11.0

11.0 had a file per chapter in `company/chapters/`, which its teams import. `da-sdk generate` refuses that layout and names what it found. Move the files with `git mv`:

| 11.0 | From 11.2.0 on |
| --- | --- |
| `company/analyzers.init.props` | its lines go into `company/init.targets` |
| `company/chapters/shop.props`, `.globalconfig`, `.tests.globalconfig` | `company/teams/shop/init.props`, `.globalconfig`, `.tests.globalconfig` |
| `company/chapters/shop.checkout.props`, a part of `shop` | `company/teams/shop/checkout/init.props` |
| `company/chapters/analyzers.shop.props` | its lines go into `company/teams/shop/init.props`, or `init.targets` when they need the csproj |
| `company/chapters/BannedSymbols.shop.txt` | `company/teams/shop/BannedSymbols.init.txt` |
| `company/teams/payments.*` of a team that imports `shop` | `company/teams/shop/payments.*` |
| `company/teams/analyzers.payments.props` | its lines go into `company/teams/shop/payments.props`, or `payments.targets` when they need the csproj |

Change the lines:

- the `Import` of a chapter becomes `<Import Project="init.props" />`, or `../init.props` from a folder to the one above;
- the property with the name of the chapter, `…_Chapter`, goes;
- the `GlobalAnalyzerConfigFiles` and `AdditionalFiles` lines stay with the file they name.

### From 11.1

11.1 loaded the `init.*` files of a folder by their names, and rules from `init.analyzers.props` and `<team>.analyzers.props`. `da-sdk update` names each file that needs a change:

| 11.1 | From 11.2.0 on |
| --- | --- |
| `teams/shop/init.props`, `init.targets`, loaded for every team in `shop/` | the same files, and the last line of each team's `.props` or `.targets` imports them |
| a team with a `.targets` or a `.globalconfig` file alone | a `.props` file too, which can be an empty `<Project />` |
| `company/init.analyzers.props` | its lines in `company/init.targets` |
| `<team>.analyzers.props`, a folder's `init.analyzers.props` | its lines in the `.props` beside it, those that ask `$(IsTestsProject)` in the `.targets`; each list with `$(…)`, an item with `Condition="'$(DASDK_Module_Analyzers)'=='true'"` |
| `.globalconfig` and `BannedSymbols.*.txt` in `teams/`, loaded by their names | [an item in the `.props` beside them](./analyzers.md#rule-files) |
| the error `FIX001` for a value without a condition that somebody sets again | [a check of your own](#a-fixed-value) |
| a check of yours in place of one of the SDK | its feature `off`, or [a code of its own](./generate-sdk.md#a-check-of-your-own) |

A team that imports two chapters goes into the folder of one, and its own file gets what it needs of the other. A path in a moved file that starts with `$(MSBuildThisFileDirectory)..` needs one more `../` for each folder.

### Rule severities

Which code rules warn, stop the build or are off stands in the same files as everything else: [Analyzers and rule severities](./analyzers.md#rules).

```xml
<!-- company/teams/shop/payments.props -->
<DASDK_RulesError>$(DASDK_RulesError);CA1305</DASDK_RulesError>
```

## The owner layer

The published package is neutral: it gives a repository no name, license, icon or rule. A switch loads the defaults of the kit's owner:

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

The right column is the kit's own [`company/init.props`](https://github.com/DragoAnt/Build.Sdk/blob/main/company/init.props), for the repositories of its owner; the kit's sample uses it. In a generated copy the company's file takes that place, with no switch. Set the switch, like every value here, above the import.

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

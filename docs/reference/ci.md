# CI modules

Three modules read the CI a build runs on: `GitHub` and `GitLab` map their CI's variables onto the kit's properties, which the [version engine](./versioning.md) reads, and `CiMetadata` puts the repository URL, branch and commit they found into the package. Each yields to a value you set.


## GitHub

The `GitHub` module (on by default) maps the [GitHub Actions variables](https://docs.github.com/actions/reference/variables-reference#default-environment-variables) onto the kit's properties. Each one except `DASDK_IsDevEnv` yields to a value you set, which is how another CI system can drive the engine: set `DASDK_IsDevEnv=False` and the properties below from its own variables.

| Property | From |
| --- | --- |
| `DASDK_IsDevEnv` | `False` when `GITHUB_RUN_ID` is set |
| `DASDK_CIPipelineId` | `GITHUB_RUN_ID` |
| `DASDK_BuildNumber` | `GITHUB_RUN_NUMBER` (the run id would overflow a version part) |
| `DASDK_CommitSha` | `GITHUB_SHA` |
| `DASDK_IsReleaseTag`, `DASDK_ReleaseTagRaw`, `DASDK_ReleaseTag` | `GITHUB_REF_TYPE=tag`, `GITHUB_REF_NAME`, and the latter without a leading `v` |
| `DASDK_PullRequestNumber` | from `GITHUB_REF` (`refs/pull/<n>/…`) on `pull_request` / `pull_request_target` events, or from a `GITHUB_REF_NAME` of `<n>/merge` |
| `DASDK_Branch` | `GITHUB_HEAD_REF` on a pull request, else `GITHUB_REF_NAME`: Actions checks out detached, so `.git/HEAD` holds no branch |
| `DASDK_CIRepositoryUrl` | `GITHUB_SERVER_URL/GITHUB_REPOSITORY` |

## GitLab

The `GitLab` module (on by default) maps the [GitLab CI predefined variables](https://docs.gitlab.com/ci/variables/predefined_variables/) the same way. It acts only where `CI_PIPELINE_ID` is set, so it is on next to `GitHub`: each module reads only its own CI.

| Property | From |
| --- | --- |
| `DASDK_IsDevEnv` | `False` when `CI_PIPELINE_ID` is set |
| `DASDK_CIPipelineId` | `CI_PIPELINE_ID` |
| `DASDK_BuildNumber` | `CI_PIPELINE_IID`, the project's own pipeline counter; `CI_PIPELINE_ID` counts across the whole GitLab instance and outgrows a version part, as `GITHUB_RUN_ID` would |
| `DASDK_CommitSha` | `CI_COMMIT_SHA` |
| `DASDK_Branch` | `CI_COMMIT_REF_NAME` (the source branch in a merge-request pipeline; the kit makes its own slug, so `CI_COMMIT_REF_SLUG` is not read) |
| `DASDK_IsReleaseTag`, `DASDK_ReleaseTagRaw`, `DASDK_ReleaseTag` | `CI_COMMIT_TAG` set, its value, and the value without a leading `v` |
| `DASDK_PullRequestNumber` | `CI_MERGE_REQUEST_IID`, set in merge-request pipelines |
| `DASDK_CIRepositoryUrl` | `CI_PROJECT_URL` |
| `DASDK_GitLabHost` | `CI_SERVER_HOST`, else the host of `CI_PROJECT_URL`. A host other than `gitlab.com` is registered for Source Link as a `SourceLinkGitLabHost` item (with `ContentUrl` = `CI_SERVER_URL`; the feature `GitLab.SourceLinkHost`); off CI, set `DASDK_GitLabHost` yourself for a self-hosted instance |

A tag build on a GitLab host gets `PackageReleaseNotes` = `<project URL>/-/releases/<tag>`, other builds `<project URL>/-/releases`, unless `DASDK_ReleasesUrl` is set (empty leaves the link out). A minimal `.gitlab-ci.yml` for a repository that installs the kit as an SDK:

```yaml
build:
  image: mcr.microsoft.com/dotnet/sdk:11.0
  script:
    - dotnet build MyRepo.slnx -c Release
    - dotnet test --solution MyRepo.slnx -c Release --no-build
    - dotnet pack MyRepo.slnx -c Release --no-build -o artifacts
  artifacts:
    paths:
      - artifacts/
```

Branch pipelines get `<prefix>-ci.<pipeline IID>`, merge-request pipelines `<prefix>-pr.<MR IID>.<pipeline IID>` and tag pipelines the tag's version, exactly as on GitHub Actions.

### Deferred builds in a container

The feature `GitLab.DeferredBuild`: a deferred build (`DASDK_DeferredVersion=true`, [Deferred versions](./versioning.md#deferred-versions)) that runs without its pipeline (no `CI_PIPELINE_ID`, as inside a container image the pipeline builds) leaves the `{pipelineId}`, `{branchSlug}`, `{branchTicket}`, `{branchAspectSuffix}` and `{commitShaShort}` placeholders empty, so the image is the same for every pipeline; the job that packs later, with the pipeline's variables, fills them. `{buildNumber}` stays `0`, so the version stays a valid one. A developer build (no `CI_PIPELINE_ID`) has an empty `DASDK_CIPipelineId`.

## CiMetadata

The `CiMetadata` module (on by default, `DASDK_Module_CiMetadata`) writes what a CI module read into the package metadata, so a pack that runs without `.git` (a container build) still names its source, and a pack with `.git` names the same values Source Link would:

| Property | From |
| --- | --- |
| `RepositoryUrl` | `DASDK_CIRepositoryUrl` |
| `RepositoryBranch` | `DASDK_Branch` on CI, but not on a tag build (the feature `CiMetadata.Branch`) |
| `RepositoryCommit` | `DASDK_CommitSha` on CI (the feature `CiMetadata.Commit`) |

NuGet writes them into the nuspec's `repository` element when `PublishRepositoryUrl` is on ([Packaging](./packaging.md)).

### Build metadata

A build knows what no search in the files finds: the version it computed, the packages the restore resolved, what a property is after every import, each warning. With `DASDK_BuildMetadata=true` each build leaves these facts and its [warnings and errors](#warnings-and-errors) in JSON files, one of each per project and target framework, for a CI to keep as an artifact and for a script to merge over many repositories (the feature `CiMetadata.BuildMetadata`). It is off by default. On a developer machine it is `dotnet build -p:DASDK_BuildMetadata=true`; as MSBuild reads the environment too, a pipeline can switch it on without a change in the repository:

```yaml
build:
  image: mcr.microsoft.com/dotnet/sdk:11.0
  variables:
    DASDK_BuildMetadata: "true"
  script:
    - dotnet build MyRepo.slnx -c Release
  artifacts:
    paths:
      - artifacts/build-metadata/
```

`src/Orders/Orders.csproj` for `net10.0` becomes `artifacts/build-metadata/projects/src/Orders/Orders.net10.0.json`; `DASDK_BuildMetadataDirectory` names another folder, from the repository root or absolute; set it in `Directory.Build.props` or for the whole pipeline, so that a later publish of a project at the root knows the folder too and leaves it out. Take a folder of its own, not `.` or one with sources: the `.json` files under its `projects/` and `messages/` belong to no project. The default folder gets a `.gitignore`, so Git does not see it.

```json
{
  "schemaVersion": 1,
  "project": "src/Orders/Orders.csproj",
  "kind": "web",
  "targetFramework": "net10.0",
  "team": "payments",
  "version": "2.4.0-ci.118",
  "versionStrategy": "ReleaseTag",
  "dotnetSdk": "11.0.101",
  "buildSdk": "DragoAnt.Build.Sdk/11.2.0",
  "repository": "https://git.example.com/shop/orders",
  "branch": "main",
  "commit": "0123456789abcdef0123456789abcdef01234567",
  "projectReferences": [
    "src/Orders.Data/Orders.Data.csproj"
  ],
  "noWarn": ["CS1591"],
  "warningsNotAsErrors": [],
  "implicitPackages": {
    "DASDK_MicrosoftPackagesVersion": "10.0.16"
  },
  "versionSources": {
    "Microsoft.EntityFrameworkCore": "DASDK_MicrosoftPackagesVersion",
    "Serilog.Sinks.Console": "Directory.Packages.props"
  },
  "directPackages": {
    "Microsoft.EntityFrameworkCore": "10.0.16",
    "Serilog.Sinks.Console": "6.0.0"
  },
  "transitivePackages": {
    "Serilog": "4.0.0"
  }
}
```

- **`kind`** is `tests`, `tests-library`, `analyzer`, `tool`, `web`, `program` or `library`, the first that fits. A project that packs also has `packageId` and `packageTags`.
- **The packages** are those of this framework at the version the restore resolved; the ones a referenced project brings are transitive.
- **`implicitPackages`** are the [package families](./implicit-packages.md) with a version, by their property, at the version for this framework. **`versionSources`** says where the version of a direct package comes from: the property of its family, a file of the repository, `project` for the csproj, `buildSdk` or `dotnetSdk`. So a package that is pinned beside its family shows.
- **`noWarn` and `warningsNotAsErrors`** are the codes the repository itself mutes, not those of .NET, of this SDK or of a [company's](../how-tos/company-sdk.md) files. A line below the `Sdk.targets` import and a severity in an `.editorconfig` are not among them.
- **A field without a value is left out**, `commit` on a developer machine without Source Link for example. A consumer of the files ignores a field it does not know; `schemaVersion` changes when one gets another meaning or goes.
- **`repository`** is the `RepositoryUrl` a file of the repository or the CI sets. The build does not take the address of the Git remote, which can be a private one, so a developer machine has the field only when the repository sets the property. A packed project with `PublishRepositoryUrl=false` does not have the CI's address either.
- **Paths** start at the repository root, and a project or file outside it is its name alone. **A login** in a URL, all between `://` and the `@` before the host, is cut off in every field and message. A secret in another place, in the query of a URL for example, is not recognized, and neither is a path you write into a field of your own.
- **A field of your own** is an item, in `Directory.Build.targets`, a csproj or a [company's](../how-tos/company-sdk.md) `init.targets`; one with the name of a field above replaces it. Every value is text:

```xml
<ItemGroup>
  <DASDK_BuildMetadataField Include="grpcService" Value="$(GrpcServiceName)" />
</ItemGroup>
```

A file changes only when a fact does, so the same commit gives the same files, up to a version that holds a time or a run number. Nothing else of the build changes: no package or publish folder gets a file. The first build with the switch compiles once, for the compiler's messages. A file that cannot be written is a warning. A design-time build of an editor writes nothing, and neither does `dotnet pack --no-build`. Files of a deleted project stay until you delete the folder.

### Warnings and errors

`artifacts/build-metadata/messages/src/Orders/Orders.net10.0.json` has what NuGet and the compiler, with its analyzers, reported. A compile that fails leaves its errors there too, beside the project's facts, and one that is up to date the messages of the last compile:

```json
{
  "schemaVersion": 1,
  "messages": [
    { "phase": "restore", "level": "warning", "code": "NU1603", "project": "src/Orders/Orders.csproj", "targetFramework": "net10.0", "text": "Orders depends on ..." },
    { "phase": "build", "level": "error", "code": "CS0103", "project": "src/Orders/Orders.csproj", "targetFramework": "net10.0", "file": "src/Orders/Cart.cs", "line": 12, "text": "The name 'x' does not exist in the current context" }
  ]
}
```

The messages come from the compiler's own log (`ErrorLog`), which the SDK asks for in `obj/`; a project's own `ErrorLog` stays and is read when it has the format `version=2.1`. MSBuild lets no build read what its targets report, so `MSB...`, `NETSDK...` and the checks of this SDK are missing here, and a restore that fails reaches no project and writes nothing. A CI that wants these too adds a log to its two commands and keeps it: `dotnet build "-flp:LogFile=artifacts/build-metadata/build.log;Verbosity=quiet"`. That log has every message of the build and costs nothing.

**A path in a text** loses its folders: one of the repository starts at the root, another is its last name, `x.dll` for `C:\Users\jane\.nuget\x.dll`. On Linux and macOS, where a path looks like a route of a web service, this holds for `/home`, `/Users`, `/root`, `/tmp`, `/var`, `/usr`, `/opt`, `/mnt` and `/private`; a text can still name a file elsewhere, and a folder name with a space can leave its last word.

**The compiler's log costs time**: with it the compiler also runs the analyzer rules that are switched off. Measured on a project with nine analyzer files the compile took 55 % more processor time. `DASDK_BuildMetadataMessages=false` leaves the messages out, for a CI that keeps the build's log as above. It also helps where the compiler fails by itself with a log: on Linux it does at a warning below a `#line` whose name begins like an address and is none, `file:x` for example.

### After a restore alone

Without a compile a target writes the same project files, without messages; it needs no `DASDK_BuildMetadata`:

```sh
dotnet msbuild MyRepo.slnx -restore -t:WriteBuildMetadata
```

**In a container build** the files stay in the image, and a cached image keeps the branch and commit it was first built for: take these two from the job that saves the files.

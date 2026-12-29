# DragoAnt.Build.Sdk.Tool

`da-sdk`, the tool of [DragoAnt.Build.Sdk](https://github.com/DragoAnt/MSBuildKit): for the maintainers of a company's own copy of the SDK, and once for a repository that moves to an SDK.

- `da-sdk generate <sdk.yml>` writes an MSBuild SDK package project, `Sdk/`, with its reference pages `Sdk/docs/codes.md` and `properties.md`, from one configuration file and the package `DragoAnt.Build.Sdk` at the version it pins (`sdk: 11.0.0`). `--check` writes nothing and fails when a file would change.
- `da-sdk update <sdk.yml> [<version>]` pins the newest stable version, or the one named, and generates.
- `da-sdk test <sdk.yml>` checks the copy as its CI does: the generated files, the package, a repository that restores it, the shape and docs of every check, and the copy's own test projects.
- `da-sdk pack <sdk.yml> [<version>]` packs the copy.
- `da-sdk changes <sdk.yml> [--from <tag>] [--write]` lists what changed since the last release by who gets it, everyone, the teams in a folder or one team, and checks or starts the entry in `CHANGES.md`.
- `da-sdk migrate <repository> [--migration <file>]` moves a git repository to the SDK: folders, names, check codes and switches, as the `migration.yml` lists them. Without one: from the kit's releases before 11.0.0.

The tool has a version of its own. It works with `DragoAnt.Build.Sdk` 11.2.0 and later, a copy of 11.1 needs the tool 1.1 and one of 11.0 the tool 1.0; one that needs a newer tool carries the tag `da-sdk-tool-<version>`, and an older tool says so and writes nothing.

The configuration and the commands: [Generating your own copy of the SDK](https://github.com/DragoAnt/MSBuildKit/blob/main/docs/how-tos/generate-sdk.md).

# Contoso's checks

The checks of `company/`, written by us; those of the SDK are on the page of its codes. `da-sdk test` looks for a heading with each code.

### CTSDKFIX001

`CTSDKFIX001` (error): a repository, its team, a csproj or a `-p:` sets a value the company fixes: `ManufacturerName`, `FullManufacturerName` or `CTSDK_GitLabHost`.

**Fix:** delete the line in `Directory.Build.props` or the csproj, or the `-p:` argument.

### CTSDKREN001

`CTSDKREN001` (error): `CT_PackageGitLabel` is set, a name from before the SDK, which nothing reads.

**Fix:** rename it to `CTSDK_PackageGitLabel` where it is set.

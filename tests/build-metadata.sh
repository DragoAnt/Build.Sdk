# Build metadata (CiMetadata.BuildMetadata): one JSON file per project and framework, the same after a build, a second build and
# a restore alone, with every awkward character of a value escaped, and no trace of it anywhere else; and one with the warnings and
# errors of NuGet and the compiler, also after a failed compile.
# Sourced by tests/suite.sh after tests/sdk.sh: uses its pass, bad, $out, $clean_env, $sdk_major, sdk_native, sdk_consumer and zip_list.

bm_out="$out/build-metadata"; bm="$bm_out/repo"; rm -rf "$bm_out"
mkdir -p "$bm/src/Lib" "$bm/src/Tool" "$bm_out/outside"
bm_tfm="net$sdk_major.0"
printf '<Project>\n  <PropertyGroup>\n    <DASDK_Module_Analyzers>false</DASDK_Module_Analyzers>\n  </PropertyGroup>\n  <Import Project="Sdk.props" Sdk="DragoAnt.Build.Sdk" />\n</Project>\n' > "$bm/Directory.Build.props"
cat > "$bm/Directory.Build.targets" <<'EOF'
<Project>
  <Import Project="Sdk.targets" Sdk="DragoAnt.Build.Sdk" />
  <ItemGroup Condition="'$(MSBuildProjectName)'=='Lib'">
    <DASDK_BuildMetadataField Include="awkward" Value="&quot;q&quot; 'a' c:\new\table %3B; %25 %2525 %40(Compile) %24(OutputType) * ? (x), &lt;b&gt;&#9;tab&#10;line é 日本" />
    <DASDK_BuildMetadataField Include="kind" Value="contracts" />
    <DASDK_BuildMetadataField Include="nothing" Value="$(NoSuchValue)" />
  </ItemGroup>
</Project>
EOF
cat > "$bm/src/Lib/Lib.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFrameworks>net8.0;$bm_tfm</TargetFrameworks>
    <IsPackable>true</IsPackable>
    <PackageTags>one;two</PackageTags>
    <Authors>Jane Doe</Authors>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Serilog.Sinks.Console" Version="6.0.0" />
    <PackageReference Include="Serilog" Version="4.2.0" Condition="'\$(TargetFramework)'=='net8.0'" />
    <ProjectReference Include="../../../outside/Outside.csproj" />
  </ItemGroup>
</Project>
EOF
printf '<Project Sdk="Microsoft.NET.Sdk">\n  <PropertyGroup>\n    <TargetFramework>netstandard2.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n' > "$bm_out/outside/Outside.csproj"
printf '<Project />\n' > "$bm_out/outside/Directory.Build.props"; cp "$bm_out/outside/Directory.Build.props" "$bm_out/outside/Directory.Build.targets"
printf '<Project Sdk="Microsoft.NET.Sdk.Web">\n  <PropertyGroup>\n    <TargetFramework>%s</TargetFramework>\n    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>\n  </PropertyGroup>\n  <ItemGroup>\n    <Compile Include="Program.cs" />\n    <ProjectReference Include="src/Lib/Lib.csproj" />\n  </ItemGroup>\n</Project>\n' "$bm_tfm" > "$bm/Site.csproj"
printf 'return;\n' > "$bm/Program.cs"
printf 'namespace Lib;\n\n/// <summary>One.</summary>\npublic static class One;\n' > "$bm/src/Lib/One.cs"
printf '<Solution>\n  <Project Path="Site.csproj" />\n  <Project Path="src/Lib/Lib.csproj" />\n</Solution>\n' > "$bm/Repo.slnx"
sdk_consumer "$bm"; cp "$bm/nuget.config" "$bm/global.json" "$bm_out/outside/"
bm_run() { bm_log="$bm_out/$1.log"; shift; (cd "$bm" && $clean_env "$@") > "$bm_log" 2>&1; }
bm_files() { (cd "$1" 2> /dev/null && find . -type f -name '*.json' ! -path './messages/*' | LC_ALL=C sort | while IFS= read -r bm_f; do echo "$bm_f $(cksum < "$bm_f")"; done); }
bm_same() { if [ -n "$3" ] && [ "$2" = "$3" ]; then pass "build metadata: $1"; else bad "build metadata: $1: expected '$3', got '$2'"; fi; }
bm_dir="$bm/artifacts/build-metadata"

bm_run off dotnet build Repo.slnx -c Release -nologo && [ ! -e "$bm/artifacts" ] && pass "build metadata: off by default, a build leaves no file" \
  || { bad "build metadata: off (see $bm_log)"; grep -m 3 error "$bm_log" || true; }
bm_run pack-off dotnet pack src/Lib/Lib.csproj -c Release -nologo --no-build -o "$(sdk_native "$bm_out/pack-off")" || bad "build metadata: pack (see $bm_log)"
bm_run publish-off dotnet publish Site.csproj -c Release -nologo -o "$(sdk_native "$bm_out/publish-off")" || bad "build metadata: publish (see $bm_log)"

bm_on="DASDK_BuildMetadata=true CI_PIPELINE_ID=9 CI_PIPELINE_IID=7 CI_COMMIT_SHA=0123456789abcdef0123456789abcdef01234567 CI_COMMIT_REF_NAME=feat/x CI_PROJECT_URL=https://bot:token@git.example.com/g/p"
# shellcheck disable=SC2086
bm_run on env $bm_on dotnet build Repo.slnx -c Release -nologo --no-restore || { bad "build metadata: a build with it (see $bm_log)"; grep -m 3 error "$bm_log" || true; }
bm_same "one file per project and framework, at the project's path" "$(bm_files "$bm_dir" | sed 's/ .*//' | tr '\n' ' ')" \
  "$(printf '%s\n' "./projects/Site.$bm_tfm.json" ./projects/src/Lib/Lib.net8.0.json "./projects/src/Lib/Lib.$bm_tfm.json" | LC_ALL=C sort | tr '\n' ' ')"
bm_dotnet=$(cd "$bm" && $clean_env dotnet --version | tr -d '\r')
cat > "$bm_out/expected.json" <<EOF
{
  "schemaVersion": 1,
  "project": "src/Lib/Lib.csproj",
  "targetFramework": "net8.0",
  "packageId": "Lib",
  "packageTags": "one;two",
  "version": "0.0.0-ci.7",
  "versionStrategy": "ReleaseTag",
  "dotnetSdk": "$bm_dotnet",
  "buildSdk": "DragoAnt.Build.Sdk/$sdk_version",
  "repository": "https://git.example.com/g/p",
  "branch": "feat/x",
  "commit": "0123456789abcdef0123456789abcdef01234567",
  "awkward": "\"q\" 'a' c:\\\\new\\\\table ;; % %25 @(Compile) \$(OutputType) * ? (x), <b>\\ttab\\nline é 日本",
  "kind": "contracts",
  "projectReferences": [
    "Outside.csproj"
  ],
  "noWarn": [],
  "warningsNotAsErrors": [],
  "implicitPackages": {
  },
  "versionSources": {
    "Serilog": "project",
    "Serilog.Sinks.Console": "project"
  },
  "directPackages": {
    "Serilog": "4.2.0",
    "Serilog.Sinks.Console": "6.0.0"
  },
  "transitivePackages": {
  }
}
EOF
tr -d '\r' < "$bm_dir/projects/src/Lib/Lib.net8.0.json" > "$bm_out/actual.json" 2> /dev/null || true
cmp -s "$bm_out/expected.json" "$bm_out/actual.json" && pass "build metadata: the whole file: escapes, an own field, a replaced one, no login, no path of the machine, the packages of this framework" \
  || { bad "build metadata: the file differs"; diff "$bm_out/expected.json" "$bm_out/actual.json" || true; }
bm_site=$(tr -d '\r\n' < "$bm_dir/projects/Site.$bm_tfm.json" 2> /dev/null || true)
case "$bm_site" in
  *'"kind": "web",'*'"projectReferences": [    "src/Lib/Lib.csproj"  ],  "noWarn": [],  "warningsNotAsErrors": [],  "implicitPackages": {  },  "versionSources": {  },  "directPackages": {  },  "transitivePackages": {    "Serilog": "4.0.0",    "Serilog.Sinks.Console": "6.0.0"  }}') pass "build metadata: a web project, and what a referenced project brings is transitive" ;;
  *) bad "build metadata: Site.$bm_tfm.json is $bm_site" ;;
esac
bm_first=$(bm_files "$bm_dir")
bm_same "git ignores the default folder" "$(tr -d '\r\n' < "$bm_dir/.gitignore" 2> /dev/null)" '*'
bm_same "a build without a warning says so" "$(tr -d ' \r\n' < "$bm_dir/messages/src/Lib/Lib.net8.0.json" 2> /dev/null)" '{"schemaVersion":1,"messages":[]}'

touch "$bm_out/mark"; sleep 1
# shellcheck disable=SC2086
bm_run again env $bm_on dotnet build Repo.slnx -c Release -nologo --no-restore -v:n || bad "build metadata: the second build (see $bm_log)"
[ -z "$(find "$bm_dir" -type f -newer "$bm_out/mark")" ] && [ "$(grep -c 'Skipping target "CoreCompile"' "$bm_log")" -ge 3 ] \
  && pass "build metadata: a second build compiles nothing and touches no file" || bad "build metadata: a second build compiled or wrote again (see $bm_log)"

rm -rf "$bm_dir"
# shellcheck disable=SC2086
bm_run one env $bm_on dotnet build src/Lib/Lib.csproj -f net8.0 -c Release -nologo --no-restore || bad "build metadata: one project (see $bm_log)"
bm_same "a build of one project and framework writes its file alone" "$(bm_files "$bm_dir")" "$(echo "$bm_first" | grep 'Lib.net8.0')"

bm_run packed env DASDK_BuildMetadata=true dotnet pack src/Lib/Lib.csproj -c Release -nologo -o "$(sdk_native "$bm_out/pack-on")" || bad "build metadata: pack with it (see $bm_log)"
bm_run published env DASDK_BuildMetadata=true dotnet publish Site.csproj -c Release -nologo -o "$(sdk_native "$bm_out/publish-on")" || bad "build metadata: publish with it (see $bm_log)"
bm_same "the package holds the same files with it" "$(zip_list "$bm_out"/pack-on/*.nupkg | grep -v psmdcp | LC_ALL=C sort)" "$(zip_list "$bm_out"/pack-off/*.nupkg | grep -v psmdcp | LC_ALL=C sort)"
bm_same "the publish folder of a project at the root too" "$(cd "$bm_out/publish-on" && find . -type f | LC_ALL=C sort)" "$(cd "$bm_out/publish-off" && find . -type f | LC_ALL=C sort)"
bm_run published-late dotnet publish Site.csproj -c Release -nologo -o "$(sdk_native "$bm_out/publish-late")" || bad "build metadata: publish after it (see $bm_log)"
[ -d "$bm_dir/projects" ] || bad "build metadata: no files of an earlier build to leave out"
bm_same "and one without the switch, when the files of an earlier build are there" "$(cd "$bm_out/publish-late" && find . -type f | LC_ALL=C sort)" "$(cd "$bm_out/publish-off" && find . -type f | LC_ALL=C sort)"

# With -p: the folder is a global property, which the kit cannot rewrite.
rm -rf "$bm_dir"; bm_other="$bm_out/other folder"
# shellcheck disable=SC2086
bm_run target env $bm_on dotnet msbuild Repo.slnx -nologo -restore -t:WriteBuildMetadata -p:Configuration=Debug "-p:DASDK_BuildMetadataDirectory=$(sdk_native "$bm_other")" \
  || { bad "build metadata: the target (see $bm_log)"; grep -m 3 error "$bm_log" || true; }
bm_same "the target after a restore writes the same files, into the folder asked for" "$(bm_files "$bm_other")" "$bm_first"
[ -z "$(find "$bm" -path '*Debug*' -name '*.dll')" ] && [ ! -e "$bm_dir" ] && pass "build metadata: and compiles nothing" || bad "build metadata: the target compiled, or wrote to the default folder too"

bm_run design env DASDK_BuildMetadata=true dotnet msbuild src/Lib/Lib.csproj -nologo -t:Build -p:DesignTimeBuild=true -p:TargetFramework=net8.0 -p:Configuration=Release || true
[ ! -e "$bm_dir" ] && pass "build metadata: a design-time build writes nothing" || bad "build metadata: a design-time build wrote $bm_dir"
printf 'x' > "$bm/artifacts-file"
bm_run readonly env DASDK_BuildMetadata=true DASDK_BuildMetadataDirectory=artifacts-file dotnet build src/Lib/Lib.csproj -f net8.0 -c Release -nologo --no-restore && grep -q 'warning MSB' "$bm_log" \
  && pass "build metadata: a folder that cannot be written is a warning" || bad "build metadata: a folder that cannot be written (see $bm_log)"

# Warnings and errors, and where versions come from: a repository with central versions, its own muted codes and a folder with a space.
bn="$bm_out/warn"; mkdir -p "$bn/src/My Lib" "$bn/src/Plain"
cat > "$bn/Directory.Build.props" <<'EOF'
<Project>
  <PropertyGroup>
    <DASDK_Module_Analyzers>false</DASDK_Module_Analyzers>
    <NoWarn>$(NoWarn);CS0169,0414</NoWarn>
    <DASDK_MicrosoftPackagesVersion>8.0.0</DASDK_MicrosoftPackagesVersion>
    <DASDK_MicrosoftRuntimePackagesVersion_Net8>8.0.2</DASDK_MicrosoftRuntimePackagesVersion_Net8>
    <NuGetAudit>false</NuGetAudit>
  </PropertyGroup>
  <Import Project="Sdk.props" Sdk="DragoAnt.Build.Sdk" />
</Project>
EOF
printf '<Project>\n  <Import Project="Sdk.targets" Sdk="DragoAnt.Build.Sdk" />\n</Project>\n' > "$bn/Directory.Build.targets"
cat > "$bn/Directory.Packages.props" <<'EOF'
<Project>
  <PropertyGroup>
    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
  </PropertyGroup>
  <ItemGroup>
    <PackageVersion Include="Serilog" Version="4.2.0" />
    <PackageVersion Include="Serilog.Sinks.Console" Version="5.0.0" />
    <PackageVersion Include="Serilog.Sinks.File" Version="5.0.1-dev-00001" />
  </ItemGroup>
</Project>
EOF
cat > "$bn/src/My Lib/Lib.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFrameworks>net8.0;$bm_tfm</TargetFrameworks>
    <NoWarn>\$(NoWarn);CS0649</NoWarn>
    <WarningsNotAsErrors>\$(WarningsNotAsErrors);CS0168</WarningsNotAsErrors>
    <TreatWarningsAsErrors>false</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Serilog" />
    <PackageReference Include="Serilog.Sinks.Console" VersionOverride="6.0.0" />
    <PackageReference Include="Microsoft.Extensions.Options" />
    <PackageReference Include="Serilog.Sinks.Debug" VersionOverride="2.0.1-none" Condition="'\$(TargetFramework)'=='net8.0'" />
  </ItemGroup>
</Project>
EOF
cat > "$bn/src/My Lib/A.cs" <<'EOF'
namespace Lib;

internal static class A
{
    internal static int M()
    {
#warning "q" a\new; 50%25 $(x) @(y) é 日本
        int unused;
#if BROKEN
        return nope;
#else
        return 1;
#endif
    }
}
EOF
cp -R "$bn/src/My Lib/A.cs" "$bn/src/Plain/A.cs"
printf '<Project Sdk="Microsoft.NET.Sdk">\n  <PropertyGroup>\n    <TargetFramework>%s</TargetFramework>\n    <ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally>\n    <TreatWarningsAsErrors>false</TreatWarningsAsErrors>\n    <ErrorLog>obj/own.sarif,version=2.1</ErrorLog>\n  </PropertyGroup>\n  <ItemGroup>\n    <PackageReference Include="Microsoft.Extensions.Options" />\n    <PackageReference Include="Microsoft.Extensions.Primitives" Version="8.0.0" />\n  </ItemGroup>\n</Project>\n' "$bm_tfm" > "$bn/src/Plain/Plain.csproj"
printf '<Solution>\n  <Project Path="src/My Lib/Lib.csproj" />\n  <Project Path="src/Plain/Plain.csproj" />\n</Solution>\n' > "$bn/Repo.slnx"
sdk_consumer "$bn"
bn_run() { bm_log="$bm_out/$1.log"; shift; (cd "$bn" && $clean_env "$@") > "$bm_log" 2>&1; }
bn_dir="$bn/artifacts/build-metadata"
bn_text() { sed -n "s/^ *{ \(.*\) },\{0,1\}\r\{0,1\}\$/\1/p" "$1" 2> /dev/null; }

# Compiled before without the switch: with it the compiler has to run once, or there is nothing to read.
bn_run warn-off dotnet build Repo.slnx -c Release -nologo || { bad "build metadata: the warnings' build (see $bm_log)"; grep -m 3 error "$bm_log" || true; }
[ ! -e "$bn/artifacts" ] && [ -z "$(find "$bn" -name 'build-metadata.sarif')" ] && pass "build metadata: off, no compiler log either" || bad "build metadata: a compiler log without the switch"
bn_run warn-on dotnet build Repo.slnx -c Release -nologo --no-restore -p:DASDK_BuildMetadata=true || { bad "build metadata: the warnings' build with it (see $bm_log)"; grep -m 3 error "$bm_log" || true; }
bn_lib="$bn_dir/messages/src/My Lib/Lib.net8.0.json"
bn_where='"project": "src/My Lib/Lib.csproj", "targetFramework": "net8.0"'
bm_same "the compiler's warnings with file and line, the awkward text as it is, once each" "$(bn_text "$bn_lib" | grep '"build"' | LC_ALL=C sort)" \
  "$(printf '%s\n' "\"phase\": \"build\", \"level\": \"warning\", \"code\": \"CS0168\", $bn_where, \"file\": \"src/My Lib/A.cs\", \"line\": 8, \"text\": \"The variable 'unused' is declared but never used\"" \
    "\"phase\": \"build\", \"level\": \"warning\", \"code\": \"CS1030\", $bn_where, \"file\": \"src/My Lib/A.cs\", \"line\": 7, \"text\": \"#warning: '\\\"q\\\" a\\\\new; 50%25 \$(x) @(y) é 日本'\"")"
bm_same "NuGet's warning at the framework it is for" "$(bn_text "$bn_lib" | grep -c '"phase": "restore", "level": "warning", "code": "NU1603", .*Serilog.Sinks.Debug')$(grep -c NU1603 "$bn_dir/messages/src/My Lib/Lib.$bm_tfm.json")" 10
grep -q '"code": "CS0168", .*"file": "src/Plain/A.cs", "line": 8' "$bn_dir/messages/src/Plain/Plain.$bm_tfm.json" 2> /dev/null && [ -f "$bn/src/Plain/obj/own.sarif" ] && [ -z "$(find "$bn/src/Plain" -name 'build-metadata.sarif')" ] \
  && pass "build metadata: a project's own ErrorLog stays and is read" || bad "build metadata: a project's own ErrorLog"
if command -v jq > /dev/null 2>&1; then
  find "$bn_dir" -name '*.json' > "$bm_out/json.list"; bn_bad=0
  while IFS= read -r bn_f; do jq -e . < "$bn_f" > /dev/null 2>&1 || { bn_bad=1; echo "      not JSON: $bn_f"; }; done < "$bm_out/json.list"
  [ "$bn_bad" = 0 ] && [ "$(wc -l < "$bm_out/json.list")" -eq 6 ] && pass "build metadata: every file is JSON" || bad "build metadata: a file that is no JSON, or not 6 files"
fi
bn_facts() { sed -n '/"noWarn"/,/"directPackages"/p' "$1" 2> /dev/null | tr -d '\r\n' | sed 's/  */ /g'; }
bm_same "the repository's muted codes, its families and where each version comes from" "$(bn_facts "$bn_dir/projects/src/My Lib/Lib.net8.0.json")" \
  ' "noWarn": ["CS0169", "CS0414", "CS0649"], "warningsNotAsErrors": ["CS0168"], "implicitPackages": { "DASDK_MicrosoftPackagesVersion": "8.0.0", "DASDK_MicrosoftRuntimePackagesVersion": "8.0.2" }, "versionSources": { "Microsoft.Extensions.Options": "DASDK_MicrosoftRuntimePackagesVersion", "Serilog": "Directory.Packages.props", "Serilog.Sinks.Console": "project", "Serilog.Sinks.Debug": "project" }, "directPackages": {'
case "$(bn_facts "$bn_dir/projects/src/Plain/Plain.$bm_tfm.json")" in
  *'"versionSources": { "Microsoft.Extensions.Options": "DASDK_MicrosoftRuntimePackagesVersion", "Microsoft.Extensions.Primitives": "project" }'*) pass "build metadata: without central versions a pin beside its family is seen too" ;;
  *) bad "build metadata: Plain: $(bn_facts "$bn_dir/projects/src/Plain/Plain.$bm_tfm.json")" ;;
esac

bn_built=$(bm_files "$bn_dir"); rm -rf "$bn_dir"
bn_run warn-target dotnet msbuild Repo.slnx -nologo -restore -t:WriteBuildMetadata -p:Configuration=Release || bad "build metadata: the target without the switch (see $bm_log)"
bm_same "the target without the switch writes the same, the families too" "$(bm_files "$bn_dir")" "$bn_built"

rm -rf "$bn_dir"
bn_run warn-broken dotnet build Repo.slnx -c Release -nologo --no-restore -p:DASDK_BuildMetadata=true -p:DefineConstants=BROKEN && bad "build metadata: the broken build passed" || true
bm_same "a failed compile leaves its error, the warnings and NuGet's" "$(bn_text "$bn_lib" | sed 's/.*"level": "\([a-z]*\)", "code": "\([A-Z0-9]*\)".*/\1 \2/' | LC_ALL=C sort | tr '\n' ' ')" 'error CS0103 warning CS0168 warning CS1030 warning NU1603 '
bm_same "and the project's facts" "$(bm_files "$bn_dir" | grep 'My Lib/Lib.net8.0')" "$(echo "$bn_built" | grep 'My Lib/Lib.net8.0')"
rm -rf "$bn_dir"; find "$bn" -name '*.sarif' -exec rm {} +
bn_run warn-facts dotnet build Repo.slnx -c Release -nologo --no-restore -p:DASDK_BuildMetadata=true -p:DASDK_BuildMetadataMessages=false || bad "build metadata: without messages (see $bm_log)"
[ -f "$bn_dir/projects/src/My Lib/Lib.net8.0.json" ] && [ ! -e "$bn_dir/messages" ] && [ -z "$(find "$bn" -name 'build-metadata.sarif')" ] \
  && pass "build metadata: without messages no compiler log, the project files stay" || bad "build metadata: without messages: a log, a message file or no project file"
rm -rf "$bn_dir"
bn_run warn-false env DASDK_BuildMetadata=true dotnet build Repo.slnx -c Release -nologo --no-restore -p:DASDK_BuildMetadata=false || bad "build metadata: false on the command line (see $bm_log)"
[ ! -e "$bn_dir" ] && pass "build metadata: false on the command line wins over the environment" || bad "build metadata: false on the command line did not win"

# What a file must not say: a login, a path of the machine. And a file name with every awkward character, and a framework with a
# platform, whose version the project does not write.
bo="$bm_out/private"; mkdir -p "$bo/src"; bo_win="$bm_tfm-windows"
cp "$bn/Directory.Build.targets" "$bo/"
printf '<Project>\n  <PropertyGroup>\n    <DASDK_Module_Analyzers>false</DASDK_Module_Analyzers>\n    <RepositoryUrl>https://jane@corp.example:T0KEN@git.example.com/g/p</RepositoryUrl>\n  </PropertyGroup>\n  <Import Project="Sdk.props" Sdk="DragoAnt.Build.Sdk" />\n</Project>\n' > "$bo/Directory.Build.props"
cat > "$bo/src/App.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFrameworks>$bm_tfm;$bo_win</TargetFrameworks>
    <EnableWindowsTargeting>true</EnableWindowsTargeting>
    <TreatWarningsAsErrors>false</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Serilog.Sinks.Debug" Version="2.0.1-none" Condition="'\$(TargetFramework)'=='$bo_win'" />
    <DASDK_BuildMetadataField Include="feed" Value="see https://jane:T0KEN@feed.example.com/v3" />
  </ItemGroup>
</Project>
EOF
cat > "$bo/src/é a#b%25 [1]+ç.cs" <<'EOF'
namespace App;

internal static class A
{
#warning at "C:\Users\Jane Doe\.nuget\x.dll", C:\Users\O'Brien\a.txt, \\server\share\b.txt, D:/Jane Doe/d.txt, /home/jane/.nuget/c.dll; https://jane@corp.example:T0KEN@git.example.com/g/p and /api/orders/{id}
}
EOF
sdk_consumer "$bo"
sed 's#</configuration>#  <auditSources>\n    <clear />\n    <add key="audit" value="https://jane:T0KEN@127.0.0.1:9/index.json" />\n  </auditSources>\n</configuration>#' "$bo/nuget.config" > "$bo/nuget.config.new" && mv "$bo/nuget.config.new" "$bo/nuget.config"
bm_log="$bm_out/private.log"
(cd "$bo" && $clean_env dotnet build src/App.csproj -c Release -nologo -p:DASDK_BuildMetadata=true) > "$bm_log" 2>&1 || { bad "build metadata: the build with a login (see $bm_log)"; grep -m 3 error "$bm_log" || true; }
bo_dir="$bo/artifacts/build-metadata"; bo_messages="$bo_dir/messages/src/App.$bo_win.json"
bm_same "a file name with accents, a hash and a percent sign, and a text without a login or a folder of the machine" "$(bn_text "$bo_messages" | sed -n 's/.*"CS1030", .*"file"/"file"/p')" \
  "\"file\": \"src/é a#b%25 [1]+ç.cs\", \"line\": 5, \"text\": \"#warning: 'at \\\"x.dll\\\", a.txt, b.txt, d.txt, c.dll; https://git.example.com/g/p and /api/orders/{id}'\""
bm_same "NuGet's warning at a framework with a platform, and there alone" "$(grep -c '"NU1603"' "$bo_messages")$(grep -c '"NU1603"' "$bo_dir/messages/src/App.$bm_tfm.json")" 10
sed -n '/"directPackages"/,/}/p' "$bo_dir/projects/src/App.$bo_win.json" | grep '"Serilog.Sinks.Debug"' > /dev/null && ! grep -q '"Serilog' "$bo_dir/projects/src/App.$bm_tfm.json" \
  && pass "build metadata: the packages of a framework with a platform" || bad "build metadata: the packages of $bo_win"
bm_same "no login of a project, a field or a feed" "$(grep -c '"NU1900", .*https://127.0.0.1:9/' "$bo_messages") $(grep -rlE 'T0KEN|jane' "$bo_dir") $(sed -n 's/^  "\(repository\|feed\)": "\(.*\)",.*/\2/p' "$bo_dir/projects/src/App.$bo_win.json" | tr '\n' ' ')" \
  "1  https://git.example.com/g/p see https://feed.example.com/v3 "

# Every character a path, a tag or a message can have, in all of them at once: MSBuild must take none for code. No @(...) in a folder
# and no %41, and no double quote on Linux, with which .NET itself builds nothing, and no semicolon in the root, where NuGet does not find its nuget.config. Two files, a project of one framework and one of several that names it.
bu_n="O'B ;\$(X)%(y)100%,&#é [1] @"; bu_f="$bu_n@(Compile)"
bu="$bm_out/$(echo "$bu_n" | tr -d ';')"; mkdir -p "$bu/app" "$bu/$bu_n"
cp "$bn/Directory.Build.targets" "$bu/"
printf '<Project>\n  <PropertyGroup>\n    <DASDK_Module_Analyzers>false</DASDK_Module_Analyzers>\n    <TreatWarningsAsErrors>false</TreatWarningsAsErrors>\n    <NoWarn>$(NoWarn);O'"'"'B;@(Compile)</NoWarn>\n  </PropertyGroup>\n  <Import Project="Sdk.props" Sdk="DragoAnt.Build.Sdk" />\n</Project>\n' > "$bu/Directory.Build.props"
cat > "$bu/$bu_n/$bu_n.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFrameworks>net8.0;$bm_tfm</TargetFrameworks>
    <IsPackable>true</IsPackable>
    <PackageTags>O'B;@(Compile);%(y);%24(X);100%;a,&amp;#é [1]</PackageTags>
  </PropertyGroup>
</Project>
EOF
printf '<Project Sdk="Microsoft.NET.Sdk">\n  <PropertyGroup>\n    <TargetFramework>%s</TargetFramework>\n  </PropertyGroup>\n  <ItemGroup>\n    <ProjectReference Include="../*/O*.csproj" />\n  </ItemGroup>\n</Project>\n' "$bm_tfm" > "$bu/app/App.csproj"
printf '#warning %s\n' "$bu_f\"" > "$bu/$bu_n/$bu_f.cs"
printf '#warning %s\n' "$bu_n" > "$bu/$bu_n/Second.cs"
cp "$bu/$bu_n/Second.cs" "$bu/app/"
sdk_consumer "$bu"
bu_json() { printf '%s' "$1" | sed 's/"/\\"/g'; }
bu_run() { bm_log="$bm_out/$1.log"; shift; (cd "$bu/$bu_n" && $clean_env "$@" && cd ../app && $clean_env "$@") > "$bm_log" 2>&1; }
bu_run names-off dotnet build -c Release -nologo || { bad "build metadata: the names' build without it (see $bm_log)"; grep -m 3 error "$bm_log" || true; }
bu_run names-on dotnet build -c Release -nologo -p:DASDK_BuildMetadata=true || { bad "build metadata: the names' build with it (see $bm_log)"; grep -m 3 error "$bm_log" || true; }
bu_dir="$bu/artifacts/build-metadata"
for bu_t in net8.0 "$bm_tfm"; do
  bm_same "every awkward character in a path and a message, two files, $bu_t" "$(bn_text "$bu_dir/messages/$bu_n/$bu_n.$bu_t.json" | sed 's/.*"project": //' | LC_ALL=C sort)" \
    "$(for bu_x in "$bu_f.cs|$bu_f\"" "Second.cs|$bu_n"; do printf '"%s", "targetFramework": "%s", "file": "%s", "line": 1, "text": "#warning: '"'%s'"'"\n' "$bu_n/$bu_n.csproj" "$bu_t" "$bu_n/${bu_x%%|*}" "$(bu_json "${bu_x#*|}")"; done | LC_ALL=C sort)"
  bm_same "and in a project's name, its tags and codes, $bu_t" "$(sed -n 's/^  "\(project\|packageId\|packageTags\|noWarn\)": \(.*\),\r\{0,1\}$/\2/p' "$bu_dir/projects/$bu_n/$bu_n.$bu_t.json" | tr '\n' '|')" \
    "\"$bu_n/$bu_n.csproj\"|\"$bu_n\"|\"O'B;@(Compile);%(y);\$(X);100%;a,&#é [1]\"|[\"O'B\", \"@(Compile)\"]|"
done
bm_same "and in a reference" "$(tr -d '\r\n' < "$bu_dir/projects/app/App.$bm_tfm.json" | sed 's/.*"projectReferences": \[ *\(.*\)  \],  "noWarn".*/\1/')" "\"$bu_n/$bu_n.csproj\""
if command -v jq > /dev/null 2>&1; then
  find "$bu_dir" -name '*.json' > "$bm_out/names.list"; bu_bad=$(while IFS= read -r bn_f; do jq -e . < "$bn_f" > /dev/null 2>&1 || echo "$bn_f"; done < "$bm_out/names.list")
  [ -z "$bu_bad" ] && [ "$(wc -l < "$bm_out/names.list")" -eq 6 ] && pass "build metadata: and every file is JSON" || bad "build metadata: no JSON, or not 6 files: $bu_bad"
fi
# A #line names a file as it likes, also one that is no address and no path. The compiler looks for it only to embed it, and on
# Linux it stops by itself, for its log, at a name such as http://[/.
printf '#line 1 "c:bad"\n#warning a\n#line 1 "file:x"\n#warning b\n#line 1 "file:///c:y"\n#warning c\n#line 1 "Pages/My Page.razor"\n#warning d\n' > "$bu/app/Second.cs"
bm_log="$bm_out/names-line.log"
(cd "$bu/app" && $clean_env dotnet build -c Release -nologo -p:DASDK_BuildMetadata=true -p:EmbedUntrackedSources=false) > "$bm_log" 2>&1 && [ "$(bn_text "$bu_dir/messages/app/App.$bm_tfm.json" | grep -c '"file": "')" -eq 4 ] \
  && grep -q '"file": "Pages/My Page.razor", "line": 1' "$bu_dir/messages/app/App.$bm_tfm.json" && pass "build metadata: and whatever a #line names" || bad "build metadata: a #line (see $bm_log)"

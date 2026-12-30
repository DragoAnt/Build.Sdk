# Build metadata (CiMetadata.BuildMetadata): one JSON file per project and framework, the same after a build, a second build and
# a restore alone, with every awkward character of a value escaped, and no trace of it anywhere else.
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
bm_files() { (cd "$1" 2> /dev/null && find . -type f | LC_ALL=C sort | while IFS= read -r bm_f; do echo "$bm_f $(cksum < "$bm_f")"; done); }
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
  "$(printf '%s\n' "./Site.$bm_tfm.json" ./src/Lib/Lib.net8.0.json "./src/Lib/Lib.$bm_tfm.json" | LC_ALL=C sort | tr '\n' ' ')"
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
  "directPackages": {
    "Serilog": "4.2.0",
    "Serilog.Sinks.Console": "6.0.0"
  },
  "transitivePackages": {
  }
}
EOF
tr -d '\r' < "$bm_dir/src/Lib/Lib.net8.0.json" > "$bm_out/actual.json" 2> /dev/null || true
cmp -s "$bm_out/expected.json" "$bm_out/actual.json" && pass "build metadata: the whole file: escapes, an own field, a replaced one, no login, no path of the machine, the packages of this framework" \
  || { bad "build metadata: the file differs"; diff "$bm_out/expected.json" "$bm_out/actual.json" || true; }
bm_site=$(tr -d '\r\n' < "$bm_dir/Site.$bm_tfm.json" 2> /dev/null || true)
case "$bm_site" in
  *'"kind": "web",'*'"projectReferences": [    "src/Lib/Lib.csproj"  ],  "directPackages": {  },  "transitivePackages": {    "Serilog": "4.0.0",    "Serilog.Sinks.Console": "6.0.0"  }}') pass "build metadata: a web project, and what a referenced project brings is transitive" ;;
  *) bad "build metadata: Site.$bm_tfm.json is $bm_site" ;;
esac
bm_first=$(bm_files "$bm_dir")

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

#!/bin/sh
# Writes template/__N__.Analyzers/res/<name>.chosen.globalconfig and <name>.all.globalconfig from the packages Analyzers.targets
# names, at the versions it pins: the compiler lists every rule of an analyzer in its SARIF log. Run it after a change of a version
# (the .NET SDK must be the newest line of tools/sdk-lines, whose compiler loads every rule); a test compares the versions.
# Usage: sh tools/analyzer-rules.sh [name...]
set -eu
root=$(cd "$(dirname "$0")/.." && pwd)
module="$root/template/__N__.Analyzers"
work="$root/dist/analyzer-rules"
rm -rf "$work"; mkdir -p "$work"
trap 'rm -rf "$work"' EXIT INT TERM
cd "$work"
for f in Directory.Build.props Directory.Build.targets Directory.Packages.props; do echo '<Project />' > "$f"; done
printf '{ "sdk": { "version": "%s.0.100", "rollForward": "latestMinor" } }\n' "$(sed 's/#.*//' "$root/tools/sdk-lines" | tr -s ' \r' '\n\n' | sort -n | tail -n 1)" > global.json
echo 'class C { }' > C.cs
cat > rules.csproj <<'P'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>netstandard2.0</TargetFramework><EnableNETAnalyzers>false</EnableNETAnalyzers></PropertyGroup>
  <ItemGroup><PackageReference Include="$(RulesPackage)" Version="[$(RulesVersion)]" PrivateAssets="all" /></ItemGroup>
</Project>
P
# "<name> <package> <version>", the version from the default of its property.
cat "$module/Analyzers.targets" "$root/template/__N__.ImplicitPackages/families/testing.targets" | tr -d '\r' | awk '
  match($0, /<__P__PackageVersion_[A-Za-z]+/) { p = substr($0, RSTART + 1, RLENGTH - 1); v = $0; sub(/^[^>]*>/, "", v); sub(/<.*/, "", v); version[p] = v }
  /<__P__Analyzer Include="[A-Z]/ { split($0, a, "\""); n++; name[n] = a[2]; package[n] = a[4]; property[n] = a[8] }
  END { for (i = 1; i <= n; i++) print name[i], package[i], version[property[i]] }' > packages
while read -r name package version; do
  [ $# -eq 0 ] || case " $* " in *" $name "*) ;; *) continue ;; esac
  rm -rf obj bin
  dotnet build rules.csproj -nologo -v q "-p:RulesPackage=$package" "-p:RulesVersion=$version" "-p:ErrorLog=rules.sarif%2Cversion=2.1" < /dev/null > build.log 2>&1 \
    || { cat build.log >&2; exit 1; }
  # "<id> <level>": the rules are the objects of tool.driver.rules; a rule without a level is a warning.
  tr -d '\r' < rules.sarif | awk '
    /^          "rules": \[/ { on = 1; next }
    on && /^          \]/ { on = 0 }
    on && /^              "id": / { split($0, a, "\""); id = a[4]; level = "warning" }
    on && /^                "level": / { split($0, a, "\""); level = a[4] }
    on && /^            }/ { print id, level }' | LC_ALL=C sort -u > rules
  [ -s rules ] || { echo "analyzer-rules: no rule of $package $version in the compiler's log" >&2; exit 1; }
  for mode in chosen all; do
    {
      echo "# $package $version, written by tools/analyzer-rules.sh. Above the package's own files (-100), below every file of a company (0 to 99)."
      if [ "$mode" = chosen ]; then echo "# Every rule of the package: a rule file of a level switches one on."
      else echo "# The rules the package has as errors: a warning, so a look at the package breaks no build."; fi
      echo "is_global = true"
      echo "global_level = -1"
      echo
      awk -v mode="$mode" 'mode == "chosen" { print "dotnet_diagnostic." $1 ".severity = none" } mode == "all" && $2 == "error" { print "dotnet_diagnostic." $1 ".severity = warning" }' rules
    } > "$module/res/$name.$mode.globalconfig"
  done
  echo "$name: $package $version, $(wc -l < rules | tr -d ' ') rules, $(grep -c ' error$' rules || true) errors"
done < packages

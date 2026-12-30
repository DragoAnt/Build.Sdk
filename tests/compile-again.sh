# A changed compiler setting compiles again (Core, the target _DASDK_CompileAgain), and the same settings do not.
# Sourced by tests/suite.sh after tests/tfm-constants.sh, which built the project: uses its pass, bad, $out, $clean_env, $sdk_major and $tfm_fixture.

ca_project="$tfm_fixture/Net$sdk_major.Tests/Net$sdk_major.Tests.csproj"
# ca_expect <compiled|skipped> <what> [property]: builds with the property and looks whether the compiler ran.
ca_expect() {
  ca_want="$1"; ca_what="$2"; shift 2; ca_log="$out/compile-again.log"; ca_got=compiled
  $clean_env dotnet build "$ca_project" -c Release -nologo --no-restore -v:n "$@" > "$ca_log" 2>&1 || ca_got=failed
  if grep -q 'Skipping target "CoreCompile"' "$ca_log"; then ca_got=skipped; fi
  if [ "$ca_got" = "$ca_want" ]; then pass "compile again: $ca_what: $ca_got"; else bad "compile again: $ca_what: expected $ca_want, got $ca_got (see $ca_log)"; fi
}
ca_expect skipped "the same settings"
# The company folder of the kit switches it on, so the change is to switch it off.
ca_expect compiled "TreatWarningsAsErrors" -p:TreatWarningsAsErrors=false
ca_expect skipped "TreatWarningsAsErrors as before" -p:TreatWarningsAsErrors=false
ca_expect compiled "WarningsAsErrors" "-p:WarningsAsErrors=CS0168%3BCS0219"
ca_expect compiled "Nullable" -p:Nullable=disable
ca_expect compiled "AnalysisMode" -p:AnalysisMode=None

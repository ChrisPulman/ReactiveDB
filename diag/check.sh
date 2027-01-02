# Variants: with or without the Defender scan, with or without the installation, at a chosen age of the job.
set -uo pipefail
trap 'echo "INT received by bash" >> check.txt' INT
: > check.txt
dotnet run --no-build --file release-tools/diag/Watch.cs -- check.txt stop.txt plain > watch.txt 2>&1 & watch=$!
status=0
say() { echo "[$(date -u +%T)] $*" >> check.txt; }
until_age() { say "Idle until $1 s after the start of this step"; while [ $SECONDS -lt "$1" ]; do sleep 5; done; }
install() {
  dotnet run --file release-tools/scripts/InstallUi.cs -- "$RID" "$VERSION" "older-installers/ReactiveDB.UI-0.0.0-alpha.1-$RID.msi" \
    "signed-installers/ReactiveDB.UI-$VERSION-$RID.msi" "signed-ui/ReactiveDB.UI-$VERSION-$RID.zip" >> check.txt 2>&1 || status=$?
}
scan() { say Scan; dotnet run --file release-tools/scripts/ScanRelease.cs -- "signed-installers/ReactiveDB.UI-$VERSION-$RID.msi" > scan.txt 2>&1 || status=$?; say "Scan ended with $status"; tail -4 scan.txt >> check.txt; }
say Compile
dotnet build release-tools/scripts/InstallUi.cs > build.txt 2>&1 || { status=$?; tail -20 build.txt >> check.txt; }
case "$VARIANT" in
  scan-install) scan; install ;;
  scan-idle) scan; until_age 330 ;;
  exclusions-only) say "Remove the exclusions as the scan does, scan nothing"
    powershell -NoProfile -Command 'foreach ($p in (Get-MpPreference).ExclusionPath) { Remove-MpPreference -ExclusionPath $p }; Set-MpPreference -MAPSReporting Advanced -SubmitSamplesConsent NeverSend -CloudBlockLevel Default -DisableArchiveScanning $false -DisableBlockAtFirstSeen $false -DisableIOAVProtection $false; $s = Get-MpComputerStatus; "Real-time $($s.RealTimeProtectionEnabled), intelligence $($s.AntivirusSignatureVersion)"' >> check.txt 2>&1
    until_age 400 ;;
  idle) until_age 460 ;;
  install-late) until_age 300; install ;;
esac
echo "$status" > stop.tmp && mv stop.tmp stop.txt
wait "$watch"
cat watch.txt
exit "$status"

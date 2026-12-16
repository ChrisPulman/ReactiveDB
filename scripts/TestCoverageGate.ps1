# Confirm rejection even when summary percentages round up.
$ErrorActionPreference = 'Stop'
$verifier = Join-Path $PSScriptRoot 'VerifyCoverage.ps1'
$path = Join-Path ([IO.Path]::GetTempPath()) ([IO.Path]::GetRandomFileName())
$valid = @"
<coverage><packages><package name="ReactiveDB" line-rate="1" branch-rate="1">
<classes><class><lines>
<line number="1" hits="1" branch="false" />
<line number="2" hits="1" branch="true" condition-coverage="100% (2/2)">
<conditions><condition number="0" type="jump" coverage="100%" /></conditions>
</line></lines></class></classes>
</package></packages></coverage>
"@
$cases = [ordered]@{
    missing = $null
    empty = ''
    malformed = '<coverage>'
    wrongProject = $valid.Replace('ReactiveDB', 'AnotherLibrary')
    missingLines = $valid.Replace('lines>', 'unmeasured>')
    uncovered = $valid.Replace('hits="1"', 'hits="0"')
    noBranches = $valid.Replace('branch="true"', 'branch="false"')
    noDenominator = $valid.Replace('(2/2)', '(0/0)')
    rounded = $valid.Replace('(2/2)', '(99999/100000)')
    incomplete = $valid.Replace('coverage="100%"', 'coverage="50%"')
    missingDetails = $valid.Replace('conditions>', 'unknown>')
}
try {
    foreach ($case in $cases.GetEnumerator()) {
        if ($null -ne $case.Value) { [IO.File]::WriteAllText($path, $case.Value) }
        try {
            & $verifier -ReportPath $path
        } catch {
            continue
        }
        throw "Unexpected acceptance of coverage case $($case.Key)."
    }
    [IO.File]::WriteAllText($path, $valid)
    & $verifier -ReportPath $path
} finally {
    [IO.File]::Delete($path)
}

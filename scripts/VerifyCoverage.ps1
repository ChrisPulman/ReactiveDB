param(
    [Parameter(Mandatory)]
    [string] $ReportPath,
    [string] $ProjectName = 'ReactiveDB'
)

$ErrorActionPreference = 'Stop'
if (!(Test-Path -LiteralPath $ReportPath -PathType Leaf)) { throw 'Coverage report is missing.' }
[xml] $report = Get-Content -LiteralPath $ReportPath -Raw
$projects = @($report.SelectNodes('/coverage/packages/package') | Where-Object { $_.name -ceq $ProjectName })
if ($projects.Count -ne 1) { throw 'Expected exactly one matching coverage project.' }
# Class lines are authoritative. Method lines repeat the same instrumentation.
$lines = @($projects[0].SelectNodes('classes/class/lines/line'))
if ($lines.Count -eq 0) { throw 'Coverage project contains no instrumented lines.' }
$branches = 0L
foreach ($line in $lines) {
    $hits = 0L
    if (![long]::TryParse($line.hits, [ref] $hits) -or $hits -le 0) { throw "Uncovered or invalid line $($line.number)." }
    if ($line.branch -ieq 'true') {
        $coverage = [regex]::Match($line.'condition-coverage', '^100(?:\.0+)?% \((\d+)/(\d+)\)$')
        if (!$coverage.Success) { throw "Missing or partial branch counts on line $($line.number)." }
        $covered = [long] $coverage.Groups[1].Value
        $total = [long] $coverage.Groups[2].Value
        if ($total -le 0 -or $covered -ne $total) { throw "Incomplete branches on line $($line.number)." }
        $conditions = @($line.SelectNodes('conditions/condition'))
        if ($conditions.Count -eq 0) { throw 'Branch detail is missing.' }
        foreach ($condition in $conditions) {
            if ($condition.coverage -notmatch '^100(?:\.0+)?%$') { throw 'A branch condition is incomplete.' }
        }
        $branches += $total
    } elseif ($line.branch -ine 'false') {
        throw 'Line branch metadata is missing.'
    }
}
if ($branches -le 0) { throw 'Coverage project contains no instrumented branches.' }
Write-Output "$ProjectName verified $($lines.Count) covered lines and $branches covered branches."

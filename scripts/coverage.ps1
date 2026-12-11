<#
.SYNOPSIS
  How much of the outcome simulator its tests run (decision #151): the total, and the least-covered files, to find rules no test
  exercises yet.

.DESCRIPTION
  Runs the simulator tests with coverage (coverlet) over the simulator's own assembly (tests/SpireQoL.Simulator) and reads the report.
  Lines a test never runs are where a broken rule wouldn't fail anything. The report stays in dist/coverage (not committed). Left out of
  the count: the generated files (*.g.cs) and Sim/HandModelled.cs, which only the catalog tests read, and the empty bodies of virtual
  members (a base class's answer for a model that doesn't override the hook: Sim/Models/SimModel.cs's hooks), found in the source by
  EmptyVirtualLines below. Those hold no rule to test, and with them counted the file's figure said nothing about its own code.

.EXAMPLE
  ./scripts/coverage.ps1
  ./scripts/coverage.ps1 -Top 40
#>
param(
    [int]$Top = 25
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root 'dist/coverage'
if (Test-Path $out) { Remove-Item -Recurse -Force $out }

# The performance tests measure the simulator's work and time, which instrumentation inflates: they run in ./scripts/check.ps1.
$ErrorActionPreference = 'Continue'
$null = dotnet test (Join-Path $root 'tests/SpireQoL.Sim.Tests') --collect:"XPlat Code Coverage" --results-directory $out --filter 'FullyQualifiedName!~SimPerformanceTests' -nologo -v quiet 2>&1
$ErrorActionPreference = 'Stop'
if ($LASTEXITCODE -ne 0) { Write-Host 'The simulator tests failed; fix them first (./scripts/check.ps1).' -ForegroundColor Red; exit 1 }

$report = Get-ChildItem $out -Recurse -Filter 'coverage.cobertura.xml' | Select-Object -First 1
if (-not $report) { Write-Host 'No coverage report was written.' -ForegroundColor Red; exit 1 }
[xml]$xml = Get-Content $report.FullName

# The lines of a source file's empty virtual bodies: a virtual member that does nothing but give back what it was given or a constant, the base
# answer of a hook no override changes. Each is one of
#   - a body on its declaration's line: `{ }`, or `=> X;` where X is a constant (0m, true, null, decimal.MaxValue, SimKeyword.None), a parameter or
#     a field (amount, damage.Target, _name), `One(state)` (the state as it was: no branch) or `Array.Empty<T>()`;
#   - a block of nothing but out parameters set to what was given and a return of a constant or a parameter (`modified = cost; return false;`).
# Each such line is left out of the count (the declaration, and a block's braces and statements). A body that calls anything else, tests
# anything or does anything with what it's given is counted: it's code a test should run.
function EmptyVirtualLines([string]$path) {
    $empty = @{}
    if (-not (Test-Path $path)) { return $empty }
    $lines = Get-Content $path
    $plain = '(One\(state\)|Array\.Empty<[\w.]+>\(\)|-?\d+(\.\d+)?m?|true|false|null|[A-Za-z_][\w]*(\.[A-Za-z_][\w]*)*)'
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if ($line -notmatch '^\s*(public|protected|internal)\b[^=;{]*\bvirtual\b') { continue }
        if ($line -match "=>\s*$plain\s*;\s*$" -or $line -match '\{\s*\}\s*$') { $empty[$i + 1] = $true; continue }
        if ($line -match '(=>|\{|;)\s*\S' -or $i + 1 -ge $lines.Count -or $lines[$i + 1] -notmatch '^\s*\{\s*$') { continue }
        # A block: every statement an out parameter set to a name, or a return of a constant or a name, up to its closing brace.
        $end = $i + 2
        $only = $true
        while ($end -lt $lines.Count -and $lines[$end] -notmatch '^\s*\}\s*$') {
            if ($lines[$end] -notmatch '^\s*([A-Za-z_]\w*\s*=\s*[A-Za-z_]\w*|return\s+[^;()]+)\s*;\s*$') { $only = $false; break }
            $end++
        }
        if (-not $only -or $end -ge $lines.Count) { continue }
        for ($at = $i; $at -le $end; $at++) { $empty[$at + 1] = $true }
    }
    return $empty
}

# Lines per file, across the classes in it (partial classes, nested types, compiler-made ones).
$files = @{}
foreach ($class in $xml.coverage.packages.package.classes.class) {
    $file = $class.filename
    if ($file -like "*.g.cs") { continue } # generated (the game's names): nothing to test
    # The list of game rules the simulator keeps by hand (decision #209): data only the catalog tests read (HandModelledTests checks it against both
    # branches' code), never run by a simulator test, so it would count as never run here by design.
    if ($file -match '(^|[\\/])Sim[\\/]HandModelled\.cs$') { continue }
    if (-not $files.ContainsKey($file)) {
        $source = if ([IO.Path]::IsPathRooted($file)) { $file } else { Join-Path ($xml.coverage.sources.source | Select-Object -First 1) $file }
        $files[$file] = @{ Lines = @{}; Empty = (EmptyVirtualLines $source); LeftOut = @{} }
    }
    foreach ($line in $class.lines.line) {
        $number = [int]$line.number
        if ($files[$file].Empty.ContainsKey($number)) { $files[$file].LeftOut[$number] = $true; continue }
        $hit = [int]$line.hits -gt 0
        $files[$file].Lines[$number] = ($files[$file].Lines[$number] -or $hit)
    }
}

$rows = foreach ($file in $files.Keys) {
    $lines = $files[$file].Lines.Values
    $covered = ($lines | Where-Object { $_ }).Count
    [pscustomobject]@{
        File    = ($file -replace '.*[\\/]mods[\\/]SpireQoL[\\/]', '')
        Lines   = $lines.Count
        Missed  = $lines.Count - $covered
        Covered = if ($lines.Count -gt 0) { [math]::Round(100.0 * $covered / $lines.Count, 1) } else { 100 }
    }
}

$total = ($rows | Measure-Object -Property Lines -Sum).Sum
$missed = ($rows | Measure-Object -Property Missed -Sum).Sum
$leftOut = ($files.Values | ForEach-Object { $_.LeftOut.Count } | Measure-Object -Sum).Sum
Write-Host ("Simulator: {0:N1}% of {1} lines run by a test ({2} never; {3} lines of empty virtual bodies left out)." -f (100.0 * ($total - $missed) / [math]::Max(1, $total)), $total, $missed, $leftOut) -ForegroundColor Cyan
Write-Host "Most lines never run, by file:"
$rows | Where-Object { $_.Missed -gt 0 } | Sort-Object -Property Missed -Descending | Select-Object -First $Top |
    Format-Table -AutoSize File, Missed, Lines, @{ Label = 'Covered %'; Expression = { $_.Covered } } | Out-Host
# The empty virtual lines left out, by file: found from the source's text, so a reformat that stops them matching shows here as a drop (and as
# lines never run in the table above), not as a quiet change in the figure.
Write-Host "Empty virtual lines left out, by file:"
$files.Keys | Where-Object { $files[$_].LeftOut.Count -gt 0 } | ForEach-Object {
    [pscustomobject]@{ File = ($_ -replace '.*[\\/]mods[\\/]SpireQoL[\\/]', ''); LeftOut = $files[$_].LeftOut.Count }
} | Sort-Object -Property LeftOut -Descending | Format-Table -AutoSize File, @{ Label = 'Left out'; Expression = { $_.LeftOut } } | Out-Host
Write-Host "Report: $($report.FullName)"

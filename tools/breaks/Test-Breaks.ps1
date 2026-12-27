<#
.SYNOPSIS
Shows that each test named in breaks.json fails when the product code is broken the way its entry says.

.DESCRIPTION
For each entry of breaks.json: replaces the text "old" by "new" in "file", builds "project", runs the tests named in
"expects", and puts the file back. An entry passes when every test it expects fails; a test
that passed or did not run is printed as NO FAIL. Before any break, the same tests
are run on the code as it is and must pass. The exit code is 0 when every entry passes.

Run it on a clean working tree, in PowerShell 7, from the root of the repository:

    ./tools/breaks/Test-Breaks.ps1
    ./tools/breaks/Test-Breaks.ps1 -Name 'zip delivered again', 'reply not flushed'

.PARAMETER Name
The entries to run, by their "name". Every entry when left out.

.PARAMETER Priority
The priority dotnet runs at, so a desk in use stays usable. Pass Normal where nobody is waiting on the machine.
#>
param(
    [string[]] $Name = @(),
    [System.Diagnostics.ProcessPriorityClass] $Priority = 'Idle'
)

$ErrorActionPreference = 'Stop'

$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$breaks = Get-Content -Raw (Join-Path $PSScriptRoot 'breaks.json') | ConvertFrom-Json
if ($Name.Count -gt 0) {
    $unknown = $Name | Where-Object { $_ -notin $breaks.name }
    if ($unknown) { throw "No entry is named: $($unknown -join ', ')" }
    $breaks = $breaks | Where-Object { $_.name -in $Name }
}
if (@($breaks).Count -eq 0) { throw 'breaks.json holds no entry.' }

function Invoke-Dotnet([string] $Arguments) {
    $info = [System.Diagnostics.ProcessStartInfo]::new('dotnet', $Arguments)
    $info.WorkingDirectory = $root
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.UseShellExecute = $false
    $info.Environment['MSBUILDNODECOUNT'] = '2'
    $process = [System.Diagnostics.Process]::Start($info)
    $process.PriorityClass = $Priority
    $out = $process.StandardOutput.ReadToEndAsync()
    $err = $process.StandardError.ReadToEndAsync()
    $process.WaitForExit()
    [pscustomobject]@{ ExitCode = $process.ExitCode; Text = $out.Result + $err.Result }
}

# The tests of $Tests that failed; $null when the project did not build. A test is named by its method, so two test
# classes of one project must not hold a method of the same name.
function Get-FailedTests([string] $Project, [string[]] $Tests) {
    if ((Invoke-Dotnet "build $Project -m:2 --nologo -v:q").ExitCode -ne 0) { return $null }
    $filter = ($Tests | ForEach-Object { "FullyQualifiedName~.$_" }) -join '|'
    $run = Invoke-Dotnet "test $Project --no-build --nologo --filter `"$filter`""
    $failed = $run.Text -split "`n" | Where-Object { $_ -match '\[FAIL\]' }
    $named = @($Tests | Where-Object { $test = $_; $failed | Where-Object { $_ -match "\.$([regex]::Escape($test))[\s(]" } })
    if ($named.Count -eq 0 -and $run.ExitCode -ne 0) { throw "dotnet test of $Project ended with $($run.ExitCode) and no failed test:`n$($run.Text)" }
    , $named
}

$bad = 0
foreach ($group in $breaks | Group-Object project) {
    $tests = @($group.Group.expects | Sort-Object -Unique)
    $failed = Get-FailedTests $group.Name $tests
    if ($null -eq $failed -or $failed.Count -gt 0) {
        "UNBROKEN $($group.Name): does not build, or fails already: $($failed -join ', ')"
        exit 2
    }
    "UNBROKEN $($group.Name): $($tests.Count) tests pass"
}

foreach ($break in $breaks) {
    $path = Join-Path $root $break.file
    $bytes = [System.IO.File]::ReadAllBytes($path)
    $text = [System.IO.File]::ReadAllText($path)
    if (($text.Length - $text.Replace($break.old, '').Length) -ne $break.old.Length) {
        "STALE    $($break.name): the text to replace is not in $($break.file) exactly once"
        $bad++
        continue
    }
    try {
        [System.IO.File]::WriteAllText($path, $text.Replace($break.old, $break.new))
        $failed = Get-FailedTests $break.project @($break.expects)
    }
    finally {
        [System.IO.File]::WriteAllBytes($path, $bytes)
    }
    if ($null -eq $failed) {
        "NO BUILD $($break.name): $($break.file) does not build with the break"
        $bad++
        continue
    }
    foreach ($test in $break.expects) {
        if ($test -in $failed) { "FAILS    $($break.name) ($($break.file)) -> $test" }
        else { "NO FAIL  $($break.name) ($($break.file)) -> $test"; $bad++ }
    }
}
"$($breaks.Count) breaks, $bad not caught"
exit [int]($bad -gt 0)

# The changelog (CHANGELOG.md), as src/Odyle.Core/Changelog.cs reads it, for the checks and the
# release workflow:
#
#   ./scripts/changelog.ps1 check -Version <x.y.z>   the version's section is there, lists something
#                                                    and uses only New, Changed and Fixed
#   ./scripts/changelog.ps1 notes -Version <x.y.z>   prints that section as release notes, between the
#                                                    markers the dashboard reads them back from
#   ./scripts/changelog.ps1 release -Version <x.y.z> rewrites CHANGELOG.md for a build of the version:
#                                                    every section never released on its own (no tag)
#                                                    joins the release it went out with, so one release
#                                                    lists everything since the one before it. Only the
#                                                    build's copy: the rewritten file is not committed
param([Parameter(Mandatory)][ValidateSet('check', 'notes', 'release')][string]$Mode, [Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'
function Fail([string]$message) { Write-Host "::error::$message"; exit 1 }
$path = Join-Path (Split-Path $PSScriptRoot -Parent) 'CHANGELOG.md'
$lines = (Get-Content -Raw -Encoding utf8 $path) -split "`r?`n"
# A section's entries by group, continued lines joined.
function Read-Groups([string[]]$section) {
    $groups = [ordered]@{}; $group = $null
    foreach ($line in $section) {
        if ($line -match '^### (.+)$') { $group = $Matches[1].Trim(); if (!$groups.Contains($group)) { $groups[$group] = [System.Collections.Generic.List[string]]::new() }; continue }
        if ($group -and $line -match '^- (.+)$') { $groups[$group].Add($Matches[1].Trim()); continue }
        if ($group -and $groups[$group].Count -and $line -match '^\s+\S') { $groups[$group][$groups[$group].Count - 1] += ' ' + $line.Trim() }
    }
    $groups
}
# The changelog with each section that is neither released nor this version folded into the nearest
# newer one that is. Entries come newest first in New, Changed and Fixed, each once; every other
# section keeps its text.
function Join-Unreleased {
    # The versions released so far, from the tags; v0.6.0.18 is a release of 0.6.0.
    $released = @(git -C (Split-Path $PSScriptRoot -Parent) tag --list 'v*' | ForEach-Object { if ($_ -match '^v(\d+\.\d+\.\d+)(\.\d+)?$') { $Matches[1] } })
    if ($LASTEXITCODE) { Fail 'The release tags could not be read.' }
    $intro = [System.Collections.Generic.List[string]]::new(); $releases = [System.Collections.Generic.List[object]]::new(); $section = $null
    foreach ($line in $lines) {
        if ($line -match '^## (\d+\.\d+\.\d+)(?:\s*·\s*\d{4}-\d{2}-\d{2})?\s*$') {
            $section = [System.Collections.Generic.List[string]]::new()
            if ($releases.Count -eq 0 -or $Matches[1] -eq $Version -or $released -contains $Matches[1]) { $releases.Add([System.Collections.Generic.List[object]]::new()) }
            $releases[$releases.Count - 1].Add($section)
        }
        if ($null -eq $section) { $intro.Add($line) } else { $section.Add($line) }
    }
    $out = [System.Collections.Generic.List[string]]::new($intro)
    foreach ($sections in $releases) {
        if ($sections.Count -eq 1) { $out.AddRange([string[]]$sections[0]); continue }
        $out.Add($sections[0][0]); $out.Add('')
        $read = @($sections | ForEach-Object { Read-Groups $_ })
        foreach ($title in 'New', 'Changed', 'Fixed') {
            $items = [System.Collections.Generic.List[string]]::new()
            foreach ($groups in $read) { if ($groups.Contains($title)) { foreach ($item in $groups[$title]) { if (!$items.Contains($item)) { $items.Add($item) } } } }
            if ($items.Count) { $out.Add("### $title"); foreach ($item in $items) { $out.Add("- $item") }; $out.Add('') }
        }
    }
    , $out.ToArray()
}
if ($Mode -eq 'release') { $lines = Join-Unreleased }
$found = $false; $inside = $false; $section = [System.Collections.Generic.List[string]]::new()
foreach ($line in $lines) {
    if ($line -match '^## (\d+\.\d+\.\d+)(?:\s*·\s*\d{4}-\d{2}-\d{2})?\s*$') { if ($inside) { break }; $inside = $Matches[1] -eq $Version; $found = $found -or $inside; continue }
    if ($inside) { $section.Add($line) }
}
$groups = Read-Groups $section
$listed = @($groups.Keys | Where-Object { $groups[$_].Count -gt 0 })
if (!$found) { Fail "CHANGELOG.md has no section for $Version. Add ""## $Version · <date>"" with what changed, for players (AGENTS.md, Versioning)." }
if ($listed.Count -eq 0) { Fail "CHANGELOG.md's section for $Version lists nothing. Add ""### New"", ""### Changed"" or ""### Fixed"" with ""- "" entries." }
$odd = $listed | Where-Object { $_ -notin @('New', 'Changed', 'Fixed') } | Select-Object -First 1
if ($odd) { Fail "CHANGELOG.md's section for $Version has a group ""$odd""; use New, Changed or Fixed." }
if ($Mode -eq 'check') { Write-Host "CHANGELOG.md describes $Version."; exit 0 }
$notes = @('<!-- changes -->') + @($listed | ForEach-Object { "### $_"; $groups[$_] | ForEach-Object { "- $_" }; '' }) + @('<!-- /changes -->')
if ($Mode -eq 'release') { [System.IO.File]::WriteAllText($path, ($lines -join "`n")); Write-Host "CHANGELOG.md for the build of ${Version}:"; Write-Host ($notes -join "`n"); exit 0 }
$notes -join "`n"

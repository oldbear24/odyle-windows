# The release scripts (scripts/version.ps1, scripts/changelog.ps1) as the workflows run them, in a
# small git repository of their own: several merged versions go out as one release (#136).
#   ./tests/release-scripts.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$dir = Join-Path ([System.IO.Path]::GetTempPath()) ('odyle-release-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory "$dir/scripts", "$dir/src/Odyle.Reader", "$dir/docs" | Out-Null
Copy-Item "$root/scripts/version.ps1", "$root/scripts/changelog.ps1" "$dir/scripts"
$output = $env:GITHUB_OUTPUT
function Check([bool]$ok, [string]$what) { if (!$ok) { throw "Release scripts: $what" } }
function Same([string]$got, [string]$want, [string]$what) { if ($got -cne $want) { throw "Release scripts: $what`n--- got`n$got`n--- want`n$want" } }
function Invoke-Script([string]$file, [string[]]$arguments) {
    $text = (& (Get-Process -Id $PID).Path -NoProfile -File "scripts/$file" @arguments 2>&1 | Out-String) -replace "`r`n", "`n"
    @{ Status = $LASTEXITCODE; Out = $text }
}
function Invoke-Git { git -c user.name=t -c user.email=t@example.test -c commit.gpgsign=false -c core.autocrlf=false @args; if ($LASTEXITCODE) { throw "git $args failed" } }
function Save([string]$version, [string]$code, [string]$changelog) {
    Set-Content 'src/Odyle.Reader/Odyle.Reader.csproj' "<Project><PropertyGroup><Version>$version</Version></PropertyGroup></Project>"
    Set-Content 'src/Odyle.Reader/App.cs' $code
    [System.IO.File]::WriteAllText("$dir/CHANGELOG.md", "# Changelog`n`nIntro.`n`n$changelog")
    Invoke-Git add -A; Invoke-Git commit -q -m change
}
# What the release workflow builds from: the rewritten changelog and the notes, put back after.
function Build([string]$version) {
    $done = Invoke-Script 'changelog.ps1' 'release', '-Version', $version
    Check ($done.Status -eq 0) "changelog.ps1 release: $($done.Out)"
    $built = @{ Text = [System.IO.File]::ReadAllText("$dir/CHANGELOG.md"); Notes = (Invoke-Script 'changelog.ps1' 'notes', '-Version', $version).Out }
    Invoke-Git checkout -q '--' CHANGELOG.md
    $built
}
Push-Location $dir
try {
    $env:GITHUB_OUTPUT = $null
    Invoke-Git init -q -b main
    $old = "## 1.5.2 · 2026-12-17`n`n### Changed`n- Released before`n"
    $fix = "## 1.5.3 · 2026-12-22`n`n### Fixed`n- A fix`n  over two lines`n- The same words`n`n"
    $next = "## 1.5.4 · 2026-12-23`n`n### Fixed`n- Another **fix**`n- The same words`n`n### New`n- A ``feature```n`n"
    Save '1.5.2' 'a' $old; Invoke-Git tag v1.5.2
    Check ((Invoke-Script 'version.ps1' 'release').Out.Contains("version=1.5.2`nrelease=false")) 'nothing new releases nothing'
    Check ((Invoke-Script 'version.ps1' 'preview').Out.Contains("version=1.5.2`nrelease=false")) 'a build of the released version works'
    # Shipped code without a bump: a release is refused, a build says why it could not be one.
    Save '1.5.2' 'b' $old
    $refused = Invoke-Script 'version.ps1' 'release'; $preview = Invoke-Script 'version.ps1' 'preview'
    Check ($refused.Status -eq 1 -and $refused.Out.Contains('v1.5.2 is already released')) "a version is released once: $($refused.Out)"
    Check ($preview.Status -eq 0 -and $preview.Out.Contains('::warning::This build cannot be published') -and $preview.Out.Contains('release=false')) "a build that cannot be published still builds: $($preview.Out)"
    # Two versions and a change to the documentation, merged one after another.
    Save '1.5.3' 'c' ($fix + $old); $merged = Invoke-Git rev-parse HEAD
    Set-Content 'docs/a.md' 'x'; Invoke-Git add -A; Invoke-Git commit -q -m docs
    Save '1.5.3' 'd' ($fix + $old)
    Check ((Invoke-Script 'version.ps1' 'check', '-Base', $merged).Status -eq 1) 'a change needs its own version while the one on main is not released'
    Save '1.5.4' 'e' ($next + $fix + $old)
    Check ((Invoke-Script 'version.ps1' 'check', '-Base', $merged).Status -eq 0) 'a described bump passes'
    $notes = "### New`n- A ``feature```n`n### Fixed`n- Another **fix**`n- The same words`n- A fix over two lines`n`n"
    # A build that publishes nothing, or a run that fails, leaves the next one the same.
    foreach ($i in 1, 2) {
        $built = Build '1.5.4'
        Same $built.Text "# Changelog`n`nIntro.`n`n## 1.5.4 · 2026-12-23`n`n$notes$old" 'one section since the latest release'
        Same $built.Notes "<!-- changes -->`n$notes<!-- /changes -->`n" 'the same entries in the notes'
        Check ((Invoke-Script 'version.ps1' 'release').Out.Contains("version=1.5.4`nrelease=true")) 'the merged versions can be released'
    }
    # Released: a repeat releases nothing, and the next release starts after it.
    Invoke-Git tag v1.5.4
    Check ((Invoke-Script 'version.ps1' 'release').Out.Contains('release=false')) 'a repeat releases nothing'
    $later = "## 1.5.5 · 2026-12-24`n`n### Changed`n- Later`n`n"
    Save '1.5.5' 'f' ($later + $next + $fix + $old)
    $after = Build '1.5.5'
    Same $after.Notes "<!-- changes -->`n### Changed`n- Later`n`n<!-- /changes -->`n" 'the next release starts after the last one'
    Same $after.Text "# Changelog`n`nIntro.`n`n$later## 1.5.4 · 2026-12-23`n`n$notes$old" 'earlier releases stay as they were released'
}
finally { $env:GITHUB_OUTPUT = $output; Pop-Location; Remove-Item -Recurse -Force $dir }
Write-Host 'Release scripts: several versions in one release, repeats, builds without publishing and the next release passed.'

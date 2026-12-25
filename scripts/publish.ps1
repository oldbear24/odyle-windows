param([ValidateSet('win-x64','win-arm64')][string]$Runtime = 'win-x64', [switch]$SelfContained, [switch]$Installer, [string]$Version)
$ErrorActionPreference = 'Stop'
$odyleRoot = Split-Path $PSScriptRoot -Parent
if ($Installer -and !$SelfContained) { throw '-Installer packages the self-contained build: use it with -SelfContained.' }
$packageKind = if ($SelfContained) { 'self-contained' } else { 'small' }
# A fresh staging folder prevents stale runtime files from inflating a package.
$output = Join-Path $odyleRoot ('artifacts/staging/' + $packageKind + '-' + $Runtime + '-' + [guid]::NewGuid().ToString('N'))
# The flag forms: some .NET 10 SDKs read "--self-contained false" as the bare flag and bundle the runtime anyway.
$runtimeKind = if ($SelfContained) { '--self-contained' } else { '--no-self-contained' }
# Release builds stamp their version into the executable and the archive name, and are marked as
# releases (OdyleRelease), which update themselves.
$versionArgs = @(); if ($Version) { $versionArgs += "-p:Version=$Version"; $versionArgs += '-p:OdyleRelease=true' }
dotnet publish (Join-Path $odyleRoot 'src/Odyle.Reader/Odyle.Reader.csproj') -c Release -r $Runtime $runtimeKind -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false @versionArgs -o $output
if ($LASTEXITCODE -ne 0) { throw 'Windows publish failed.' }
Copy-Item -LiteralPath (Join-Path $odyleRoot 'THIRD-PARTY.md') -Destination $output
# A release package must update itself: the built Odyle says what it is (--build-info). Only x64
# builds run on the build machine; arm64 ones are built from the same flags.
if ($Version -and $Runtime -eq 'win-x64' -and [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture -eq 'X64') {
  $info = Join-Path ([System.IO.Path]::GetTempPath()) ('odyle-build-' + [guid]::NewGuid().ToString('N') + '.json')
  $probe = Start-Process -FilePath (Join-Path $output 'Odyle.exe') -ArgumentList @('--build-info', "`"$info`"") -Wait -PassThru
  if (!(Test-Path -LiteralPath $info)) { throw "The built Odyle did not say what it is (exit code $($probe.ExitCode))." }
  $built = Get-Content -LiteralPath $info -Raw | ConvertFrom-Json; Remove-Item -LiteralPath $info
  if (-not $built.release -or $built.version -ne $Version -or [bool]$built.selfContained -ne [bool]$SelfContained) { throw "This package would not update itself: $($built | ConvertTo-Json -Compress)" }
  Write-Output "Odyle $($built.version) ($packageKind $Runtime) is a release build that updates itself."
}
$suffix = if ($SelfContained) { '-self-contained' } else { '' }
$prefix = if ($Version) { "odyle-$Version" } else { 'odyle' }
$artifacts = Join-Path $odyleRoot 'artifacts'
# Every file the release attaches gets a .sha256 beside it: "<hash>  <file name>".
function Write-Checksum([string]$Path) {
  $hash = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
  Set-Content -LiteralPath "$Path.sha256" -Value "$hash  $(Split-Path $Path -Leaf)"
  Write-Output ("Created {0} ({1:N2} MB)" -f $Path, ((Get-Item -LiteralPath $Path).Length / 1MB))
}
$archive = Join-Path $artifacts "$prefix-$Runtime$suffix.zip"
Compress-Archive -Path (Join-Path $output '*') -DestinationPath $archive -Force
Write-Checksum $archive
if (!$SelfContained) { Write-Output 'Small package requires Microsoft .NET 10 Desktop Runtime. Use -SelfContained to bundle it.' }
if ($Installer) {
  # Inno Setup compiles installer/odyle.iss, and its own setup program is part of every installer, so
  # releases use one known version: raise it here, to one Chocolatey has. On a build machine without
  # Inno Setup, Chocolatey installs it.
  $innoVersion = '6.7.1'
  function Find-Iscc {
    # The folders of version 6 first: the path may lead to a newer major version installed beside it.
    foreach ($candidate in @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe")) { if (Test-Path -LiteralPath $candidate) { return $candidate } }
    $command = Get-Command iscc -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }
    return $null
  }
  # ISCC.exe carries no version in its file properties; the compiler names it before it refuses the empty script.
  function Get-IsccVersion([string]$Path) {
    $ErrorActionPreference = 'Continue'
    foreach ($line in @(& $Path '/O-' 'NUL' 2>$null)) { if ($line -match '^Compiler engine version: Inno Setup (\S+)') { return $Matches[1] } }
    return '(unknown version)'
  }
  $iscc = Find-Iscc
  # GitHub's Windows image brings an Inno Setup of its own choice: another version is replaced there.
  if (!$iscc -or ($env:CI -and (Get-IsccVersion $iscc) -ne $innoVersion)) {
    if (!(Get-Command choco -ErrorAction SilentlyContinue)) { throw "Inno Setup $innoVersion (iscc) is missing. Install it from https://jrsoftware.org/isinfo.php." }
    choco install innosetup "--version=$innoVersion" --allow-downgrade -y --no-progress
    if ($LASTEXITCODE -ne 0) { throw "Installing Inno Setup $innoVersion failed." }
    $iscc = Find-Iscc
    if (!$iscc) { throw 'Inno Setup was installed, but ISCC.exe was not found.' }
  }
  $installedInno = Get-IsccVersion $iscc
  if ($installedInno -ne $innoVersion) {
    if ($env:CI) { throw "Inno Setup $innoVersion must build the installer, but $iscc is $installedInno." }
    Write-Output "Notice: releases are built with Inno Setup $innoVersion; this installer is built with $installedInno."
  }
  $appVersion = if ($Version) { $Version } else { (Select-Xml -Path (Join-Path $odyleRoot 'src/Odyle.Reader/Odyle.Reader.csproj') -XPath '/Project/PropertyGroup/Version' | Select-Object -First 1).Node.InnerText }
  # One installer per CPU architecture: odyle-<version>-win-x64-setup.exe and odyle-<version>-win-arm64-setup.exe.
  # An ARM64 install runs the ARM64 build, which then updates itself with the ARM64 package (Updater.Runtime).
  $setupName = "$prefix-$Runtime-setup"
  & $iscc /Qp "/DAppVersion=$appVersion" "/DRuntime=$Runtime" "/DPublishDir=$([System.IO.Path]::GetFullPath($output))" "/DOutputDir=$([System.IO.Path]::GetFullPath($artifacts))" "/DOutputName=$setupName" (Join-Path $odyleRoot 'installer/odyle.iss')
  if ($LASTEXITCODE -ne 0) { throw 'Building the installer failed.' }
  Write-Checksum (Join-Path $artifacts "$setupName.exe")
}

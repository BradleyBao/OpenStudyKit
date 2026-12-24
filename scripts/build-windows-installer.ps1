#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('Studio', 'Participant')]
    [string] $Project,

    [Parameter(Mandatory)]
    [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?$')]
    [string] $Version,

    [Parameter(Mandatory)]
    [string] $PublishDirectory,

    [string] $OutputDirectory = 'artifacts',

    [string] $CompilerPath
)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'The installer must be built on Windows.' }

$Project = if ($Project -eq 'Studio') { 'Studio' } else { 'Participant' }

if (-not $CompilerPath) {
    $CompilerPath = (Get-Command ISCC.exe -CommandType Application -ErrorAction SilentlyContinue).Source
}
if (-not $CompilerPath) {
    $CompilerPath = @(
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    ) | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
}
if (-not $CompilerPath -or -not (Test-Path -LiteralPath $CompilerPath -PathType Leaf)) {
    throw 'Install Inno Setup 6.3 or newer, or pass the path to ISCC.exe with -CompilerPath.'
}

$publishPath = (Resolve-Path -LiteralPath $PublishDirectory).ProviderPath
foreach ($file in "$Project.exe", "$Project.dll", 'coreclr.dll') {
    if (-not (Test-Path -LiteralPath (Join-Path $publishPath $file) -PathType Leaf)) {
        throw "Publish $Project for win-x64 with --self-contained first; $file is missing from $publishPath."
    }
}

$outputPath = (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
$definition = Join-Path $PSScriptRoot 'windows-installer.iss'
& (Resolve-Path -LiteralPath $CompilerPath).ProviderPath "/DAppProject=$Project" "/DAppVersion=$Version" "/DPublishDir=$publishPath" "/O$outputPath" $definition
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed with exit code $LASTEXITCODE." }

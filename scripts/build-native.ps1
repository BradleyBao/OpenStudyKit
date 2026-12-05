[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) {
    throw 'This script builds the Windows x64 collectors DLL and must run on Windows.'
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repoRoot 'Collectors.Native/Collectors.Native.csproj'
$output = Join-Path $repoRoot 'artifacts/native/win-x64'
$programFilesX86 = [Environment]::GetFolderPath('ProgramFilesX86')

Push-Location $repoRoot
$previousLib = $env:LIB
try {
    $dotnet = Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue
    if (-not $dotnet) {
        throw 'Install the x64 .NET 10 SDK. See https://dotnet.microsoft.com/download/dotnet/10.0'
    }

    $sdkVersion = & $dotnet.Source --version
    if ($LASTEXITCODE -ne 0 -or "$sdkVersion" -notmatch '^(\d+)\.' -or [int]$Matches[1] -lt 10) {
        throw 'The repository must resolve to .NET SDK 10 or later. Check dotnet --list-sdks and any global.json.'
    }

    $vswhere = Join-Path $programFilesX86 'Microsoft Visual Studio/Installer/vswhere.exe'
    if (-not (Test-Path -LiteralPath $vswhere -PathType Leaf)) {
        throw 'Install Visual Studio or Build Tools with Desktop development with C++ and the Windows SDK.'
    }

    $linkers = & $vswhere -products '*' -prerelease -find 'VC\Tools\MSVC\**\bin\Hostx64\x64\link.exe'
    $linker = $null
    foreach ($candidate in $linkers) {
        $toolset = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $candidate)))
        foreach ($relativeLib in @('lib/x64', 'lib/onecore/x64')) {
            $candidateLib = Join-Path $toolset $relativeLib
            if ((Test-Path -LiteralPath $candidate -PathType Leaf) -and
                (Test-Path -LiteralPath (Join-Path $candidateLib 'libcmt.lib') -PathType Leaf)) {
                $linker = $candidate
                $msvcLib = $candidateLib
                break
            }
        }
        if ($linker) { break }
    }
    if (-not $linker) {
        throw 'MSVC x64 link.exe or libcmt.lib is missing. Install the MSVC x64 build tools in Visual Studio Installer.'
    }

    $kits = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots' -ErrorAction SilentlyContinue
    $kitsRoot = $kits.KitsRoot10
    if (-not $kitsRoot) { $kitsRoot = Join-Path $programFilesX86 'Windows Kits/10' }
    $windowsSdk = Get-ChildItem -LiteralPath (Join-Path $kitsRoot 'Lib') -Directory -ErrorAction SilentlyContinue |
        Where-Object {
            $_.Name -match '^\d+\.\d+\.\d+\.\d+$' -and
            (Test-Path -LiteralPath (Join-Path $_.FullName 'um/x64/kernel32.lib') -PathType Leaf) -and
            (Test-Path -LiteralPath (Join-Path $_.FullName 'ucrt/x64/ucrt.lib') -PathType Leaf)
        } |
        Sort-Object { [version]$_.Name } -Descending |
        Select-Object -First 1
    if (-not $windowsSdk) {
        throw 'Windows SDK x64 libraries are missing. Install a Windows 10 or 11 SDK in Visual Studio Installer.'
    }

    Write-Host ".NET SDK $sdkVersion"
    Write-Host "MSVC linker $linker"
    Write-Host "Windows SDK $($windowsSdk.Name)"
    $env:LIB = @($msvcLib, (Join-Path $windowsSdk.FullName 'um/x64'), (Join-Path $windowsSdk.FullName 'ucrt/x64')) -join ';'
    & $dotnet.Source publish $project -c Release -r win-x64 -o $output '-p:IlcUseEnvironmentalTools=true' "-p:CppLinker=$linker"
    if ($LASTEXITCODE -ne 0) { throw "Native publish failed with exit code $LASTEXITCODE." }

    $dll = Join-Path $output 'OpenStudyKitCollectors.dll'
    if (-not (Test-Path -LiteralPath $dll -PathType Leaf)) { throw "Publish did not produce $dll." }
    Write-Host "Built $dll"
}
finally {
    $env:LIB = $previousLib
    Pop-Location
}

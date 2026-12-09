#Requires -Version 7.0
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$architecture = [System.Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture.ToString().ToLowerInvariant()

if ($IsWindows -and $architecture -eq 'x64') {
    $rid = 'win-x64'
    $extension = 'dll'
}
elseif ($IsMacOS -and $architecture -in @('x64', 'arm64')) {
    $rid = "osx-$architecture"
    $extension = 'dylib'
}
elseif ($IsLinux -and $architecture -in @('x64', 'arm64')) {
    $rid = "linux-$architecture"
    $extension = 'so'
}
else {
    throw "Unsupported build host: $([System.Runtime.InteropServices.RuntimeInformation]::OSDescription) ($architecture)."
}

$dotnet = Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue
if (-not $dotnet) {
    throw 'Install the .NET 10 SDK and add dotnet to PATH.'
}

Push-Location $repoRoot
try {
    & $dotnet.Source build Studio/Studio.csproj -c Release
    if ($LASTEXITCODE -ne 0) { throw "Studio build failed with exit code $LASTEXITCODE." }

    $output = Join-Path $repoRoot "artifacts/native/$rid"
    if ($IsWindows) {
        & (Join-Path $PSScriptRoot 'build-native.ps1')
    }
    else {
        & $dotnet.Source publish Collectors.Native/Collectors.Native.csproj -c Release -r $rid -o $output
        if ($LASTEXITCODE -ne 0) { throw "Native publish failed with exit code $LASTEXITCODE." }
    }

    $libraryPath = Join-Path $output "OpenStudyKitCollectors.$extension"
    $library = [System.Runtime.InteropServices.NativeLibrary]::Load($libraryPath)
    try {
        foreach ($symbol in @('osk_supported_collectors', 'osk_create', 'osk_start', 'osk_stop', 'osk_destroy', 'osk_read')) {
            $null = [System.Runtime.InteropServices.NativeLibrary]::GetExport($library, $symbol)
        }
    }
    finally {
        [System.Runtime.InteropServices.NativeLibrary]::Free($library)
    }
    Write-Host "Verified Studio build and native library exports for $rid ($libraryPath)."
}
finally {
    Pop-Location
}

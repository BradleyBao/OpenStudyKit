#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."

case "$(uname -s)" in
    Darwin) platform=osx; extension=dylib ;;
    Linux) platform=linux; extension=so ;;
    MINGW*|MSYS*|CYGWIN*)
        exec pwsh -NoProfile -File scripts/check-build.ps1
        ;;
    *)
        printf 'Unsupported build host: %s\n' "$(uname -s)" >&2
        exit 1
        ;;
esac

case "$(uname -m)" in
    x86_64) architecture=x64 ;;
    arm64|aarch64) architecture=arm64 ;;
    *)
        printf 'Unsupported architecture: %s\n' "$(uname -m)" >&2
        exit 1
        ;;
esac

command -v dotnet >/dev/null || { printf 'Add the .NET 10 SDK to PATH.\n' >&2; exit 1; }
command -v python3 >/dev/null || { printf 'Install Python 3 to check the native library exports.\n' >&2; exit 1; }

rid="$platform-$architecture"
output="artifacts/native/$rid"

dotnet build Studio/Studio.csproj -c Release
dotnet publish Collectors.Native/Collectors.Native.csproj -c Release -r "$rid" -o "$output"

library="$output/OpenStudyKitCollectors.$extension"
python3 - "$library" <<'PY'
import ctypes
import sys

library = ctypes.CDLL(sys.argv[1])
for symbol in ("osk_supported_collectors", "osk_create", "osk_start",
               "osk_stop", "osk_destroy", "osk_read"):
    getattr(library, symbol)
PY

printf 'Verified Studio build and native library exports for %s (%s).\n' "$rid" "$library"

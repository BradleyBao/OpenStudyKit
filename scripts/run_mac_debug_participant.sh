#!/bin/zsh

set -o pipefail     
dotnet run --project Participant/Participant.csproj -c Debug 2>&1 | tee studio-macos-debug.log

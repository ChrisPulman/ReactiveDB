#!/usr/bin/env bash
set -euo pipefail

if [[ $(uname -s) != Linux || $# != 0 ]]; then
    echo "Usage (Linux only): bash scripts/run-disk-full-drill.sh (no arguments)" >&2
    exit 2
fi

cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.."
scratch=$(mktemp -d /tmp/reactivedb-disk-full.XXXXXXXX)
trap 'rmdir -- "$scratch/data"; if [[ -d "$scratch/build" ]]; then rm -r -- "$scratch/build"; fi; rmdir -- "$scratch"' EXIT
mkdir -- "$scratch/data"
parent_namespace=$(readlink /proc/self/ns/mnt)

for framework in net10.0 net11.0; do
    dotnet build scripts/DiskFullRecoveryDrill.cs -p:TargetFramework="$framework" \
        --output "$scratch/build/$framework" -p:TreatWarningsAsErrors=true
    unshare --user --map-root-user --mount --propagation private -- bash -euo pipefail -c '
        if [[ $(readlink /proc/self/ns/mnt) == "$1" ]]; then
            echo "Refusing to mount outside a new mount namespace." >&2
            exit 1
        fi

        mount -t tmpfs -o size=1m,nosuid,nodev,noexec tmpfs "$2"
        cd -- "$2"
        exec dotnet "$3"
    ' bash "$parent_namespace" "$scratch/data" "$scratch/build/$framework/DiskFullRecoveryDrill.dll"
done

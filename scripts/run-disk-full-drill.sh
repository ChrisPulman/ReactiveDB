#!/usr/bin/env bash
set -euo pipefail

frameworks=(net10.0 net11.0)
hosted_runner=false
if [[ $(uname -s) == Linux && $# == 2 && $1 == --hosted-runner &&
      ${GITHUB_ACTIONS:-} == true && ${RUNNER_ENVIRONMENT:-} == github-hosted &&
      ( $2 == net10.0 || $2 == net11.0 ) ]]; then
    frameworks=("$2")
    hosted_runner=true
elif [[ $(uname -s) != Linux || $# != 0 ]]; then
    echo "Usage (Linux only): bash scripts/run-disk-full-drill.sh (no arguments)" >&2
    exit 2
fi

cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.."
scratch=$(mktemp -d /tmp/reactivedb-disk-full.XXXXXXXX)
trap 'rmdir -- "$scratch/data"; if [[ -d "$scratch/build" ]]; then rm -r -- "$scratch/build"; fi; rmdir -- "$scratch"' EXIT
mkdir -- "$scratch/data"
parent_namespace=$(readlink /proc/self/ns/mnt)
dotnet_path=$(command -v dotnet)
mount_and_run='
    if [[ $(readlink /proc/self/ns/mnt) == "$1" ]]; then
        echo "Refusing to mount outside a new mount namespace." >&2
        exit 1
    fi

    mount -t tmpfs -o "size=1m,nosuid,nodev,noexec,mode=0700,uid=$5,gid=$6" tmpfs "$2"
    cd -- "$2"
    if [[ $7 == true ]]; then
        exec setpriv --reuid "$5" --regid "$6" --clear-groups --no-new-privs "$3" "$4"
    fi

    exec "$3" "$4"
'

for framework in "${frameworks[@]}"; do
    dotnet build scripts/DiskFullRecoveryDrill.cs -p:TargetFramework="$framework" \
        --output "$scratch/build/$framework" -p:TreatWarningsAsErrors=true
    assembly="$scratch/build/$framework/DiskFullRecoveryDrill.dll"
    if [[ $hosted_runner == true ]]; then
        sudo -n unshare --mount --propagation private -- /bin/bash -euo pipefail -c "$mount_and_run" \
            bash "$parent_namespace" "$scratch/data" "$dotnet_path" "$assembly" "$(id -u)" "$(id -g)" true
    else
        unshare --user --map-root-user --mount --propagation private -- bash -euo pipefail -c "$mount_and_run" \
            bash "$parent_namespace" "$scratch/data" "$dotnet_path" "$assembly" 0 0 false
    fi
done

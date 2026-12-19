# Isolated disk-full recovery drill

Run this from a Linux checkout with a .NET 11 SDK, both .NET 10 and 11 runtimes, Bash, and the Linux `unshare` and `mount` utilities. The kernel must allow an unprivileged user to create user and mount namespaces and mount tmpfs inside them.

```sh
bash scripts/run-disk-full-drill.sh
```

The manual launcher takes no arguments. For each target framework it builds with warnings treated as errors, then starts a new user and private mount namespace. It mounts `tmpfs` with `size=1m,nosuid,nodev,noexec` at a new disposable mountpoint under `/tmp`. Build outputs and the running assembly are outside that mount. The executable refuses to create any data unless its working directory is an empty tmpfs mount root with exactly 1 MiB total and available capacity. If namespace creation, mounting, or verification fails, the drill stops. Do not retry the manual drill with `sudo`, point the executable at an existing database or mount, or fill a shared volume instead.

The drill uses separate disposable databases for journal commit and checkpoint replacement. A reservation file consumes the available pages, writing at most 1 MiB per scenario. The actual database operation must then throw `IOException` with Linux errno `28` (`ENOSPC`); another I/O error is a failure, not a pass. Before releasing the reservation, the drill checks the original checkpoint and journal bytes, the full file list (including any leftover staging files), and the unchanged committed snapshot and rows. It removes only the reservation, retries the same operation, and verifies the recovered rows and version after closing and reopening. The checkpoint retry must also replace the checkpoint and prune the covered journal segment.

Success prints an `ENOSPC` line and a `PASS` line for each scenario on each framework. The kernel discards the tmpfs and its data when the private namespace exits; the launcher removes its temporary mountpoint and build outputs. The pull-request matrix runs this on GitHub-hosted Linux. Because those runners can restrict unprivileged user namespaces, the hosted-only launcher mode creates a private mount namespace with the runner's provisioned `sudo` and drops back to the runner UID/GID before invoking .NET. It does not change host mount propagation or host limits. This is not a simulation of power loss. For an incident, follow the [operations runbook](operations.md#respond-to-failures).

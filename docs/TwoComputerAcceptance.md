# Two-computer acceptance

Run the acceptance console on separate Windows computers to exercise real TCP routing, mutual TLS, and ReactiveDB behavior across a process and machine boundary. A development run with `--same-computer` checks process and runtime interoperability. The report identifies that run as same-computer evidence.

## Start on both computers

1. Open PowerShell at the repository root on each machine. Build with the .NET 11 SDK and make sure the runtime selected below is installed on that machine. Each machine may select its own framework.

   ```powershell
   dotnet build ReactiveDB.slnx -c Release -warnaserror
   $framework = 'net11.0' # or net10.0
   $runner = ".\tests\ReactiveDB.TwoComputers\bin\Release\$framework\ReactiveDB.TwoComputers.dll"
   $identity = Join-Path $env:LOCALAPPDATA 'ReactiveDB.TwoComputers\identity'
   ```

2. On CHRIS-AICS, run `dotnet $runner identity $identity chris-aics`. On CHRISP-AICS, run `dotnet $runner identity $identity chrisp-aics`. Exchange the printed `rdb-two-v1.…` lines over an authenticated channel. The lines contain two public certificates. Leave the two PFX files in each computer's local profile. Identities last two days. For expired identities, use a fresh directory and exchange the new public lines.

3. In each shell, set `$peer` to the entire line received from the other machine. Start the host first. For CHRISP-AICS as host, run the following on CHRISP-AICS.

   ```powershell
   $peer = '<public identity line from CHRIS-AICS>'
   dotnet $runner host $identity --peer $peer --bind <address of this computer> --port 7450 --minutes 20
   ```

4. On CHRIS-AICS, run the checker.

   ```powershell
   $peer = '<public identity line from CHRISP-AICS>'
   dotnet $runner check $identity --peer $peer --host chrisp-aics --port 7450 --report artifacts\two-computers\chrisp-host.json
   ```

5. To exchange roles, run the first command on CHRIS-AICS and the second on CHRISP-AICS, retaining each shell's `$peer` value.

   ```powershell
   # CHRIS-AICS
   dotnet $runner host $identity --peer $peer --bind <address of this computer> --port 7451 --minutes 20
   # CHRISP-AICS
   dotnet $runner check $identity --peer $peer --host chris-aics --port 7451 --report artifacts\two-computers\chris-host.json
   ```

The run uses three consecutive TCP ports, counted from `--port`.

| Port | Listener | Use |
| --- | --- | --- |
| First | Host | Authenticated coordination |
| First + 1 | Host | Cases that start their own listener, and central in case 8 |
| First + 2 | **Checker** | Factory A in case 8, which central dials |

With the commands above, the computers need these inbound ports.

| Computer | As host | As checker |
| --- | --- | --- |
| CHRISP-AICS | 7450, 7451 | 7453 |
| CHRIS-AICS | 7451, 7452 | 7452 |

Case 8 is the only case that connects from the host to the checker. The host must resolve the DNS name in the checker's identity to the address that the checker uses to reach the host. Factory A listens on that address only.

The runs below used all these ports. The checker starts TCP connections in both directions of logical sync by reversing the TLS roles on one connection. Bind to the Tailscale interface and use the peer DNS name in its certificate. The `wss` case connects to this name, so the checker must be able to resolve it. The console uses the existing network configuration and requires no elevation.

The host waits up to `--minutes` for a peer or the end-of-run message. When a case reaches its deadline, the runner cancels it and allows up to 25 seconds for cleanup before starting another case. If either participant exceeds that allowance, the run ends, the affected participant terminates its remaining case child processes, and the checker records the remaining cases as not run. The checker writes JSON and a companion Markdown table with both endpoint environments, addresses, revision, start time, case results, durations and measurements. Detailed exception messages and child-process output stay on the console. A failed or unavailable case makes the exit code nonzero. The benchmark uses 200 one-second windows, so allow several minutes after the earlier cases finish.

For development on one machine, create two distinct identities named `localhost` in different directories. Run the host on `127.0.0.1` and add `--same-computer` to the checker with `--host localhost`. In such a run the plain `ws` case uses the name of the machine, because the client allows `ws` for `localhost`. For simultaneous runs, choose three separate TCP ports for each host. Use each role's own identity directory and the other role's public line.

## Cases

| Case | Evidence | Issues |
| --- | --- | --- |
| 1. V1 mutual TLS | Named query and mutation, allowed and denied calls, certificate and DNS rejection, protocol-limit checks, and service for later clients. | [#796](https://github.com/ChrisPulman/ReactiveDB/issues/796) |
| 2. Reactive memory and file hosts | First snapshots, advancing versions, multiplexed watches and commands, independent clients, behavior with a slow reader, selective cancellation and permission withdrawal. | [#796](https://github.com/ChrisPulman/ReactiveDB/issues/796), [#797](https://github.com/ChrisPulman/ReactiveDB/issues/797), [#798](https://github.com/ChrisPulman/ReactiveDB/issues/798) |
| 3. Loss and recovery | Same-port listener restart, connection states and current snapshots, a lost committed reply, and host-side evidence that the interrupted mutation executed once. | [#799](https://github.com/ChrisPulman/ReactiveDB/issues/799) |
| 4. WebSocket | The client refuses a remote `ws` address before it connects, also with the loopback option and with certificates, while the listener of the host is reachable. A real `wss` connection uses the exchanged certificates as private trust and client identity: query, command, live results and a denied operation, and rejection of a wrong authority, a wrong name and an unknown client. | [#806](https://github.com/ChrisPulman/ReactiveDB/issues/806) |
| 5. Distributed sync | Each replica writes independently, then pulls the other replica over a native link. Reverse delivery and replay retain history. Conflict winners and tombstones survive restart, and both replicas report equal content hashes. | [#808](https://github.com/ChrisPulman/ReactiveDB/issues/808) |
| 6. File exchange | Each participant writes a database, transfers its file over authenticated TLS, opens the other participant's file, and verifies its contents. | [#808](https://github.com/ChrisPulman/ReactiveDB/issues/808) |
| 7. Headless desktop sharing | The checker assembles an invitation locally using its existing key and public host material. Production sharing and dashboard code handles the query, pushed updates, outage, recovery and revocation. | [#800](https://github.com/ChrisPulman/ReactiveDB/issues/800) |
| 8. FactorySites | The [FactorySites sample](FactorySites.md) runs as real processes, central on the host and factory A on the checker. Each side [enrolls its site](FactorySites.md#enroll-sites-on-separate-computers) and sends only the public file over the control connection. Central refuses to start with one factory until `site.json` names it. Totals of A arrive at central, and an approved recipe arrives at A. A produces while central is stopped. The restarted central receives the current total, and A receives the next recipe. | [#797](https://github.com/ChrisPulman/ReactiveDB/issues/797), [#799](https://github.com/ChrisPulman/ReactiveDB/issues/799) |
| 9. Measurements | At least 200 samples each for TCP plus TLS connection, query reply, checker-to-watcher commit round trip, and one-second counts of received commit snapshots. The median and 95th percentile use the checker's clock. | [#797](https://github.com/ChrisPulman/ReactiveDB/issues/797), [#798](https://github.com/ChrisPulman/ReactiveDB/issues/798) |

For a Native AOT development run on Windows x64, publish the acceptance program and FactorySites for the same framework and runtime. Put the native `FactorySites.exe` beside `ReactiveDB.TwoComputers.exe`, then use the same commands above with the acceptance executable in place of `dotnet $runner`.

Case 8 starts the adjacent FactorySites executable in a Native AOT run. The managed run starts the adjacent `FactorySites.dll` with the same `dotnet` host. The site's key password is random and exists only in the memory and environment of the processes. The case deletes both site directories at its end. If you end the acceptance program by force during this case, end its FactorySites child process and delete the run directory yourself. Each expected line has a limit of 30 seconds and the case has a limit of four minutes.

## Results

On 29 December 2026, every case passed between two separate Windows 11 computers in both directions. They were connected through Tailscale. The programs were built on each computer from the same source before it was committed, so the revision in their reports is the parent commit or a local snapshot.

| Host | Checker | Result |
| --- | --- | --- |
| CHRISP-AICS, .NET 11.0.0 | CHRIS-AICS, .NET 11.0.1 | 12 of 12 passed |
| CHRIS-AICS, .NET 10.0.16 | CHRISP-AICS, .NET 11.0.0 | 12 of 12 passed |

Each value below comes from 200 samples. Both computers were otherwise almost idle. The times include the VPN and are not a limit of the engine.

| Measurement | CHRISP-AICS as host, median | 95th percentile | CHRIS-AICS as host, median | 95th percentile |
| --- | ---: | ---: | ---: | ---: |
| TCP and TLS connection | 31.2 ms | 41.1 ms | 33.9 ms | 91.8 ms |
| Query reply | 61.9 ms | 69.2 ms | 58.7 ms | 135.0 ms |
| Commit until the watcher has it | 62.0 ms | 70.9 ms | 59.5 ms | 111.9 ms |
| Commits received by a watcher in one second | 19 | 23 | 20 | 26 |

After a restart, central had the total of the outage after 1.4 seconds in the first run and 2.7 seconds in the second one. These runs used Windows on x64 only.

Development runs with `--same-computer` on the same day also passed every case on Windows.

| Host | Checker | Result |
| --- | --- | --- |
| .NET 10.0.14 | .NET 10.0.14 | 12 of 12 passed |
| .NET 11.0.0 | .NET 11.0.0 | 12 of 12 passed |
| .NET 10.0.14 | .NET 11.0.0 | 12 of 12 passed |
| .NET 10.0.16 | .NET 10.0.16 | 12 of 12 passed |
| .NET 11.0.1 | .NET 11.0.1 | 12 of 12 passed |
| .NET 11.0.1 Native AOT (Windows x64) | .NET 11.0.1 Native AOT (Windows x64) | 12 of 12 passed |

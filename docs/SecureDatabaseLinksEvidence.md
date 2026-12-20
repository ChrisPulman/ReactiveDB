# Secure database link verification

Verified on 2026-12-19 in the isolated CP_rx604_links worktree.

The Release solution build passed for net10.0 and net11.0 with warnings treated as errors, analyzer suite 5.6.2, and no warnings or suppressions. Each complete TUnit run passed 6,537 tests with zero failures or skips, including 20 focused database-link cases.

Mtpunittestmcp inspected the exact ReactiveDB project counts in each generated Cobertura report:

| Framework | Covered/measured lines | Covered/measured branches | Missed |
|---|---:|---:|---:|
| net10.0 | 28,608 / 28,608 | 22,870 / 22,870 | 0 |
| net11.0 | 28,500 / 28,500 | 22,950 / 22,950 | 0 |

The MCP also inspected DatabaseLinkClient.cs, DatabaseLinkServer.cs, DatabaseLinkTls.cs and DatabaseLinkFrame.cs individually: each had zero missed lines and branches on both frameworks. These are exact report counts, not rounded console percentages. Coverage is evidence of execution, not a security proof.

The tests exercise trusted mutual TLS, wrong hostname, untrusted server/client, expired server, missing client certificate, default and explicit authorization denial, unknown operations, actual in-memory and persistent mutations/queries, persistent reopen, protocol/ASCII rejection, invalid frame lengths, bounded query rows/columns/keys/values/total bytes, cancellation and supported scalar encoding.

Independent Windows x64 packaged Native AOT consumers on both net10.0 and net11.0 provisioned a private root, established loopback mutual TLS and verified that the named answer operation returned [{"answer":42}]. These checks verify package/runtime interoperability for this path; they do not replace the broader managed TUnit suites or deployment security validation.

## Sampled benchmarks

The final implementation ran with BenchmarkDotNet 0.15.8 ShortRun, in-process emission, one launch, three warmup and three measured iterations, on Windows 11 / .NET 10.0.14 / Intel Core i7-12650H. The shared machine was under other work. These samples have very wide 99.9% confidence intervals and are not stable throughput guarantees or release performance gates.

| Operation | Mean | 99.9% CI half-width | Managed allocation |
|---|---:|---:|---:|
| Named operation frame write/read | 171.2 ns | 239.2 ns | 632 B |
| Named query over established loopback mTLS | 111.8 us | 197.7 us | 10.54 KB |

The loopback benchmark includes a real scalar query and JSON serialization. It excludes certificate/PKI setup and the TLS handshake. Internet latency, packet loss, certificate revocation-service behavior, realistic query workloads and concurrent connection limits require deployment measurements.

## Limits of verification

Ephemeral private PKI fixtures explicitly disable revocation checking because they have no revocation service. The production default remains Online. No revoked-certificate/CRL-service integration fixture was run, and no deployment firewall, NAT, Internet connectivity, certificate rotation, rate-limit or load test is claimed.

See [usage and security contract](SecureDatabaseLinks.md) for certificate provisioning, endpoint ownership, deadlines, scalar wire types, resource bounds and the uncertain outcome of commands after cancellation or connection loss.

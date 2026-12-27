# Run Factory A, Factory B and central on separate computers

[FactorySites](../samples/FactorySites/Program.cs) runs as three independent processes. Deploy the same executable on each computer and give it **only its own site directory**. The directory selects the role, TLS identities, permitted peers and persistent database. No shared drive or polling job is required.

[![Each factory publishes production totals to central. Central publishes a different configuration to each factory.](diagrams/flow-factories.svg)](diagrams/flow-factories.svg)

## Plan the four connections

Every process hosts a [V1 database link](ReactiveLinks.md) and opens outbound subscriptions. A client initiates TCP and the host pushes the current result back over that connection. Each direction uses its own mutually authenticated session.

| Listener | Example DNS name | TCP port | Allowed inbound clients | Published query |
| --- | --- | ---: | --- | --- |
| Central | central.example.net | 7440 | Factory A, Factory B | A can watch `settings.a`. B can watch `settings.b`. |
| Factory A | a.example.net | 7441 | Central | `shift.total` for site 1 |
| Factory B | b.example.net | 7442 | Central | `shift.total` for site 2 |

The factories need no connection to each other. The [site application](../samples/FactorySites/Site.cs) keeps writes local. Central stores incoming totals, and each factory applies a newer approved revision. The sample models one shift and uses a revision number to represent a recipe.

## 1. Build once

From the repository root with the .NET 11 SDK, publish the portable application. Install the matching .NET runtime on each computer. You can substitute `net10.0` in the publish command for a .NET 10 deployment.

```sh
dotnet publish samples/FactorySites -c Release -f net11.0 --no-self-contained -p:UseAppHost=false -o artifacts/factory-sites
```

Copy the **entire** publish directory to each computer. Run the remaining commands from inside the published directory. The examples use PowerShell 7. The same `dotnet FactorySites.dll` commands work in other shells with the environment variables set.

## 2. Create certificates and configuration

### Private lab

On one trusted provisioning computer, choose three different strong passwords. Keep them in your secret manager. Enter them at the masked prompts. Use a **new** output directory outside the repository with access restricted to the provisioning account.

```powershell
$env:FACTORY_CENTRAL_PASSWORD = Read-Host "Central PFX password" -MaskInput
$env:FACTORY_A_PASSWORD = Read-Host "Factory A PFX password" -MaskInput
$env:FACTORY_B_PASSWORD = Read-Host "Factory B PFX password" -MaskInput
$bundles = Join-Path $HOME 'factory-lab'
dotnet FactorySites.dll setup $bundles central.example.net a.example.net b.example.net
```

Replace the three example names with DNS names that the peers can resolve, in **central, A, B** order. For a first run with three terminals on one computer, use `localhost localhost localhost` instead and keep the default listener addresses. Run setup only once for the group. Running it separately on each machine would create unrelated trust roots.

[Provision.cs](../samples/FactorySites/Provision.cs) creates a temporary authority and six distinct seven-day leaf certificates. It discards the authority's private key. No machine trust store is modified. The three output folders are `central`, `a` and `b`. Each contains these files.

| File | Purpose |
| --- | --- |
| `root.cer` | Public CA certificate used by the application to validate its peers |
| `server.pfx` | This site's server private key and certificate with its DNS name |
| `client.pfx` | This site's separate client private key and certificate |
| `site.json` | Local bind address, port, outbound targets and incoming client grants |
| `.gitignore` | Helps keep the bundle and local data out of Git |

Transfer each folder through a protected channel to the corresponding machine. Supply its password separately. Restrict the folder to the application account, which needs write access for the database and its sidecars. Keep private keys out of the publish directory and source control.

The lab CA has no revocation service. The explicit `--lab` flag sets [revocation checking](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.x509certificates.x509revocationmode) to `NoCheck` for these sessions. Chain, DNS name, client certificate and operation grant checks remain active. Use this mode only in an isolated lab. For an internet deployment use the next section.

### Managed certificates for long-lived or internet-connected sites

Use the generated JSON files as templates or create them using the schema below. Obtain identities through your organization's certificate service. The sample expects these files under the same names on each machine.

1. Use a shared dedicated CA. Place its public root certificate in `root.cer`. Issue separate server and client identities for each role. Direct issuance from the configured root follows the sample layout. If your PKI uses intermediates, make the required chain available locally to the platform. ReactiveDB disables certificate downloads during chain building.
2. Export the server certificate and private key to `server.pfx` with the **Server Authentication** usage and the actual peer-facing DNS name in its Subject Alternative Name. Export the client certificate and private key to `client.pfx` with **Client Authentication** usage. Protect the two PFX files with that site's password.
3. Give each remote host the SHA-256 fingerprint of the **client certificate** that will call it. Verify the value through a trusted channel. Enter the 64 hex digits without spaces in the remote host's matching `clientSha256` field. Do not hash the PFX file. For example, on Factory A, with its password set, run the following from its site directory in PowerShell 7.6 or later.

```powershell
$cert = [System.Security.Cryptography.X509Certificates.X509CertificateLoader]::LoadPkcs12FromFile(
    (Resolve-Path ./client.pfx).Path, $env:FACTORY_A_PASSWORD)
try {
    $cert.GetCertHashString([System.Security.Cryptography.HashAlgorithmName]::SHA256)
} finally {
    $cert.Dispose()
}
```

4. Configure reachable revocation infrastructure and start each role **without** `--lab`. [SiteTransport.cs](../samples/FactorySites/SiteTransport.cs) uses online revocation checking by default. Verify the certificate chain and revocation policy from each machine. Do not use the lab flag to resolve a failed check.
5. For rotation, coordinate shutdown, replace the affected identities, update the corresponding client grants and restart. Keep the existing database files. For expired lab certificates, generate a fresh set together and replace all three bundles' trust material and grants.

## 3. Configure addresses and routing

[SiteConfig.cs](../samples/FactorySites/SiteConfig.cs) generates listeners bound to `127.0.0.1`. For separate machines, edit **each** `site.json` and change `bind` to the machine's own LAN or VPN interface IP. Here is Factory A with an illustrative address. Retain the actual fingerprint generated for central.

```json
{
  "role": "a",
  "bind": "10.20.1.10",
  "port": 7441,
  "peers": [
    {
      "role": "central",
      "host": "central.example.net",
      "port": 7440,
      "clientSha256": "REPLACE_WITH_CENTRAL_CLIENT_CERTIFICATE_SHA256"
    }
  ]
}
```

- `role` is `central`, `a` or `b`. Central requires two peers, `a` and `b`. Each factory requires exactly one peer, `central`.
- The top-level `port` belongs to this machine. Each peer's `host` and `port` are the destination this process dials. The host name is also the expected server certificate name.
- A peer's `clientSha256` authorizes that same peer when it connects **back**. Central stores A's and B's different client fingerprints. Both factories store central's client fingerprint.

**LAN.** Allow only the source sites in the connection table to reach each listener. Confirm DNS and routing in both directions. On Windows, for example, run `Test-NetConnection central.example.net -Port 7440` from both factories. From central check A on 7441 and B on 7442. These checks establish TCP reachability only.

**Across the internet.** Prefer a routed site-to-site VPN with private DNS. Bind each listener to its VPN-facing address. If using a gateway, route raw TCP with TLS pass-through, restrict inbound sources and configure the externally reachable port in each calling peer. Preserve the host name covered by the server certificate. A factory behind outbound-only NAT needs a route back from central. A connection to central alone cannot deliver both subscriptions. Keep gateway idle timeouts above the 30-second heartbeat interval. This sample provides no public relay, NAT traversal or internet perimeter protection.

## 4. Start the applications

Place the appropriate site folder under the application account's `factory-lab` directory or adjust the path. Set only the local password in each process's environment. These commands use the generated lab identities. **Omit `--lab` when using managed certificates.**

**Central computer**

```powershell
$env:FACTORY_CENTRAL_PASSWORD = Read-Host "Central PFX password" -MaskInput
dotnet FactorySites.dll run "$HOME/factory-lab/central" --lab
```

**Factory A computer**

```powershell
$env:FACTORY_A_PASSWORD = Read-Host "Factory A PFX password" -MaskInput
dotnet FactorySites.dll run "$HOME/factory-lab/a" --lab
```

**Factory B computer**

```powershell
$env:FACTORY_B_PASSWORD = Read-Host "Factory B PFX password" -MaskInput
dotnet FactorySites.dll run "$HOME/factory-lab/b" --lab
```

Processes can start in any order. Each opens its own `.dbrx` file in its site folder. Link diagnostics appear on standard error. The console prints committed rows on standard output. Treat stored remote values as last known until the subscription delivers a fresh snapshot.

## 5. Verify live updates and recovery

With fresh databases, wait for central to show 42 units at site 1 and 38 at site 2. Factory A should receive revision 6 and B revision 8. Try these commands at the running applications' prompts.

| Where | Enter | Expected result |
| --- | --- | --- |
| Factory A | `produce` | A commits 43 units. Central displays 43 without a refresh. |
| Central | `approve b` | B applies revision 9. A stays at revision 6. |
| Central | `quit` | Both factories can continue local work. |
| Factory A | `produce` | A advances to 44 while central is offline. |
| Central | Restart the process | Central receives A's current count of 44. B retains revision 9. |
| Central | `approve a` | A applies revision 7. |
| Any site | `show` | Read the local committed rows once. No network request is sent. |
| Any site | `quit` | Close subscriptions, listener and database. Restart with the same directory to resume. |

Subscriptions carry complete current results. The receiving process replaces totals, accepts only increasing recipe revisions and ignores repeated values. This prevents a local write from cycling back as another update. Missing intermediate versions during an outage is expected. The sample does not replicate database files, replay events or coordinate distributed commits.

## Troubleshooting

| Symptom | Check |
| --- | --- |
| Reconnecting | Check the listening IP, peer DNS and port, return route and firewall. Transport failures retry automatically. |
| Certificate name mismatch | Make the peer's `host` match the server DNS SAN. An IP address cannot substitute for a DNS-only certificate. |
| Link operation denied | Compare the caller's client certificate fingerprint with the host's grant for that role. |
| Trust or revocation failure | Check the clock, certificate lifetime, root, intermediates and access to the issuer's revocation service. |
| Database already open | Stop the other instance using that site directory. Each role needs its own local storage. |

Correct terminal authentication or configuration errors and restart the affected process. See [the single-process C# examples](FactoryFlows.md) and [V1 delivery guarantees and limits](ReactiveLinks.md#delivery-and-resource-limits).

# Run Factory A, Factory B and central on separate computers

[FactorySites](../samples/FactorySites/Program.cs) runs as three independent processes. Deploy the same executable on each computer and give it **only its own site directory**. The directory selects the role, TLS identities, permitted peers and persistent database. No shared drive or polling job is required.

[![Each factory publishes production totals to central. Central publishes a different configuration to each factory.](diagrams/flow-factories.svg)](diagrams/flow-factories.svg)

## Plan the four connections

Every process hosts a [V1 database link](ReactiveLinks.md) and opens outbound subscriptions. A client initiates TCP and the host pushes the current result back over that connection. Each direction uses its own mutually authenticated session.

Each listener has 32 places for inbound connections. A single 15-second startup deadline covers TLS and negotiation through the first authorized site operation. After that operation, the deadline is disarmed so subscriptions can continue under the normal link limits.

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

Choose one of three ways. A group of sites uses the same way everywhere.

| Way | Private keys | Trust |
| --- | --- | --- |
| [Enrollment](#enroll-sites-on-separate-computers) | Each site creates its own. They never leave its computer. | Each peer's own certificates, imported from its public file |
| [Private lab](#private-lab-on-one-computer) | `setup` creates all of them on one computer. | A temporary shared root |
| [Managed certificates](#managed-certificates-for-long-lived-or-internet-connected-sites) | Your certificate service | Your dedicated CA |

### Enroll sites on separate computers

1. On **each** computer, choose a password for the local keys and create the site in a **new** directory. The DNS name is the one that the peers dial. Add a port after the name to replace the default from the connection table.

   ```powershell
   # Central computer
   $env:FACTORY_CENTRAL_PASSWORD = Read-Host "Central PFX password" -MaskInput
   dotnet FactorySites.dll enroll "$HOME/factory-sites/central" central central.example.net

   # Factory A computer
   $env:FACTORY_A_PASSWORD = Read-Host "Factory A PFX password" -MaskInput
   dotnet FactorySites.dll enroll "$HOME/factory-sites/a" a a.example.net

   # Factory B computer
   $env:FACTORY_B_PASSWORD = Read-Host "Factory B PFX password" -MaskInput
   dotnet FactorySites.dll enroll "$HOME/factory-sites/b" b b.example.net
   ```

   Each command writes `server.pfx`, `client.pfx`, `site.json` and one public file such as `a.public.json`. It prints the SHA-256 fingerprint of the public file. The public file contains the role, the DNS name, the port and two certificates. It contains no private key and no password.

2. Copy **only** the public files. Central needs the files of A and B. Each factory needs the file of central. The files are not secret, so any transfer will do. Pass on each printed fingerprint over a separate channel that you trust, such as a call.

3. Import the files with the fingerprints that you received.

   ```powershell
   # Central computer
   dotnet FactorySites.dll import "$HOME/factory-sites/central" ./a.public.json FINGERPRINT_FROM_A
   dotnet FactorySites.dll import "$HOME/factory-sites/central" ./b.public.json FINGERPRINT_FROM_B

   # Factory A computer, and the same with the directory of B on its computer
   dotnet FactorySites.dll import "$HOME/factory-sites/a" ./central.public.json FINGERPRINT_FROM_CENTRAL
   ```

`import` refuses a file that does not match the fingerprint. It also refuses an expired certificate, a wrong name, a wrong usage, an authority, and a certificate that another authority issued. It then writes both certificates and the client fingerprint for the permission into `site.json`. No shared root exists. A site trusts one server certificate for each peer that it dials, and only the imported client certificates for incoming connections. Name, chain, validity and usage checks stay active for every connection.

The certificates are self-signed and valid for 90 days. They have no revocation service, and none is needed: stop a site and remove a peer from its `site.json` to withdraw the trust. Start enrolled sites **without** `--lab`. The revocation policy then stays at its default.

To renew a site, stop it and its peers. Enroll the same role, name and port into another new directory, and copy the new `server.pfx` and `client.pfx` over the old ones. The password variable must match the new files. Import the new public file at the peers, which replaces the old entry, then start all sites. The databases and the other settings remain.

#### Run central with one factory

Central requires both factories, and refuses to start while one is missing. To run it with one factory on purpose, add this field to the `site.json` of central.

```json
"factories": ["a"]
```

Central then prints that it runs without the other factory. It accepts exactly the named factories, so an entry for B is an error until you add `"b"` or remove the field. A factory cannot use this field.

### Private lab on one computer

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

If you run the lab on several machines, transfer each folder through a protected channel to the corresponding machine and supply its password separately. Restrict the folder to the application account, which needs write access for the database and its sidecars. Keep private keys out of the publish directory and source control.

The lab CA has no revocation service. The explicit `--lab` flag sets [revocation checking](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.x509certificates.x509revocationmode) to `NoCheck` for these sessions. Chain, DNS name, client certificate and operation grant checks remain active. Use this mode only in an isolated lab. For separate computers use the enrollment above. For an internet deployment with a certificate service use the next section.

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

`setup` and `enroll` generate listeners bound to `127.0.0.1`. For separate machines, edit **each** `site.json` and change `bind` to the machine's own LAN or VPN interface IP. Here is Factory A from `setup` with an illustrative address. Retain the actual fingerprint generated for central. An enrolled peer also has the fields `serverCertificate` and `clientCertificate`. Leave them unchanged.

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

- `role` is `central`, `a` or `b`. Central requires two peers, `a` and `b`, unless its [`factories` field](#run-central-with-one-factory) names one. Each factory requires exactly one peer, `central`.
- The top-level `port` belongs to this machine. Each peer's `host` and `port` are the destination this process dials. The host name is also the expected server certificate name.
- A peer's `clientSha256` authorizes that same peer when it connects **back**. Central stores A's and B's different client fingerprints. Both factories store central's client fingerprint.

**LAN.** Allow only the source sites in the connection table to reach each listener. Confirm DNS and routing in both directions. On Windows, for example, run `Test-NetConnection central.example.net -Port 7440` from both factories. From central check A on 7441 and B on 7442. These checks establish TCP reachability only.

**Across the internet.** Prefer a routed site-to-site VPN with private DNS. Bind each listener to its VPN-facing address. If using a gateway, route raw TCP with TLS pass-through, restrict inbound sources and configure the externally reachable port in each calling peer. Preserve the host name covered by the server certificate. A factory behind outbound-only NAT needs a route back from central. A connection to central alone cannot deliver both subscriptions. Keep gateway idle timeouts above the 30-second heartbeat interval. This sample provides no public relay, NAT traversal or internet perimeter protection.

## 4. Start the applications

Place the appropriate site folder under the application account's `factory-lab` directory or adjust the path. Set only the local password in each process's environment. These commands use the generated lab identities. **Omit `--lab` for enrolled sites and for managed certificates**, and use the directory of the enrolled site.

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
| Missing site peer | Import the public file of the named peer. For central with one factory, set [`factories`](#run-central-with-one-factory). |
| Public file refused | Compare the fingerprint with its owner over the trusted channel. Copy the file again without changing its line endings or encoding. |
| Database already open | Stop the other instance using that site directory. Each role needs its own local storage. |

An outbound TLS authentication failure, including a wrong or expired peer server certificate, affects only that peer. The diagnostic names the peer and asks you to check name, trust, lifetime and revocation. Central keeps receiving the other factory, and local commands remain available. The failed peer retries with exponential backoff and jitter capped at five seconds; each connection attempt has a 15-second deadline. Authentication failures are reported once per outage, and successful authentication is reported when it recovers. TLS validation remains active on every attempt.

Correct and restart the remote site to replace its served certificate; the running caller reconnects and receives a fresh snapshot automatically. If you change the caller's imported trust or `site.json`, restart that caller to load the change. Other terminal protocol or configuration errors still require correction and restart. See [the single-process C# examples](FactoryFlows.md) and [V1 delivery guarantees and limits](ReactiveLinks.md#delivery-and-resource-limits).

To verify isolation locally, use fresh loopback lab bundles and retain A's valid server identity inside A's own directory. Stop A, replace only its server identity with a certificate whose name or trust is wrong, then start all three sites. Central should report `a authentication failed` while B's `produce` still reaches central and central's `approve b` still reaches B. Stop A, restore its valid server identity in the same directory and restart A. Without restarting central, expect `a authentication recovered` and A's current total, followed by further live production updates. A local three-process run verified B advancing from 38 to 39 units and applying revision 9 during A's certificate failure, then central receiving A's 42-unit snapshot and subsequent 43-unit update after correction. Keep all private identities within their originating site directories throughout this check.

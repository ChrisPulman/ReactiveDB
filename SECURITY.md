# Security policy

## Supported versions

ReactiveDB is published as prereleases only. No version is designated as
stable for production use, and there are no long-term support releases.

| Version | Security fixes |
| --- | --- |
| Latest prerelease on [GitHub releases](https://github.com/ChrisPulman/ReactiveDB/releases) and NuGet | Supported. Fixes are released in the next prerelease. |
| `main` branch | Supported. Fixes land here first. |
| Earlier prereleases | Not supported. Fixes are not backported, so upgrade to the latest prerelease. |

When ReactiveDB publishes its first stable release, this table will list the
supported stable release lines and their end-of-support dates.

The package targets .NET 10 and .NET 11. Security fixes are made for both target frameworks.

## Reporting a vulnerability

Report vulnerabilities privately. Do not post vulnerability details in a
public issue, pull request or discussion.

1. Sign in to GitHub and select
   [Report a vulnerability](https://github.com/ChrisPulman/ReactiveDB/security/advisories/new).
   GitHub keeps the report visible only to you and the maintainers.
2. Include the affected package version or commit, the target framework, the
   operating system, the affected component (for example the SQL engine, a file
   format reader or recovery), the observed impact, and the smallest sanitized
   input or program that reproduces it. Do not include credentials, production
   data or sensitive logs.
3. Maintainers acknowledge the report in the advisory, assess its severity
   and impact, and discuss a fix and disclosure plan with you there. Keep
   follow-up details in the advisory.
4. After a fixed prerelease is published, the advisory is published with
   credit to the reporter unless you ask not to be named. A CVE is requested
   through GitHub when the issue warrants one.

Maintainers respond on a best-effort basis. There is no guaranteed response
time or bug bounty.

## Scope

ReactiveDB is an embedded library that runs with the privileges of the host
process. The [security review](docs/security-review.md) describes the trust
boundaries, the bounds applied to untrusted input, and the responsibilities that
remain with the host. These include file-system permissions on the database
directory, deadlines and memory limits for untrusted SQL, and encryption at
rest.

Reports in scope include:

- A crash, hang, unbounded allocation or undocumented exception caused by
  malformed SQL, CSV, JSON, Parquet, Arrow IPC, geometry, checkpoint, journal or
  backup input.
- SQL text that reaches the file system, a network or dynamic code.
- Recovery or restore that accepts corrupted state or overwrites data it should
  refuse.
- A vulnerable dependency shipped in the package.

Resource use by a valid but expensive query is out of scope unless it bypasses
a documented limit.
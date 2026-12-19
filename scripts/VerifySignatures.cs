#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:package System.Security.Cryptography.Pkcs
#:include PortablePdbIdentity.cs
#:include ReleaseProvenance.cs
#:include ReleaseSignatures.cs

using System.Security.Cryptography;
using ReactiveDB.Verification;

var version = Required("VERSION");

var pin = Required("CERTUM_CERT_FINGERPRINT");

if (Convert.FromHexString(pin).Length != SHA256.HashSizeInBytes || Path.GetFileName(version) != version)
{
    throw new ArgumentException("Expected a SHA-256 certificate fingerprint and a release version.");
}

var prefix = Path.GetFullPath(Path.Combine("packages", $"ReactiveDB.{version}"));

var unsignedPrefix = Path.GetFullPath(Path.Combine("unsigned-packages", $"ReactiveDB.{version}"));

// The unsigned artifact comes from the build job, which validated its metadata before signing.
ReleaseProvenance.Verify(unsignedPrefix, prefix);

await Console.Out.WriteLineAsync("Signed artifacts match the validated unsigned artifacts apart from signatures.");

await ReleaseSignatures.VerifyPackageAsync($"{prefix}.nupkg", pin);

await ReleaseSignatures.VerifyBinariesAndSymbolsAsync(prefix, version, pin);

var report = $"""
    ### Verified release artifact SHA-256

    | Artifact | SHA-256 |
    | --- | --- |
    | `{Path.GetFileName(prefix)}.nupkg` | `{ReleaseSignatures.HashFile($"{prefix}.nupkg")}` |
    | `{Path.GetFileName(prefix)}.snupkg` | `{ReleaseSignatures.HashFile($"{prefix}.snupkg")}` |
    | Validated unsigned `{Path.GetFileName(unsignedPrefix)}.nupkg` | `{ReleaseSignatures.HashFile($"{unsignedPrefix}.nupkg")}` |

    """;

await Console.Out.WriteLineAsync(report);

if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } summaryPath)
{
    await File.AppendAllTextAsync(summaryPath, report);
}

static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
    ? value
    : throw new InvalidOperationException($"Missing {name}.");

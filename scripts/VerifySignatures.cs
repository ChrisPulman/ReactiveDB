#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:package System.Security.Cryptography.Pkcs
#:include PortablePdbIdentity.cs
#:include ReleaseProvenance.cs
#:include ReleaseSignatures.cs
#:include ReleasePackages.cs

#:include DirectoryCleanup.cs

using System.Security.Cryptography;
using ReactiveDB.Verification;

var version = Required("VERSION");

var pin = Required("CERTUM_CERT_FINGERPRINT");

if (Convert.FromHexString(pin).Length != SHA256.HashSizeInBytes || Path.GetFileName(version) != version)
{
    throw new ArgumentException("Expected a SHA-256 certificate fingerprint and a release version.");
}

ReleasePackages.Validate("packages", version);

ReleasePackages.Validate("unsigned-packages", version);

var evidence = new System.Text.StringBuilder()
    .AppendLine("### Verified release artifact SHA-256")
    .AppendLine()
    .AppendLine("| Artifact | SHA-256 |")
    .AppendLine("| --- | --- |");

foreach (var id in ReleasePackages.Ids)
{
    var prefix = Path.GetFullPath(Path.Combine("packages", $"{id}.{version}"));
    var unsignedPrefix = Path.GetFullPath(Path.Combine("unsigned-packages", $"{id}.{version}"));
    ReleaseProvenance.Verify(unsignedPrefix, prefix);
    await ReleaseSignatures.VerifyPackageAsync($"{prefix}.nupkg", pin);
    await ReleaseSignatures.VerifyBinariesAndSymbolsAsync(prefix, version, pin, id);
    foreach (var extension in new[] { "nupkg", "snupkg" })
    {
        _ = evidence.AppendLine($"| `{Path.GetFileName(prefix)}.{extension}` | `{ReleaseSignatures.HashFile($"{prefix}.{extension}")}` |")
            .AppendLine($"| Validated unsigned `{Path.GetFileName(unsignedPrefix)}.{extension}` | `{ReleaseSignatures.HashFile($"{unsignedPrefix}.{extension}")}` |");
    }
}

var report = evidence.ToString();

await Console.Out.WriteLineAsync(report);

if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } summaryPath)
{
    await File.AppendAllTextAsync(summaryPath, report);
}

static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
    ? value
    : throw new InvalidOperationException($"Missing {name}.");

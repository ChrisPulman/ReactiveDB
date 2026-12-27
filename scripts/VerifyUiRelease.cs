#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:package System.Security.Cryptography.Pkcs

#:include ../apps/ReactiveDB.UI/Platform/MacBundle.cs

#:include DirectoryCleanup.cs
#:include PortablePdbIdentity.cs
#:include ReleaseProvenance.cs
#:include ReleaseSignatures.cs
#:include UiArchive.cs
#:include UiFile.cs
#:include UiImage.cs
#:include UiManifestSignature.cs
#:include UiOpenSsl.cs
#:include UiProvenance.cs
#:include UiRelease.cs
#:include UiTrust.cs

using System.Diagnostics;
using ReactiveDB.Verification;

const int usageError = 2;

if (args is not [var version, var commit, var input, var output])
{
    await Console.Error.WriteLineAsync("Usage: dotnet run --file scripts/VerifyUiRelease.cs -- <version> <source-sha> <unsigned archive directory> <signed release directory>");
    return usageError;
}

var pin = Environment.GetEnvironmentVariable("CERTUM_CERT_FINGERPRINT") is { Length: > 0 } fingerprint
    ? fingerprint
    : throw new InvalidOperationException("Missing CERTUM_CERT_FINGERPRINT.");

var manifest = Path.Combine(output, UiRelease.GetManifest(version));

var signature = Path.Combine(output, UiRelease.GetSignature(version));

var trust = await UiTrust.FindAsync();

var signer = trust.Verify(await File.ReadAllBytesAsync(manifest), await File.ReadAllBytesAsync(signature), pin);

var evidence = new System.Text.StringBuilder()
    .AppendLine("### Verified application release")
    .AppendLine()
    .AppendLine($"Manifest: {signer}")
    .AppendLine();

if (OperatingSystem.IsLinux())
{
    await UiOpenSsl.VerifyAsync(manifest, signature, pin, trust);
    _ = evidence.AppendLine("OpenSSL accepts the manifest signature, its chain and its timestamp.").AppendLine();
}

var images = UiProvenance.Verify(input, output, version);

if (OperatingSystem.IsWindows())
{
    var work = Directory.CreateTempSubdirectory("reactivedb-ui-verify-");
    try
    {
        foreach (var (runtime, file, signedHere) in images)
        {
            var path = Path.Combine(work.FullName, "image.dll");
            await File.WriteAllBytesAsync(path, file.Content);
            if (file.Name == UiRelease.GetExecutable(runtime) && FileVersionInfo.GetVersionInfo(path).ProductVersion != $"{version}+{commit}")
            {
                throw new InvalidDataException($"The program of {runtime} was not built from {commit} as version {version}.");
            }

            _ = evidence.Append("- ").AppendLine(await ReleaseSignatures.VerifyImageAsync(path, signedHere ? pin : null, $"{runtime} {file.Name}"));
        }
    }
    finally
    {
        await DirectoryCleanup.DeleteAsync(work);
    }
}

_ = evidence.AppendLine().AppendLine("| File | SHA-256 |").AppendLine("| --- | --- |");

foreach (var file in Directory.GetFiles(output).Order(StringComparer.Ordinal))
{
    _ = evidence.AppendLine($"| `{Path.GetFileName(file)}` | `{ReleaseSignatures.HashFile(file)}` |");
}

var report = evidence.ToString();

await Console.Out.WriteLineAsync(report);

if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } summary)
{
    await File.AppendAllTextAsync(summary, report);
}

return 0;

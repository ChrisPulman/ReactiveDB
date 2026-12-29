#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:property AllowUnsafeBlocks=true

#:package System.Security.Cryptography.Pkcs

#:include ../apps/ReactiveDB.UI/Platform/MacBundle.cs

#:include DirectoryCleanup.cs
#:include PortablePdbIdentity.cs
#:include ReleaseProvenance.cs
#:include ReleaseSignatures.cs
#:include UiArchive.cs
#:include UiCompoundEntry.cs
#:include UiCompoundFile.cs
#:include UiFile.cs
#:include UiImage.cs
#:include UiInstaller.cs
#:include UiInstallerContent.cs
#:include UiInstallerDatabase.cs
#:include UiInstallerProvenance.cs
#:include UiInstallerSignature.cs
#:include UiInstallerVersion.cs
#:include UiManifestSignature.cs
#:include UiRelease.cs
#:include UiTrust.cs

using ReactiveDB.Verification;

const int usageError = 2;

if (args is not [var version, var builds, var archives, var input, var output] || !OperatingSystem.IsWindows())
{
    await Console.Error.WriteLineAsync(
        "Usage on Windows: dotnet run --file scripts/VerifyUiInstallers.cs -- <version> <unsigned archives> <signed archives> <unsigned installers> <signed installers>");
    return usageError;
}

var pin = Environment.GetEnvironmentVariable("CERTUM_CERT_FINGERPRINT") is { Length: > 0 } fingerprint
    ? fingerprint
    : throw new InvalidOperationException("Missing CERTUM_CERT_FINGERPRINT.");

var installed = await UiInstallerProvenance.VerifyAsync(archives, input, output, version);

var (codeRoots, timestampRoots) = (await UiTrust.FindAsync()).Load();

var evidence = new System.Text.StringBuilder().AppendLine("### Verified Windows installers").AppendLine();

var work = Directory.CreateTempSubdirectory("reactivedb-ui-verify-");

try
{
    foreach (var runtime in UiInstaller.Runtimes)
    {
        var name = UiInstaller.GetName(version, runtime);
        var path = Path.Combine(output, name);
        await ReleaseSignatures.VerifyFileAsync(path);
        _ = evidence.AppendLine($"- {name}: {UiInstallerSignature.Verify(await File.ReadAllBytesAsync(path), pin, codeRoots, timestampRoots)}");

        // The build shows which files the release signed and which kept the signature of their publisher.
        var kept = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in UiArchive.Read(Path.Combine(builds, UiRelease.GetArchive(version, runtime)), runtime))
        {
            if (UiImage.IsImage(file) && UiImage.HasSignature(file.Content))
            {
                _ = kept.Add(file.Name);
            }
        }

        foreach (var (owner, file) in installed)
        {
            if (owner != runtime || !UiImage.IsImage(file))
            {
                continue;
            }

            var image = Path.Combine(work.FullName, "image.dll");
            await File.WriteAllBytesAsync(image, file.Content);
            _ = evidence.Append("  - ").AppendLine(await ReleaseSignatures.VerifyImageAsync(image, kept.Contains(file.Name) ? null : pin, file.Name));
        }
    }
}
finally
{
    await DirectoryCleanup.DeleteAsync(work);
}

_ = evidence.AppendLine().AppendLine("The signed manifest does not list the installers. These are their checksums:").AppendLine()
    .AppendLine("| File | SHA-256 |").AppendLine("| --- | --- |");

foreach (var runtime in UiInstaller.Runtimes)
{
    var name = UiInstaller.GetName(version, runtime);
    _ = evidence.AppendLine($"| `{name}` | `{ReleaseSignatures.HashFile(Path.Combine(output, name))}` |");
}

var report = evidence.ToString();

await Console.Out.WriteLineAsync(report);

if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } summary)
{
    await File.AppendAllTextAsync(summary, report);
}

return 0;

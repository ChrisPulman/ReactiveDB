#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:package SafeSign.Providers
#:package SafeSign.Signing
#:package System.Security.Cryptography.Pkcs

#:include ../apps/ReactiveDB.UI/Platform/MacBundle.cs

#:include DirectoryCleanup.cs
#:include PortablePdbIdentity.cs
#:include ReleaseProvenance.cs
#:include ReleaseSignatures.cs
#:include UiArchive.cs
#:include UiCertum.cs
#:include UiFile.cs
#:include UiImage.cs
#:include UiManifestSignature.cs
#:include UiRelease.cs
#:include UiReleaseSigner.cs
#:include UiTrust.cs

using ReactiveDB.Verification;

const int usageError = 2;

if (args is not [var version, var input, var output])
{
    await Console.Error.WriteLineAsync("Usage: dotnet run --file scripts/SignUiRelease.cs -- <version> <unsigned archive directory> <new output directory>");
    return usageError;
}

var pin = UiCertum.Require("CERTUM_CERT_FINGERPRINT");

try
{
    await UiReleaseSigner.SignAsync(input, output, version, await UiCertum.OpenAsync(), Console.Out);
}
catch (Exception error) when (error is not OutOfMemoryException)
{
    // The details of a failed request can contain the account and the one-time code, so only the message is shown, as SafeSign does.
    await Console.Error.WriteLineAsync($"Signing failed: {error.GetType().Name}: {error.Message}");
    return 1;
}

var trust = await UiTrust.FindAsync();

var manifest = await File.ReadAllBytesAsync(Path.Combine(output, UiRelease.GetManifest(version)));

var signature = await File.ReadAllBytesAsync(Path.Combine(output, UiRelease.GetSignature(version)));

await Console.Out.WriteLineAsync($"Verified {trust.Verify(manifest, signature, pin)}");

return 0;

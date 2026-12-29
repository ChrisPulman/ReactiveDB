#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:package SafeSign.Formats
#:package SafeSign.Providers
#:package SafeSign.Signing
#:package System.Security.Cryptography.Pkcs

#:include ../apps/ReactiveDB.UI/Platform/MacBundle.cs

#:include UiCertum.cs
#:include UiCompoundEntry.cs
#:include UiCompoundFile.cs
#:include UiInstaller.cs
#:include UiInstallerSignature.cs
#:include UiInstallerSigner.cs
#:include UiManifestSignature.cs
#:include UiRelease.cs

using ReactiveDB.Verification;

const int usageError = 2;

if (args is not [var version, var input, var output])
{
    await Console.Error.WriteLineAsync("Usage: dotnet run --file scripts/SignUiInstallers.cs -- <version> <unsigned installer directory> <new output directory>");
    return usageError;
}

try
{
    await UiInstallerSigner.SignAsync(input, output, version, await UiCertum.OpenAsync(), Console.Out);
}
catch (Exception error) when (error is not OutOfMemoryException)
{
    // The details of a failed request can contain the account and the one-time code, so only the message is shown, as SafeSign does.
    await Console.Error.WriteLineAsync($"Signing failed: {error.GetType().Name}: {error.Message}");
    return 1;
}

return 0;

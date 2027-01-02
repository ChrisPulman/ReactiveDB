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
#:include UiInstaller.cs
#:include UiInstallerBuilder.cs
#:include UiInstallerVersion.cs
#:include UiRelease.cs

using ReactiveDB.Verification;

const int usageError = 2;

const string olderOption = "--older";

// WiX runs only on Windows.
if (args is not [var runtime, var version, var archive, var output, .. var options]
    || !UiInstaller.Runtimes.Contains(runtime)
    || options is not ([] or [olderOption])
    || !OperatingSystem.IsWindows())
{
    await Console.Error.WriteLineAsync($"""
        Usage on Windows: dotnet run --file scripts/BuildUiInstaller.cs -- <win-x64|win-arm64> <version> <archive> <output directory> [{olderOption}]
          {olderOption}  Builds version {UiInstaller.OlderVersion} with an obsolete file and without the two legal files.
        """);
    return usageError;
}

await Console.Out.WriteLineAsync($"[{TimeProvider.System.GetUtcNow():O}] Building {runtime} installer for {(options.Length == 0 ? version : UiInstaller.OlderVersion)}.");

var files = UiArchive.Read(archive, runtime);

if (options.Length != 0)
{
    version = UiInstaller.OlderVersion;

    // Earlier installations had neither legal file, so the upgrade must introduce both.
    _ = files.RemoveAll(static file => file.Name is "ReactiveDB/LICENSE" or "ReactiveDB/THIRD-PARTY-NOTICES.txt");
    files.Add(files[0] with { Name = $"{UiRelease.GetFolder(runtime)}/{UiInstaller.OlderFile}", Content = "Only the older package has this file."u8.ToArray() });
}

var installer = await UiInstallerBuilder.BuildAsync(files, version, runtime, output);

await Console.Out.WriteLineAsync($"Created {installer} with {files.Count} files as product version {UiInstallerVersion.Map(version)}.");

return 0;

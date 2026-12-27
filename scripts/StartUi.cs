#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:include ../apps/ReactiveDB.UI/Platform/MacBundle.cs

#:include DirectoryCleanup.cs
#:include StartedProgram.cs
#:include UiRelease.cs

using System.Formats.Tar;
using System.IO.Compression;
using ReactiveDB.Verification;

const int usageError = 2;

// The application has no option that ends it after the start. It writes its settings and registers the file type of the current user, so use a disposable computer.
if (args is not [var runtime, var archive] || !UiRelease.Runtimes.Contains(runtime))
{
    await Console.Error.WriteLineAsync("Usage: dotnet run --file scripts/StartUi.cs -- <rid> <archive>");
    return usageError;
}

var work = Directory.CreateTempSubdirectory("reactivedb-ui-start-");

try
{
    if (UiRelease.IsWindows(runtime))
    {
        await ZipFile.ExtractToDirectoryAsync(archive, work.FullName);
    }
    else
    {
        await using var compressed = File.OpenRead(archive);
        await using var expanded = new GZipStream(compressed, CompressionMode.Decompress);
        await TarFile.ExtractToDirectoryAsync(expanded, work.FullName, overwriteFiles: false);
    }

    if (OperatingSystem.IsMacOS())
    {
        await StartedProgram.VerifyBundleAsync(Path.Combine(work.FullName, UiRelease.GetFolder(runtime)));
    }

    await Console.Out.WriteLineAsync(await StartedProgram.CheckAsync(Path.Combine(work.FullName, UiRelease.GetExecutable(runtime))));
}
finally
{
    await DirectoryCleanup.DeleteAsync(work);
}

return 0;

#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:include ../apps/ReactiveDB.UI/Platform/MacBundle.cs

#:include UiArchive.cs
#:include UiFile.cs
#:include UiRelease.cs

using ReactiveDB.Verification;

const int usageError = 2;

if (args is not [var runtime, var version, var layout, var output] || !UiRelease.Runtimes.Contains(runtime))
{
    await Console.Error.WriteLineAsync("Usage: dotnet run --file scripts/ArchiveUi.cs -- <rid> <version> <PackageUi output directory> <archive directory>");
    return usageError;
}

var files = UiArchive.ReadFolder(Path.Combine(Path.GetFullPath(layout), UiRelease.GetFolder(runtime)), runtime);

var archive = Path.Combine(Directory.CreateDirectory(output).FullName, UiRelease.GetArchive(version, runtime));

UiArchive.Write(archive, files, runtime);

await Console.Out.WriteLineAsync($"Created {archive} with {files.Count} files.");

return 0;

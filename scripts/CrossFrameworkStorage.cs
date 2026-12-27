#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:include StorageExchangeRun.cs
#:include StorageExchangeFiles.cs
#:include StorageExchangeProcess.cs

#:include DirectoryCleanup.cs

using System.Runtime.CompilerServices;
using ReactiveDB.Verification;

const int ExistingPackageArgumentCount = 2;

if (args.Length is not (0 or ExistingPackageArgumentCount))
{
    throw new ArgumentException("Specify no arguments to pack the current source, or an existing package path followed by its expected version.");
}

var root = Directory.CreateTempSubdirectory(StorageExchangeRun.Prefix);

if (root.Parent?.FullName != Path.TrimEndingDirectorySeparator(Path.GetTempPath()) || !root.Name.StartsWith(StorageExchangeRun.Prefix, StringComparison.Ordinal))
{
    throw new InvalidOperationException("Unexpected temporary directory.");
}

try
{
    await new StorageExchangeRun(GetRepository(), root.FullName).RunAsync(args);
}
finally
{
    await ReactiveDB.Verification.DirectoryCleanup.DeleteAsync(root);
}

static string GetRepository([CallerFilePath] string path = "") =>
    Directory.GetParent(path)!.Parent!.FullName;

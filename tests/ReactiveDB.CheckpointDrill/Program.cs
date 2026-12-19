// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.CheckpointDrill;

const int UsageError = 2;

if (args is ["--writer", var phase] && Console.IsInputRedirected && Console.IsOutputRedirected
    && Path.GetFileName(Directory.GetCurrentDirectory()).StartsWith(CheckpointCrashDrill.Prefix, StringComparison.Ordinal))
{
    await CheckpointCrashDrill.WriteAsync(phase).ConfigureAwait(false);
    return UsageError;
}

if (args is ["--large"])
{
    await LargeCheckpointDrill.RunAsync().ConfigureAwait(false);
    return 0;
}

if (args.Length != 0)
{
    await Console.Error.WriteLineAsync("Usage: ReactiveDB.CheckpointDrill [--large]").ConfigureAwait(false);
    return UsageError;
}

await CheckpointCrashDrill.RunAsync().ConfigureAwait(false);

return 0;

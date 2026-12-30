// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CapacityQualification;

const int UsageError = 2;

if (args is not ([] or ["long"] or ["beta"]))
{
    await Console.Error.WriteLineAsync("Usage: CapacitySoak [long|beta]");
    return UsageError;
}

await CapacitySoakRun.RunAsync(args.Length == 0 ? "short" : args[0]);

return 0;

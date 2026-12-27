#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/ReactiveDB/ReactiveDB.csproj
#:include OperationalFixture.cs
#:include OperationalFaults.cs
#:include DirectoryCleanup.cs

using OperationalDrill;

const int UsageError = 2;

if (args.Length != 0)
{
    await Console.Error.WriteLineAsync("Usage: dotnet run --file scripts/OperationalDrills.cs (no arguments)");
    return UsageError;
}

var root = Directory.CreateTempSubdirectory("reactivedb-operational-");

try
{
    var failures = 0;
    foreach (var (name, fault) in OperationalFaults.All)
    {
        try
        {
            await new OperationalFixture(root.FullName, name).RunAsync(fault, CancellationToken.None);
            await Console.Out.WriteLineAsync($"PASS: {name}");
        }
        catch (Exception error)
        {
            failures++;
            await Console.Error.WriteLineAsync($"FAIL: {name}: {error}");
        }
    }

    await Console.Out.WriteLineAsync($"Operational drills: {OperationalFaults.All.Length - failures} passed, {failures} failed.");
    return failures == 0 ? 0 : 1;
}
finally
{
    await ReactiveDB.Verification.DirectoryCleanup.DeleteAsync(root);
}

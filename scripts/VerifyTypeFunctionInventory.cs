// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Text.RegularExpressions;

const string id = "(R15-[A-Z]+(?:-[A-Z]+)*)";

const RegexOptions options = RegexOptions.Multiline | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;

var inventory = new Regex($@"^\| {id} \|", options).Matches(await File.ReadAllTextAsync("docs/TypeFunctionConformanceInventory.md"));

var fixtures = new Regex($"""^\s*\[Arguments\("{id}", """, options).Matches(await File.ReadAllTextAsync("tests/ReactiveDB.Tests/TypeFunctionConformanceTests.cs"));

var rows = new SortedSet<string>(StringComparer.Ordinal);

for (var index = 0; index < inventory.Count; index++)
{
    var match = inventory[index].Groups[1].Value;
    if (!rows.Add(match))
    {
        throw new InvalidDataException($"Duplicate inventory ID: {match}.");
    }
}

var tests = new SortedSet<string>(StringComparer.Ordinal);

for (var index = 0; index < fixtures.Count; index++)
{
    _ = tests.Add(fixtures[index].Groups[1].Value);
}

if (rows.Count == 0 || !rows.SetEquals(tests))
{
    var orphaned = new SortedSet<string>(rows, StringComparer.Ordinal);
    orphaned.ExceptWith(tests);
    tests.ExceptWith(rows);
    throw new InvalidDataException($"Expected matching inventory rows and TUnit arguments. Missing tests: {string.Join(", ", orphaned)}. Missing rows: {string.Join(", ", tests)}.");
}

// A matching ID alone cannot establish a result value or its CLR type.
// Build from the same sources we just read so edits cannot pass against a stale assembly.
var start = new ProcessStartInfo("dotnet") { UseShellExecute = false };

foreach (var argument in new[]
{
    "run", "--project", "tests/ReactiveDB.Tests", "-c", "Release", "-f", "net11.0", "--",
    "--treenode-filter", "/*/*/TypeFunctionConformanceTests/*",
    "--minimum-expected-tests", fixtures.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
})
{
    start.ArgumentList.Add(argument);
}

using var process = Process.Start(start) ?? throw new InvalidOperationException("Cannot start the TUnit inventory fixtures.");

await process.WaitForExitAsync();

if (process.ExitCode != 0)
{
    throw new InvalidDataException($"TUnit inventory verification failed with exit code {process.ExitCode}.");
}

await Console.Out.WriteLineAsync($"Verified {rows.Count} type/function conformance inventory IDs and their TUnit fixtures.");

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

const string id = "(R15-[A-Z]+(?:-[A-Z]+)*)";

const RegexOptions options = RegexOptions.Multiline | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;

var document = await File.ReadAllTextAsync("docs/TypeFunctionConformanceInventory.md");

var links = VerifyLinks(document);

var inventory = new Regex($@"^\| {id} \|", options).Matches(document);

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
    "--minimum-expected-tests", fixtures.Count.ToString(CultureInfo.InvariantCulture),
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

await Console.Out.WriteLineAsync($"Verified {rows.Count} type/function conformance inventory IDs, their TUnit fixtures and {links} line links.");

// A line link must lead to the declaration it names, or to the acceptance criterion of its table row.
static int VerifyLinks(string document)
{
    var link = new Regex(@"\[(?<label>[^\[\]\r\n]+)\]\((?<path>[^)#\s]+)#L(?<line>\d+)\)", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    var criterion = new Regex(@"^\| (?<test>[A-Z]+-\d+) \|", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    var files = new Dictionary<string, string[]>(StringComparer.Ordinal);
    var broken = new List<string>();
    var count = 0;
    foreach (var row in document.Split('\n'))
    {
        var criterionId = criterion.Match(row).Groups["test"].Value;
        for (var match = link.Match(row); match.Success; match = match.NextMatch())
        {
            count++;
            var path = Path.GetFullPath(Path.Combine("docs", match.Groups["path"].Value));
            ref var lines = ref CollectionsMarshal.GetValueRefOrAddDefault(files, path, out _);
            lines ??= File.ReadAllLines(path);
            var line = int.Parse(match.Groups["line"].Value, CultureInfo.InvariantCulture);
            var target = line > 0 && line <= lines.Length ? lines[line - 1].Trim() : string.Empty;
            if (!Leads(target, match.Groups["label"].Value.Trim('`'), criterionId, path.EndsWith(".cs", StringComparison.Ordinal)))
            {
                broken.Add($"{match.Value} leads to '{target}'");
            }
        }
    }

    return broken.Count == 0 ? count : throw new InvalidDataException($"Links that do not lead to the target they name:{Environment.NewLine}{string.Join(Environment.NewLine, broken)}");
}

static bool Leads(string target, string label, string criterion, bool code)
{
    if (label == "§")
    {
        return criterion.Length != 0 && target.Contains($"**{criterion}**", StringComparison.Ordinal);
    }

    // Descriptive labels name no declaration, so their line only has to exist.
    return code && label.AsSpan().IndexOfAny(' ', '.', '-') < 0 ? Declares(target, label) : target.Length != 0;
}

static bool Declares(string target, string label)
{
    if (!target.StartsWith("public ", StringComparison.Ordinal) && !target.StartsWith("internal ", StringComparison.Ordinal) && !target.StartsWith("private ", StringComparison.Ordinal))
    {
        return false;
    }

    var declaration = new Regex(@"(?<name>\w+)\s*(?:[(<]|$)", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    for (var match = declaration.Match(target); match.Success; match = match.NextMatch())
    {
        if (match.Groups["name"].Value == label)
        {
            return true;
        }
    }

    return false;
}

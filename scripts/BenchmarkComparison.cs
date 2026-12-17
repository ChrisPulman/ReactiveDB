// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

const string Dotnet = "dotnet";

const string Comparison = "comparison";

string[] methods = ["CsvQueryBenchmarks.Query", "SqlWriteBenchmarks.Aligned", "OrderedAggregateBenchmarks.OrderedFirst", "JoinBenchmarks.Equality", "JournalGuardBenchmarks.ReplayAsync"];

string[] common = ["run", "--no-build", "--project", "benchmarks/ReactiveDB.Benchmarks", "-c", "Release", "-f", "net10.0", "--"];

if (args is ["--self-test"])
{
    try
    {
        Validate([]);
        throw new InvalidOperationException("Empty reports were accepted.");
    }
    catch (InvalidDataException)
    {
        return;
    }
}

if (args.Length != 0)
{
    throw new ArgumentException("Only --self-test is supported.");
}

if (Directory.Exists(Comparison) && Directory.EnumerateFileSystemEntries(Comparison).GetEnumerator().MoveNext())
{
    throw new InvalidOperationException("Move or remove the previous comparison directory before rerunning.");
}

_ = Directory.CreateDirectory(Comparison);

File.WriteAllText("comparison/commit.txt", Run("git", ["rev-parse", "HEAD"]));

File.WriteAllText("comparison/sdk.txt", Run(Dotnet, ["--info"]));

var cpu = OperatingSystem.IsLinux() ? Run("lscpu", []) : RuntimeInformation.ProcessArchitecture.ToString();

File.WriteAllText("comparison/host.txt", $"{RuntimeInformation.OSDescription}\n{RuntimeInformation.OSArchitecture}\nProcessors: {Environment.ProcessorCount}\n{cpu}");

var filters = new string[methods.Length];

for (var index = 0; index < methods.Length; index++)
{
    filters[index] = $"ReactiveDB.Benchmarks.{methods[index]}";
}

var listing = Run(Dotnet, [.. common, "--list", "flat", "--filter", .. filters]);

File.WriteAllText("comparison/discovery.txt", listing);

foreach (var method in methods)
{
    var matches = 0;

    foreach (var line in listing.Split('\n'))
    {
        if (line.Trim().EndsWith($".{method}", StringComparison.Ordinal))
        {
            matches++;
        }
    }

    if (matches != 1)
    {
        throw new InvalidDataException($"Expected exactly one discovered method: {method}");
    }
}

File.WriteAllText("comparison/run.log", Run(Dotnet, [.. common, "--filter", .. filters, "--job", "short", "--exporters", "markdown", "json", "--artifacts", "comparison/bdn"]));

var reports = Directory.GetFiles("comparison/bdn/results", "*-report-full-compressed.json");

Validate(reports);

File.WriteAllText("comparison/executed.txt", $"Verified measured methods: {methods.Length}\n");

void Validate(string[] reports)
{
    var measured = new HashSet<string>(StringComparer.Ordinal);

    foreach (var report in reports)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(report));
        foreach (var benchmark in document.RootElement.GetProperty("Benchmarks").EnumerateArray())
        {
            if (benchmark.GetProperty("Statistics").ValueKind != JsonValueKind.Object || benchmark.GetProperty("Statistics").GetProperty("N").GetInt32() <= 0)
            {
                throw new InvalidDataException("Benchmark has no measurements.");
            }

            _ = measured.Add($"{benchmark.GetProperty(nameof(Type)).GetString()}.{benchmark.GetProperty("Method").GetString()}");
        }
    }

    foreach (var method in methods)
    {
        if (!measured.Contains(method))
        {
            throw new InvalidDataException($"Missing measured method: {method}");
        }
    }
}

static string Run(string executable, string[] arguments)
{
    var start = new ProcessStartInfo(executable) { RedirectStandardOutput = true, RedirectStandardError = true };

    foreach (var argument in arguments)
    {
        start.ArgumentList.Add(argument);
    }

    using var process = Process.Start(start) ?? throw new InvalidOperationException("Process did not start.");

    var output = process.StandardOutput.ReadToEndAsync();

    var error = process.StandardError.ReadToEndAsync();

    var status = process.WaitForExitStatus();

    Task.WaitAll(output, error);

    if (status.ExitCode != 0)
    {
        throw new InvalidOperationException($"{executable} failed: {error.Result}\n{output.Result}");
    }

    return output.Result;
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

const string Dotnet = "dotnet";

const string Output = "end-to-end";

const string Prefix = "ReactiveDB.Benchmarks.EndToEnd.";

const int Sizes = 2;

string[] methods =
[
    "EndToEndReadBenchmarks.PointReads",
    "EndToEndReadBenchmarks.ConcurrentPointReads",
    "EndToEndReadBenchmarks.RangeRead",
    "EndToEndReadBenchmarks.NonselectiveScan",
    "EndToEndAnalyticsBenchmarks.InnerJoin",
    "EndToEndAnalyticsBenchmarks.LeftJoin",
    "EndToEndAnalyticsBenchmarks.StatusAggregate",
    "EndToEndAnalyticsBenchmarks.RegionJoinAggregate",
    "EndToEndWriteBenchmarks.AppendUpdateDelete",
    "EndToEndRecoveryBenchmarks.ReopenAndScan",
];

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

if (args is not [("net10.0" or "net11.0") and var framework, ("isolated" or "in-process") and var toolchain])
{
    throw new ArgumentException("Usage: dotnet run --file scripts/EndToEndBenchmarks.cs -- <net10.0|net11.0> <isolated|in-process>");
}

if (Directory.Exists(Output) && Directory.EnumerateFileSystemEntries(Output).GetEnumerator().MoveNext())
{
    throw new InvalidOperationException("Move or remove the previous end-to-end directory before rerunning.");
}

_ = Directory.CreateDirectory(Output);

string[] common = ["run", "--no-build", "--project", "benchmarks/ReactiveDB.Benchmarks", "-c", "Release", "-f", framework, "--"];

File.WriteAllText($"{Output}/commit.txt", Run("git", ["rev-parse", "HEAD"]));

File.WriteAllText($"{Output}/sdk.txt", Run(Dotnet, ["--info"]));

var cpu = OperatingSystem.IsLinux() ? Run("lscpu", []) : RuntimeInformation.ProcessArchitecture.ToString();

File.WriteAllText($"{Output}/host.txt", $"{RuntimeInformation.OSDescription}\n{RuntimeInformation.OSArchitecture}\nProcessors: {Environment.ProcessorCount}\nToolchain: {toolchain}\n{cpu}");

File.WriteAllText($"{Output}/manifest.json", Run(Dotnet, [.. common, "--verify-end-to-end"]));

string[] mode = toolchain == "isolated" ? ["--buildTimeout", "1800"] : ["--inProcess"];

File.WriteAllText($"{Output}/run.log", Run(Dotnet, [.. common, "--filter", $"{Prefix}*", "--job", "short", .. mode, "--artifacts", $"{Output}/bdn"]));

Validate(Directory.GetFiles($"{Output}/bdn/results", "*-report-full.json"));

File.WriteAllText($"{Output}/executed.txt", $"Verified measured cases: {methods.Length * Sizes}\n");

void Validate(string[] reports)
{
    var measured = new Dictionary<string, int>(StringComparer.Ordinal);

    foreach (var report in reports)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(report));
        foreach (var benchmark in document.RootElement.GetProperty("Benchmarks").EnumerateArray())
        {
            if (benchmark.GetProperty("Statistics").ValueKind != JsonValueKind.Object || benchmark.GetProperty("Statistics").GetProperty("N").GetInt32() <= 0)
            {
                throw new InvalidDataException($"Benchmark has no measurements: {benchmark.GetProperty("FullName").GetString()}");
            }

            if (!benchmark.TryGetProperty("Memory", out var memory) || memory.GetProperty("BytesAllocatedPerOperation").GetInt64() <= 0)
            {
                throw new InvalidDataException($"Benchmark has no allocation measurement: {benchmark.GetProperty("FullName").GetString()}");
            }

            var key = $"{benchmark.GetProperty(nameof(Type)).GetString()}.{benchmark.GetProperty("Method").GetString()}";
            measured[key] = measured.GetValueOrDefault(key) + 1;
        }
    }

    foreach (var method in methods)
    {
        if (measured.GetValueOrDefault(method) != Sizes)
        {
            throw new InvalidDataException($"Expected {Sizes} measured dataset sizes for {method}.");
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

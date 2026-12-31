#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
#:package TUnit

#:include DirectoryCleanup.cs
#:include ReleasedPackage.cs
#:include DownloadRetryHandler.cs
#:include ApiBaselines.cs
#:include ReleasePackages.cs

using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.CompilerServices;

namespace ReactiveDB.Verification;

/// <summary>Exercises the real local tool against locally packed fixture versions.</summary>
public sealed class TestCheckApi
{
    /// <summary>The explicit file-based application switch.</summary>
    private const string FileOption = "--file";

    /// <summary>Records requests without contacting NuGet.</summary>
    private static readonly BaselineHandler Handler = new();

    /// <summary>Client for the in-memory package service.</summary>
    private static readonly HttpClient Client = new(Handler);

    /// <summary>Accepts additions and rejects removals and signature changes independently on each framework.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task ChecksBothFrameworksAsync()
    {
        const string Configuration = "Release";
        const string Strict = "-warnaserror";
        const int InvalidInputExitCode = 2;
        var directory = Directory.CreateTempSubdirectory("reactivedb-api-fixtures-");
        try
        {
            // Fixture package versions are explicit, even when the temporary directory is under the repository.
            foreach (var import in new[] { "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props" })
            {
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, import), "<Project />");
            }

            var project = Path.Combine(directory.FullName, "Fixture.csproj");
            var source = Path.Combine(directory.FullName, "Contract.cs");
            var script = GetScript();
            await File.WriteAllTextAsync(project, """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFrameworks>net10.0;net11.0</TargetFrameworks>
                    <PackageId>ApiCompatibilityFixture</PackageId>
                    <AssemblyName>ApiCompatibilityFixture</AssemblyName>
                  </PropertyGroup>
                </Project>
                """);
            await WriteContractAsync(source);
            await Assert.That(await RunAsync(directory.FullName, "pack", project, "-c", Configuration, Strict, "-o", "baseline", "-p:PackageVersion=1.0.0")).IsEqualTo(0);
            var baseline = Path.Combine(directory.FullName, "baseline", "ApiCompatibilityFixture.1.0.0.nupkg");
            await WriteContractAsync(source, addMember: true);
            await Assert.That(await RunAsync(directory.FullName, "pack", project, "-c", Configuration, Strict, "-o", "compatible", "-p:PackageVersion=1.1.0")).IsEqualTo(0);
            var compatible = Path.Combine(directory.FullName, "compatible", "ApiCompatibilityFixture.1.1.0.nupkg");
            await Assert.That(await RunAsync(directory.FullName, "run", FileOption, script, "--", baseline, compatible)).IsEqualTo(0);
            await CheckDirectoriesAsync(directory.FullName, script, baseline, compatible);
            foreach (var framework in new[] { "NET10_0", "NET11_0" })
            {
                await WriteContractAsync(source, removeFrom: framework);
                var output = Path.Combine(directory.FullName, framework);
                await Assert.That(await RunAsync(directory.FullName, "pack", project, "-c", Configuration, Strict, "-o", output, "-p:PackageVersion=2.0.0")).IsEqualTo(0);
                await CheckRemovalAsync(directory.FullName, script, baseline, Path.Combine(output, "ApiCompatibilityFixture.2.0.0.nupkg"));
                await WriteContractAsync(source, changeFrom: framework);
                output = Path.Combine(directory.FullName, $"changed-{framework}");
                await Assert.That(await RunAsync(directory.FullName, "pack", project, "-c", Configuration, Strict, "-o", output, "-p:PackageVersion=2.0.0")).IsEqualTo(0);
                await CheckRemovalAsync(directory.FullName, script, baseline, Path.Combine(output, "ApiCompatibilityFixture.2.0.0.nupkg"));
            }

            await Assert.That(await RunAsync(directory.FullName, "run", FileOption, script, "--", baseline, Path.Combine(directory.FullName, "missing.nupkg"))).IsEqualTo(InvalidInputExitCode);
            var malformed = Path.Combine(directory.FullName, "malformed.nupkg");
            await File.WriteAllTextAsync(malformed, "invalid package");
            await Assert.That(await RunAsync(directory.FullName, "run", FileOption, script, "--", baseline, malformed)).IsEqualTo(InvalidInputExitCode);
            await Assert.That(await RunAsync(directory.FullName, "run", FileOption, script, "--")).IsEqualTo(InvalidInputExitCode);
        }
        finally
        {
            await ReactiveDB.Verification.DirectoryCleanup.DeleteAsync(directory);
        }
    }

    /// <summary>Requires an isolated download directory and requests all baselines and rejects a corrupt GitHub asset.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task DownloadsPinnedBaselinesAsync()
    {
        var directory = Directory.CreateTempSubdirectory("reactivedb-api-download-fixtures-");
        try
        {
            await Assert.That(async () => await ApiBaselines.DownloadAsync(directory.FullName, Client)).Throws<InvalidDataException>();
            await Assert.That(ApiBaselines.Version).IsEqualTo("0.1.0-alpha.1");
            await Assert.That(Handler.Requests.Count).IsEqualTo(ReleasePackages.Ids.Length);
            foreach (var id in ReleasePackages.Ids)
            {
                var lower = id.ToLowerInvariant();
                var url = id == "ReactiveDB"
                    ? "https://github.com/ChrisPulman/ReactiveDB/releases/download/v0.1.0-alpha.1/ReactiveDB.0.1.0-alpha.1.nupkg"
                    : $"https://api.nuget.org/v3-flatcontainer/{lower}/{ApiBaselines.Version}/{lower}.{ApiBaselines.Version}.nupkg";
                await Assert.That(Handler.Requests.Contains(url)).IsTrue();
                var path = Path.Combine(directory.FullName, $"{id}.{ApiBaselines.Version}.nupkg");
                if (id == "ReactiveDB")
                {
                    await Assert.That(File.Exists(path)).IsFalse();
                }
                else
                {
                    await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo("fixture");
                }
            }

            await Assert.That(async () => await ApiBaselines.DownloadAsync(directory.FullName, Client)).Throws<InvalidDataException>();
            await Assert.That(Handler.Requests.Count).IsEqualTo(ReleasePackages.Ids.Length);
        }
        finally
        {
            await DirectoryCleanup.DeleteAsync(directory);
        }
    }

    /// <summary>Repeats lost connections and temporary answers, but reports a missing package and a lasting failure.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RepeatsTemporaryDownloadFailuresAsync()
    {
        const string address = "https://example.invalid/package";
        const int recovered = 3;
        await Assert.That(await CountAsync(static attempt => attempt switch
        {
            1 => throw new HttpRequestException("Name lookup failed."),
            < recovered => new(System.Net.HttpStatusCode.ServiceUnavailable),
            _ => new(System.Net.HttpStatusCode.OK),
        })).IsEqualTo((recovered, true));
        await Assert.That(await CountAsync(static _ => new(System.Net.HttpStatusCode.NotFound))).IsEqualTo((1, false));
        await Assert.That(await CountAsync(static _ => new(System.Net.HttpStatusCode.BadGateway))).IsEqualTo((DownloadRetryHandler.Attempts, false));
        await Assert.That(await CountAsync(static _ => throw new HttpRequestException("Offline."))).IsEqualTo((DownloadRetryHandler.Attempts, false));

        static async Task<(int Requests, bool Succeeded)> CountAsync(Func<int, HttpResponseMessage> answer)
        {
            using var transport = new AnswerHandler(answer);
            using var client = new HttpMessageInvoker(new DownloadRetryHandler(transport, TimeSpan.FromMilliseconds(1)));
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, address);
                using var response = await client.SendAsync(request, CancellationToken.None);
                return (transport.Requests, response.IsSuccessStatusCode);
            }
            catch (HttpRequestException)
            {
                return (transport.Requests, false);
            }
        }
    }

    /// <summary>Writes the public contract of one version of the fixture.</summary>
    /// <param name="path">Path of the contract source.</param>
    /// <param name="addMember">Whether to include the compatible addition.</param>
    /// <param name="removeFrom">Preprocessor symbol of the target that loses the original member.</param>
    /// <param name="changeFrom">Preprocessor symbol of the target whose original member changes return type.</param>
    /// <returns>The asynchronous write.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Task WriteContractAsync(string path, bool addMember = false, string? removeFrom = null, string? changeFrom = null) =>
        File.WriteAllTextAsync(
            path,
            $$"""
            // Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
            // Chris Pulman and contributors licenses this file to you under the MIT license.
            // See the LICENSE file in the project root for full license information.

            namespace ApiCompatibilityFixture;

            /// <summary>Represents the public contract used in the compatibility check.</summary>
            public sealed class Contract
            {
            #if {{(removeFrom is null ? "true" : $"!{removeFrom}")}}
            #if {{changeFrom ?? "false"}}
                /// <summary>Reads a value with an incompatible return type.</summary>
                /// <returns>The object hash code.</returns>
                public int Existing() => GetHashCode();
            #else
                /// <summary>Reads a value from the original contract.</summary>
                /// <returns>The name of this type.</returns>
                public string Existing() => GetType().Name;
            #endif
            #endif
            #if {{(addMember ? "true" : "false")}}
                /// <summary>Reads a value from the new member.</summary>
                /// <returns>The object hash code.</returns>
                public int Added() => GetHashCode();
            #endif
            }

            """);

    /// <summary>Finds the sibling check script.</summary>
    /// <param name="source">The source location.</param>
    /// <returns>The script path.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string GetScript([CallerFilePath] string source = "") => Path.Combine(Path.GetDirectoryName(source)!, "CheckApi.cs");

    /// <summary>Requires all shipping baselines, compares all packages, and reports each incompatible package.</summary>
    /// <param name="directory">The working directory.</param>
    /// <param name="script">The checker source.</param>
    /// <param name="earlier">The package with the smaller contract.</param>
    /// <param name="later">The package with an added member.</param>
    /// <returns>The asynchronous assertions.</returns>
    private static async Task CheckDirectoriesAsync(string directory, string script, string earlier, string later)
    {
        const int InvalidInputExitCode = 2;
        const string Absent = "ReactiveDB.Http";
        var baselines = Directory.CreateDirectory(Path.Combine(directory, "baselines")).FullName;
        var candidates = Directory.CreateDirectory(Path.Combine(directory, "candidates")).FullName;
        foreach (var id in ReleasePackages.Ids)
        {
            await RenameAsync(later, candidates, id);
        }

        string[] arguments = ["run", FileOption, script, "--", "--directories", baselines, candidates];
        var (exitCode, output) = await CaptureAsync(directory, arguments);
        await Assert.That(exitCode).IsEqualTo(InvalidInputExitCode);
        foreach (var id in ReleasePackages.Ids)
        {
            await Assert.That(output).Contains($"Required baseline package {id} is missing.");
        }

        foreach (var id in ReleasePackages.Ids)
        {
            await RenameAsync(earlier, baselines, id);
        }

        (exitCode, output) = await CaptureAsync(directory, arguments);
        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(output).Contains($"{ReleasePackages.Ids.Length} packages compared, 0 incompatible, 0 missing required packages.");
        foreach (var id in ReleasePackages.Ids)
        {
            await Assert.That(output).Contains($"COMPATIBLE: {id}.1.0.0.nupkg");
        }

        string[] incompatible = [Absent, "ReactiveDB.Paged", "ReactiveDB.Browser", "ReactiveDB.Sync"];
        foreach (var id in incompatible)
        {
            File.Delete(Path.Combine(baselines, $"{id}.1.0.0.nupkg"));
            await RenameAsync(later, baselines, id);
            File.Delete(Path.Combine(candidates, $"{id}.1.0.0.nupkg"));
            await RenameAsync(earlier, candidates, id);
        }

        (exitCode, output) = await CaptureAsync(directory, arguments);
        await Assert.That(exitCode).IsEqualTo(1);
        await Assert.That(output).Contains("CP0002");
        await Assert.That(output).Contains($"{ReleasePackages.Ids.Length} packages compared, {incompatible.Length} incompatible");
        foreach (var id in incompatible)
        {
            await Assert.That(output).Contains($"INCOMPATIBLE: {id}.1.0.0.nupkg");
        }

        File.Delete(Path.Combine(candidates, $"{Absent}.1.0.0.nupkg"));
        (exitCode, output) = await CaptureAsync(directory, arguments);
        await Assert.That(exitCode).IsEqualTo(InvalidInputExitCode);
        await Assert.That(output).Contains($"Candidate package {Absent} is missing.");
    }

    /// <summary>Copies a fixture package under another identity.</summary>
    /// <param name="package">The fixture package.</param>
    /// <param name="directory">The destination directory.</param>
    /// <param name="id">The new package ID.</param>
    /// <returns>The asynchronous copy.</returns>
    private static async Task RenameAsync(string package, string directory, string id)
    {
        const string Specification = "ApiCompatibilityFixture.nuspec";
        var path = Path.Combine(directory, $"{id}.1.0.0.nupkg");
        File.Copy(package, path);
        await using var archive = await ZipFile.OpenAsync(path, ZipArchiveMode.Update);
        var entry = archive.GetEntry(Specification)!;
        string text;
        using (var reader = new StreamReader(await entry.OpenAsync()))
        {
            text = await reader.ReadToEndAsync();
        }

        entry.Delete();
        await using var writer = new StreamWriter(await archive.CreateEntry($"{id}.nuspec").OpenAsync());
        await writer.WriteAsync(text.Replace("<id>ApiCompatibilityFixture</id>", $"<id>{id}</id>", StringComparison.Ordinal));
    }

    /// <summary>Requires a genuine removed-member diagnostic from the tool.</summary>
    /// <param name="directory">The working directory.</param>
    /// <param name="script">The checker source.</param>
    /// <param name="baseline">The baseline package.</param>
    /// <param name="candidate">The incompatible package.</param>
    /// <returns>The asynchronous assertion.</returns>
    private static async Task CheckRemovalAsync(string directory, string script, string baseline, string candidate)
    {
        var (exitCode, output) = await CaptureAsync(directory, "run", FileOption, script, "--", baseline, candidate);
        await Assert.That(exitCode).IsEqualTo(1);
        await Assert.That(output).Contains("CP0002");
    }

    /// <summary>Executes dotnet and captures both output streams.</summary>
    /// <param name="directory">The working directory.</param>
    /// <param name="arguments">The dotnet arguments.</param>
    /// <returns>The normal exit code and the output.</returns>
    /// <exception cref="InvalidOperationException">The child cannot start.</exception>
    private static async Task<(int ExitCode, string Output)> CaptureAsync(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet", arguments) { WorkingDirectory = directory, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Unable to start dotnet.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        var status = await process.WaitForExitStatusAsync();
        await Assert.That(status.Signal).IsNull();
        await Assert.That(status.Canceled).IsFalse();
        return (status.ExitCode, (await output) + (await error));
    }

    /// <summary>Executes dotnet with argument boundaries preserved.</summary>
    /// <param name="directory">The working directory.</param>
    /// <param name="arguments">The dotnet arguments.</param>
    /// <returns>The child exit code.</returns>
    /// <exception cref="InvalidOperationException">The child cannot start.</exception>
    private static async Task<int> RunAsync(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, UseShellExecute = false };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Unable to start dotnet.");
        var status = await process.WaitForExitStatusAsync();
        return status.Signal is not null || status.Canceled ? 1 : status.ExitCode;
    }

    /// <summary>Records requests without accessing any external package service.</summary>
    private sealed class BaselineHandler : HttpMessageHandler
    {
        /// <summary>Gets the requested package addresses.</summary>
        internal List<string> Requests { get; } = [];

        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("fixture") });
        }
    }

    /// <summary>Counts requests and gives a scripted answer to each.</summary>
    /// <param name="answer">Creates the answer for the number of the request.</param>
    private sealed class AnswerHandler(Func<int, HttpResponseMessage> answer) : HttpMessageHandler
    {
        /// <summary>Gets the number of requests.</summary>
        internal int Requests { get; private set; }

        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            return Task.FromResult(answer(Requests));
        }
    }
}

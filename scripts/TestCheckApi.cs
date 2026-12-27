#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
#:package TUnit

#:include DirectoryCleanup.cs

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace ReactiveDB.Verification;

/// <summary>Exercises the real local tool against locally packed fixture versions.</summary>
public sealed class TestCheckApi
{
    /// <summary>The explicit file-based application switch.</summary>
    private const string FileOption = "--file";

    /// <summary>Accepts additions and rejects removals independently on each framework.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task ChecksBothFrameworksAsync()
    {
        const string Configuration = "Release";
        const int InvalidInputExitCode = 2;
        var directory = Directory.CreateTempSubdirectory("reactivedb-api-fixtures-");
        try
        {
            var project = Path.Combine(directory.FullName, "Fixture.csproj");
            var source = Path.Combine(directory.FullName, "Fixture.cs");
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
            await File.WriteAllTextAsync(source, "public class Contract { public void Existing() {} }");
            await Assert.That(await RunAsync(directory.FullName, "pack", project, "-c", Configuration, "-o", "baseline", "-p:PackageVersion=1.0.0")).IsEqualTo(0);
            var baseline = Path.Combine(directory.FullName, "baseline", "ApiCompatibilityFixture.1.0.0.nupkg");
            await File.WriteAllTextAsync(source, "public class Contract { public void Existing() {} public void Added() {} }");
            await Assert.That(await RunAsync(directory.FullName, "pack", project, "-c", Configuration, "-o", "compatible", "-p:PackageVersion=1.1.0")).IsEqualTo(0);
            var compatible = Path.Combine(directory.FullName, "compatible", "ApiCompatibilityFixture.1.1.0.nupkg");
            await Assert.That(await RunAsync(directory.FullName, "run", FileOption, script, "--", baseline, compatible)).IsEqualTo(0);
            foreach (var framework in new[] { "NET10_0", "NET11_0" })
            {
                await File.WriteAllTextAsync(source, $"public class Contract {{\n#if !{framework}\npublic void Existing() {{}}\n#endif\n}}");
                var output = Path.Combine(directory.FullName, framework);
                await Assert.That(await RunAsync(directory.FullName, "pack", project, "-c", Configuration, "-o", output, "-p:PackageVersion=2.0.0")).IsEqualTo(0);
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

    /// <summary>Finds the sibling check script.</summary>
    /// <param name="source">The source location.</param>
    /// <returns>The script path.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string GetScript([CallerFilePath] string source = "") => Path.Combine(Path.GetDirectoryName(source)!, "CheckApi.cs");

    /// <summary>Requires a genuine removed-member diagnostic from the tool.</summary>
    /// <param name="directory">The working directory.</param>
    /// <param name="script">The checker source.</param>
    /// <param name="baseline">The baseline package.</param>
    /// <param name="candidate">The incompatible package.</param>
    /// <returns>The asynchronous assertion.</returns>
    /// <exception cref="InvalidOperationException">The child cannot start.</exception>
    private static async Task CheckRemovalAsync(string directory, string script, string baseline, string candidate)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in new[] { "run", FileOption, script, "--", baseline, candidate })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Unable to start dotnet.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        var status = await process.WaitForExitStatusAsync();
        await Assert.That(status.Signal).IsNull();
        await Assert.That(status.Canceled).IsFalse();
        await Assert.That(status.ExitCode).IsEqualTo(1);
        await Assert.That((await output) + (await error)).Contains("CP0002");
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
}

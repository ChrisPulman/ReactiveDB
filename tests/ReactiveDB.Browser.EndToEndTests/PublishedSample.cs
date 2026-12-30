// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using TUnit.Core.Interfaces;

namespace ReactiveDB.Browser.EndToEndTests;

/// <summary>Publishes the browser sample once for all tests.</summary>
[DebuggerDisplay("{WebRoot}")]
public sealed class PublishedSample : IAsyncInitializer, IAsyncDisposable
{
    /// <summary>Owned output directory.</summary>
    private readonly DirectoryInfo _output = Directory.CreateTempSubdirectory("reactivedb-browser-");

    /// <summary>Gets a checkpoint of an early release.</summary>
    internal static string LegacyCheckpoint => Path.Combine(FindRepository(), "tests", "ReactiveDB.Tests", "Fixtures", "LegacyR08", "legacy.dbrx");

    /// <summary>Gets the static files of the sample.</summary>
    internal string WebRoot => Path.Combine(_output.FullName, "wwwroot");

    /// <inheritdoc/>
    public async Task InitializeAsync()
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = FindRepository(), RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in new[] { "publish", "samples/BrowserStorage", "-f", "net10.0", "-c", "Release", "-warnaserror", "-p:CompressionEnabled=false", "-o", _output.FullName })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"The sample was not published.\n{output}\n{await errors}");
        }
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        _output.Delete(true);
        return ValueTask.CompletedTask;
    }

    /// <summary>Finds the repository above the test output.</summary>
    /// <returns>Absolute path.</returns>
    /// <exception cref="DirectoryNotFoundException">The tests run outside the repository.</exception>
    private static string FindRepository()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ReactiveDB.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Run the tests from the repository.");
    }
}

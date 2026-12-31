// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Release = (string Version, string PackageHash);

namespace ReactiveDB.Verification;

/// <summary>Builds and runs the isolated Native AOT consumer for a pinned release.</summary>
internal static class ReleasedConsumer
{
    /// <summary>Restores the exact release into an isolated cache and publishes a Native AOT reader.</summary>
    /// <param name="root">Working directory.</param>
    /// <param name="cache">Isolated NuGet cache.</param>
    /// <param name="framework">Target framework.</param>
    /// <param name="release">Version and archive digest.</param>
    /// <returns>Path to the published executable.</returns>
    /// <exception cref="InvalidDataException">The archive digest differs from the pin.</exception>
    internal static async Task<string> PublishAsync(string root, string cache, string framework, Release release)
    {
        var consumer = Directory.CreateDirectory(Path.Combine(root, "consumer")).FullName;
        var output = Path.Combine(root, "native");
        var project = Path.Combine(consumer, "ReleasedReader.csproj");
        var config = Path.Combine(consumer, "NuGet.Config");
        var feed = Directory.CreateDirectory(Path.Combine(consumer, "release")).FullName;
        await ReleasedPackage.DownloadAsync(feed, release.Version, release.PackageHash);
        await WriteConsumerAsync(consumer, project, config, framework, release);
        const string host = "dotnet";
        const string runtime = "--use-current-runtime";
        _ = await RunAsync(host, "restore", project, "--configfile", config, "--packages", cache, runtime);
        var installed = await File.ReadAllBytesAsync(Path.Combine(cache, "reactivedb", release.Version, $"reactivedb.{release.Version}.nupkg"));
        var packageHash = SHA256.HashData(installed);
        if (!CryptographicOperations.FixedTimeEquals(packageHash, Convert.FromHexString(release.PackageHash)))
        {
            throw new InvalidDataException($"Restored ReactiveDB {release.Version} does not match its pinned SHA-256.");
        }

        _ = await RunAsync(host, "publish", project, "--disable-build-servers", "--no-restore", "-c", "Release", runtime, "-o", output);
        return Path.Combine(output, OperatingSystem.IsWindows() ? "ReleasedReader.exe" : "ReleasedReader");
    }

    /// <summary>Runs a separate process and requires a zero exit code.</summary>
    /// <param name="executable">Program path or command name.</param>
    /// <param name="arguments">Individual command arguments.</param>
    /// <returns>Standard output from the process.</returns>
    /// <exception cref="InvalidOperationException">The process failed to start or finish successfully.</exception>
    internal static async Task<string> RunAsync(string executable, params string[] arguments)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true };
        start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException($"Unable to start {executable}.");
        var output = await process.StandardOutput.ReadToEndAsync();
    #if NET11_0_OR_GREATER
        var status = await process.WaitForExitStatusAsync();
        var failed = status.Signal is not null || status.Canceled || status.ExitCode != 0;
    #else
        await process.WaitForExitAsync();
        var status = process.ExitCode;
        var failed = status != 0;
    #endif
        if (failed)
        {
            await Console.Out.WriteLineAsync(output);
            throw new InvalidOperationException($"{Path.GetFileName(executable)} {string.Join(' ', arguments)} failed with status {status}.");
        }

        return output;
    }

    /// <summary>Writes the isolated project and NuGet configuration.</summary>
    /// <param name="consumer">Project directory.</param>
    /// <param name="project">Project file.</param>
    /// <param name="config">NuGet configuration file.</param>
    /// <param name="framework">Target framework.</param>
    /// <param name="release">Pinned release.</param>
    /// <returns>File write completion.</returns>
    private static async Task WriteConsumerAsync(string consumer, string project, string config, string framework, Release release)
    {
        foreach (var blocker in new[] { "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props" })
        {
            await File.WriteAllTextAsync(Path.Combine(consumer, blocker), "<Project />");
        }

        await File.WriteAllTextAsync(project, $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>{framework}</TargetFramework>
                <OutputType>Exe</OutputType>
                <PublishAot>true</PublishAot>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
                <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="ReactiveDB" Version="[{release.Version}]" />
              </ItemGroup>
            </Project>
            """);
        await File.WriteAllTextAsync(config, """
            <configuration>
              <packageSources>
                <clear />
                <add key="release" value="./release" />
                <add key="nuget" value="https://api.nuget.org/v3/index.json" />
              </packageSources>
              <packageSourceMapping>
                <packageSource key="release"><package pattern="ReactiveDB" /></packageSource>
                <packageSource key="nuget"><package pattern="*" /></packageSource>
              </packageSourceMapping>
            </configuration>
            """);
        await WriteConsumerSourceAsync(consumer);
    }

    /// <summary>Writes the reader and both capture scenarios.</summary>
    /// <param name="consumer">Project directory.</param>
    /// <returns>File write completion.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Task WriteConsumerSourceAsync(string consumer) =>
        File.WriteAllTextAsync(Path.Combine(consumer, "Program.cs"), """
            using ReactiveDB;

            if (args is [var path, "--write"])
            {
                await using var writer = await DatabaseFile.OpenAsync(path, new DatabaseSchema(), CancellationToken.None);
                await writer.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, name TEXT)", CancellationToken.None);
                await writer.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'checkpoint')", CancellationToken.None);
                await writer.CheckpointPagedAsync(CancellationToken.None);
                await writer.ExecuteSqlAsync("INSERT INTO items VALUES (2, 'journal')", CancellationToken.None);
            }

            if (args is [var catalog, "--write-catalog"])
            {
                await using var writer = await DatabaseFile.OpenAsync(catalog, new DatabaseSchema(), CancellationToken.None);
                foreach (var sql in new[]
                {
                    "CREATE SCHEMA s",
                    "CREATE MACRO twice(x) AS x * 2",
                    "CREATE SEQUENCE q START 10",
                    "CREATE TABLE items (id INTEGER PRIMARY KEY, name TEXT)",
                    "CREATE UNIQUE INDEX items_name ON items(name)",
                    "CREATE TABLE child (id INTEGER PRIMARY KEY, item INTEGER REFERENCES items(id), CHECK (id > 0))",
                    "CREATE VIEW v AS SELECT id, name FROM items WHERE id > 0",
                    "CREATE TABLE types (i BIGINT PRIMARY KEY, h HUGEINT, u UBIGINT, d DECIMAL(38,18), f DOUBLE, " +
                        "t TIMESTAMP, da DATE, b BLOB, l INTEGER[], g UUID, iv INTERVAL, tz TIMESTAMPTZ, j JSON, bo BOOLEAN)",
                    "INSERT INTO items VALUES (1, 'checkpoint')",
                    "INSERT INTO types VALUES (9223372036854775807, '170141183460469231731687303715884105727'::HUGEINT, '18446744073709551615'::UBIGINT, " +
                        "1234567890.123456789012345678, 0.1, TIMESTAMP '2024-02-29 23:59:59.123456', DATE '0001-01-01', from_hex('00FF'), " +
                        "[1, NULL, 3], '00112233-4455-6677-8899-aabbccddeeff', INTERVAL '1 month 2 days', " +
                        "TIMESTAMPTZ '2024-03-31 01:30:00+00', '{\"a\":9007199254740993}', true)",
                    "INSERT INTO types (i) VALUES (1)",
                })
                {
                    await writer.ExecuteSqlAsync(sql, CancellationToken.None);
                }

                await writer.CheckpointFormat3Async(CancellationToken.None);
                await writer.ExecuteSqlAsync("INSERT INTO items SELECT nextval('q'), 'journal'", CancellationToken.None);
            }

            await using var database = await DatabaseFile.OpenAsync(args[0], new DatabaseSchema(), CancellationToken.None);
            var rows = new List<string>();
            await foreach (var row in database.Current.QuerySql("SELECT id, name FROM items ORDER BY id", CancellationToken.None))
            {
                rows.Add($"{row["id"]}:{row["name"]}");
            }

            Console.WriteLine($"version={database.Current.Version};rows={string.Join(',', rows)}");
            return 0;
            """);
}

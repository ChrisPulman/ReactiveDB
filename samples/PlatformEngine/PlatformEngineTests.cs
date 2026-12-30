// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ReactiveDB;

namespace PlatformEngine;

/// <summary>Qualifies native 64-bit hosts using the same durable engine as applications.</summary>
public sealed class PlatformEngineTests
{
    /// <summary>Linux hardware profiles understood by this harness.</summary>
    private static readonly string[] LinuxProfiles = ["rhel", "fedora", "raspberrypi", "embedded"];

    /// <summary>Rejects 32-bit or emulated processes and verifies the requested native host.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task Host_MatchesNative64BitTarget() => Qualification.RunAsync(static async deadline =>
        {
            deadline.Step("checking native architecture");
            await Assert.That(Environment.Is64BitOperatingSystem).IsTrue();
            await Assert.That(Environment.Is64BitProcess).IsTrue();
            await Assert.That(RuntimeInformation.ProcessArchitecture).IsEqualTo(RuntimeInformation.OSArchitecture);
            await Assert.That(RuntimeInformation.ProcessArchitecture is Architecture.X64 or Architecture.Arm64).IsTrue();
            await Assert.That(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() || OperatingSystem.IsLinux()).IsTrue();
            var expected = Environment.GetEnvironmentVariable("REACTIVEDB_EXPECT_ARCH");
            if (expected is not null)
            {
                await Assert.That(RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()).IsEqualTo(expected);
            }

            var expectedOs = Environment.GetEnvironmentVariable("REACTIVEDB_EXPECT_OS");
            if (expectedOs is null)
            {
                return;
            }

            var actual = "linux";
            if (OperatingSystem.IsWindows())
            {
                actual = "windows";
            }
            else if (OperatingSystem.IsMacOS())
            {
                actual = "macos";
            }

            await Assert.That(actual).IsEqualTo(expectedOs);
        });

    /// <summary>Checks the registered hardware profile against independently observed host metadata.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task Host_MatchesHardwareProfile() => Qualification.RunAsync(static async deadline =>
        {
            deadline.Step("checking hardware profile");
            var profile = Environment.GetEnvironmentVariable("REACTIVEDB_EXPECT_PROFILE");
            if (profile is null)
            {
                return;
            }

            if (profile is "windows10" or "windows11" or "windowsserver")
            {
                deadline.Step("checking Windows installation type");
                await VerifyWindowsAsync(profile);
                return;
            }

            await Assert.That(OperatingSystem.IsLinux()).IsTrue();
            deadline.Step("reading OS release");
            var release = await File.ReadAllTextAsync("/etc/os-release", deadline.Token);
            var id = ReadDistributionId(release);
            if (profile is "rhel" or "fedora")
            {
                await Assert.That(id).IsEqualTo(profile);
            }

            if (profile == "raspberrypi")
            {
                await Assert.That(RuntimeInformation.ProcessArchitecture).IsEqualTo(Architecture.Arm64);
                await Assert.That(id is "raspbian" or "debian").IsTrue();
                deadline.Step("reading hardware model");
                var model = await File.ReadAllTextAsync("/proc/device-tree/model", deadline.Token);
                await Assert.That(model.StartsWith("Raspberry Pi", StringComparison.Ordinal)).IsTrue();
            }

            await Assert.That(LinuxProfiles).Contains(profile);
        });

    /// <summary>Publishes a reactive durable commit, recovers its journal, checkpoints, and reopens again.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task DatabaseFile_CommitAndCheckpoint_RecoverReactiveRows() => Qualification.RunInDirectoryAsync("reactivedb-platform-", static async (deadline, directory) =>
        {
            const int second = 2;
            var path = Path.Combine(directory, "platform.dbrx");
            var table = new TableDefinition<int, int>("readings", static value => value);
            var schema = new DatabaseSchema().Register(table, PlatformJsonContext.Default.Int32Array);
            deadline.Step("opening database");
            await using (var database = await DatabaseFile.OpenAsync(path, schema, deadline.Token))
            {
                await using var watch = database.WatchAsync(deadline.Token).GetAsyncEnumerator();
                deadline.Step("reading initial snapshot");
                await Assert.That(await watch.MoveNextAsync()).IsTrue();
                var version = watch.Current.Version;
                deadline.Step("committing transaction");
                _ = await database.WriteAsync(
                    async (transaction, token) =>
                    {
                        deadline.Step("inserting rows");
                        _ = await transaction.Create(table).InsertAsync([1, second], token);
                        deadline.Step("publishing transaction");
                    },
                    deadline.Token);
                deadline.Step("reading committed snapshot");
                await Assert.That(await watch.MoveNextAsync()).IsTrue();
                await Assert.That(watch.Current.Version).IsEqualTo(version + 1);
                await Assert.That(watch.Current.Open(table).Current.Rows.Count).IsEqualTo(second);
                deadline.Step("disposing watch and database");
            }

            deadline.Step("recovering journal");
            await using (var recovered = await DatabaseFile.OpenAsync(path, schema, deadline.Token))
            {
                await Assert.That(recovered.Current.Open(table).Current.Rows[1]).IsEqualTo(1);
                await Assert.That(recovered.Current.Open(table).Current.Rows[second]).IsEqualTo(second);
                deadline.Step("checkpointing recovered journal");
                await recovered.CheckpointFormat3Async(deadline.Token);
                deadline.Step("disposing recovered database");
            }

            deadline.Step("reopening checkpoint");
            await using var checkpoint = await DatabaseFile.OpenAsync(path, schema, deadline.Token);
            await Assert.That(checkpoint.Current.Open(table).Current.Rows.Count).IsEqualTo(second);
            await Assert.That(checkpoint.Current.Open(table).Current.Rows[second]).IsEqualTo(second);
            deadline.Step("disposing reopened database");
        });

    /// <summary>Reads the exact distribution identifier without interpreting shell syntax.</summary>
    /// <param name="release">The operating system release file.</param>
    /// <returns>The distribution identifier.</returns>
    private static string ReadDistributionId(string release)
    {
        const int prefixLength = 3;
        foreach (var line in release.Split('\n'))
        {
            if (line.StartsWith("ID=", StringComparison.Ordinal))
            {
                return line[prefixLength..].Trim('"', '\r');
            }
        }

        return string.Empty;
    }

    /// <summary>Checks Windows product role as well as desktop release builds.</summary>
    /// <param name="profile">The requested qualification profile.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    private static async Task VerifyWindowsAsync(string profile)
    {
        await Assert.That(OperatingSystem.IsWindows()).IsTrue();
        await Assert.That(RuntimeInformation.ProcessArchitecture).IsEqualTo(Architecture.X64);
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var role = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "InstallationType", null) as string;
        if (profile == "windowsserver")
        {
            await Assert.That(role is "Server" or "Server Core").IsTrue();
            return;
        }

        await Assert.That(role).IsEqualTo("Client");
        const int firstWindows11Build = 22_000;
        var windows11 = Environment.OSVersion.Version.Build >= firstWindows11Build;
        await Assert.That(windows11).IsEqualTo(profile == "windows11");
    }
}

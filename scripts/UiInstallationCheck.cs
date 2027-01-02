// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.Versioning;

namespace ReactiveDB.Verification;

/// <summary>Installs, upgrades, starts and removes the application, and checks the computer after each step.</summary>
/// <param name="installation">The installers.</param>
/// <param name="version">The version of the tested installer.</param>
/// <param name="files">The files of the released archive.</param>
/// <param name="folder">The folder in the archive.</param>
[SupportedOSPlatform("windows")]
internal sealed class UiInstallationCheck(UiInstallation installation, string version, List<UiFile> files, string folder)
{
    /// <summary>A database of the user in the installation folder.</summary>
    private const string Database = "mine.dbrx";

    /// <summary>The files that the installation must have.</summary>
    private readonly Dictionary<string, byte[]> _files =
        new(files.ConvertAll(file => KeyValuePair.Create(file.Name[(folder.Length + 1)..], file.Content)), StringComparer.Ordinal);

    /// <summary>Upgrades an older version while it runs, refuses to go back, and removes everything after the application has updated itself.</summary>
    /// <returns>A task that completes after all checks.</returns>
    internal async Task UpgradeRunningAsync()
    {
        const int fatalError = 1603;
        await UiInstallation.PhaseAsync("Prepare a clean installation with automatic updates disabled", static async token =>
        {
            UiInstallation.RequireRemoved();
            var association = UiWindowsAssociationProbe.ReadAssociation();
            UiInstallation.Require(association.IsUnassociated, $"The runner must start with an unassociated .dbrx extension. Found {association}.");

            // A stable version would otherwise install a newer public release when it closes.
            _ = Directory.CreateDirectory(Path.GetDirectoryName(UiInstallation.Settings)!);
            await File.WriteAllTextAsync(UiInstallation.Settings, """{ "AutomaticUpdates": false }""", token);
        });

        await InstallOlderAsync();
        await UiInstallation.CheckApplicationAsync(installation.Installer);

        await ReportAsync("upgraded the running application");
        await UiInstallation.RunAsync("Reject downgrade to the older version", "/i", installation.Older, fatalError);
        await ReportAsync("refused an older version");
        await StartAndEndAsync();
        await UiInstallation.PhaseAsync("Simulate an application update", UiInstallation.SimulateUpdateAsync);
        await UiInstallation.RunAsync("Uninstall after a self-update", "/x", installation.Installer);
        UiInstallation.RequireRemoved();
        await Console.Out.WriteLineAsync("Removed everything after an update of the application itself.");
    }

    /// <summary>Upgrades a version that has updated itself, then removes it but keeps the files of the user.</summary>
    /// <returns>A task that completes after all checks.</returns>
    internal async Task UpgradeUpdatedAsync()
    {
        await InstallOlderAsync();
        await UiInstallation.PhaseAsync("Simulate an application update", UiInstallation.SimulateUpdateAsync);
        await UiInstallation.RunAsync("Upgrade the self-updated application", "/i", installation.Installer);
        await ReportAsync("replaced an application that had updated itself");
        await StartAndEndAsync();

        using var fixture = new UiAssociationFixture();
        await UiInstallation.PhaseAsync("Create two ReactiveDB databases for shell activation", fixture.CreateAsync);
        await CheckShellOpenAsync(fixture.First, fixture.Second);

        var database = Path.Combine(UiInstallation.Folder, Database);
        await UiInstallation.PhaseAsync("Create a user database before removal", token => File.WriteAllTextAsync(database, Database, token));
        await UiInstallation.RunAsync("Uninstall with a user database", "/x", installation.Installer);
        await UiInstallation.PhaseAsync("Verify shell association and database files after uninstall", async token =>
        {
            UiInstallation.RequireRemoved(Database);
            UiInstallation.Require(File.Exists(UiInstallation.Settings), "The settings of the user are gone.");
            var association = UiWindowsAssociationProbe.ReadAssociation();
            UiInstallation.Require(association.IsUnassociated, $"The .dbrx association was not removed. Found {association}.");
            UiInstallation.Require(UiWindowsAssociationProbe.ProcessIds().Length == 0, "A ReactiveDB process remains after uninstall.");
            await fixture.RequireUnchangedAsync(token);
            await UiInstallation.LogAsync($"HOST-06 uninstall: .dbrx handler cleared, no ReactiveDB process, and both databases byte-for-byte unchanged ('{fixture.First}', '{fixture.Second}')");
        });

        File.Delete(database);
        Directory.Delete(UiInstallation.Folder);
        await Console.Out.WriteLineAsync("Removed the application and kept the files of the user.");
    }

    /// <summary>Opens two documents through the registered shell verb and checks the original window.</summary>
    /// <param name="first">First database path.</param>
    /// <param name="second">Second database path.</param>
    /// <returns>Completion after the window closes.</returns>
    private static async Task CheckShellOpenAsync(string first, string second)
    {
        await UiInstallation.PhaseAsync("Verify the effective Windows .dbrx registration after first start", static async _ =>
        {
            var path = Path.Combine(UiInstallation.Folder, UiInstallation.Program);
            var association = UiWindowsAssociationProbe.ReadAssociation();
            UiInstallation.Require(association.IsRegisteredFor(path), $"Windows did not resolve .dbrx to the installed application on this clean profile. Found {association}.");
            UiInstallation.Require(UiWindowsAssociationProbe.ProcessIds().Length == 0, "The cold shell open requires all ReactiveDB processes to be closed.");
            await UiInstallation.LogAsync($"HOST-06 registration: sole ProgID {UiAssociationEvidence.ProgramId}, no UserChoice, effective open executable '{path}'");
        });

        Process? primary = null;
        long window = 0;
        try
        {
            await UiInstallation.PhaseAsync("Shell open the first database with ReactiveDB closed", async token =>
            {
                await UiWindowsAssociationProbe.OpenAsync(first, token);
                var ids = UiWindowsAssociationProbe.ProcessIds();
                UiInstallation.Require(ids is [_], $"The cold shell open started {ids.Length} ReactiveDB processes instead of one.");
                primary = Process.GetProcessById(ids[0]);
                window = await WaitForSourcesAsync(primary, 0, [first], token);

                // Windows does not know the program of a process that has just started. It does when the window is open.
                var expected = Path.Combine(UiInstallation.Folder, UiInstallation.Program);
                var actual = primary.MainModule?.FileName;
                UiInstallation.Require(string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase), $"The shell launched '{actual}' instead of '{expected}'.");
                await UiInstallation.LogAsync($"HOST-06 cold shell open: one process {primary.Id}, window 0x{window:X}, one source '{first}'");
            });

            await UiInstallation.PhaseAsync("Shell open the second database in the running window", async token =>
            {
                await UiWindowsAssociationProbe.OpenAsync(second, token);
                _ = await WaitForSourcesAsync(primary!, window, [first, second], token);
                await UiInstallation.LogAsync($"HOST-06 warm shell open: one process {primary!.Id}, same window 0x{window:X}, one source each for '{first}' and '{second}'");
            });

            await UiInstallation.PhaseAsync("Close the shell-opened application", async token =>
            {
                UiInstallation.Require(primary!.CloseMainWindow(), "The shell-opened window cannot be closed.");
                var status = await primary.WaitForExitStatusAsync(token);
                token.ThrowIfCancellationRequested();
                UiInstallation.Require(status is { ExitCode: 0, Signal: null, Canceled: false }, $"The shell-opened application exited with {status}.");
            });
        }
        finally
        {
            if (primary is not null)
            {
                using (primary)
                {
                    await UiInstallation.StopAsync(primary);
                }
            }
        }
    }

    /// <summary>Observes asynchronous UI readiness after a single shell launch.</summary>
    /// <param name="process">The original shell process.</param>
    /// <param name="window">Its previously observed window, or zero at startup.</param>
    /// <param name="paths">The expected database paths.</param>
    /// <param name="token">The phase deadline.</param>
    /// <returns>The verified main window handle.</returns>
    /// <exception cref="InvalidOperationException">The window observation stopped unexpectedly.</exception>
    private static async Task<long> WaitForSourcesAsync(Process process, long window, string[] paths, CancellationToken token)
    {
        using var timer = new PeriodicTimer(UiInstallation.Step);
        UiShellOpenEvidence? observed = null;
        try
        {
            do
            {
                observed = await UiWindowsAssociationProbe.ReadOpenAsync(process, token);
                if (observed.Matches(process.Id, window, paths))
                {
                    return observed.Window;
                }
            }
            while (await timer.WaitForNextTickAsync(token));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested && observed is not null)
        {
            await UiInstallation.LogAsync(
                $"HOST-06 last observation: processes [{string.Join(", ", observed.Processes)}], window 0x{observed.Window:X}, "
                + $"paths [{string.Join(", ", observed.Paths)}], Explorer rows [{string.Join("; ", observed.Sources)}]");
            throw;
        }

        throw new InvalidOperationException("The window observation stopped before the expected sources appeared.");
    }

    /// <summary>Installs the older package without the two legal files.</summary>
    /// <returns>A task that completes after the check.</returns>
    private async Task InstallOlderAsync()
    {
        await UiInstallation.RunAsync("Install the older version", "/i", installation.Older);
        UiInstallation.Require(File.Exists(Path.Combine(UiInstallation.Folder, UiInstaller.OlderFile)), "The older package is not installed.");
        UiInstallation.Require(
            !File.Exists(Path.Combine(UiInstallation.Folder, "LICENSE")) && !File.Exists(Path.Combine(UiInstallation.Folder, "THIRD-PARTY-NOTICES.txt")),
            "The older package unexpectedly contains the new legal files.");
        await Console.Out.WriteLineAsync($"Installed {UiInstaller.OlderVersion}.");
    }

    /// <summary>Starts the installed application and closes it like a user.</summary>
    /// <returns>A task that completes after the end.</returns>
    private async Task StartAndEndAsync()
    {
        await UiInstallation.CheckApplicationAsync();
        await ReportAsync("started and closed the application");
    }

    /// <summary>Requires the tested package and reports the step.</summary>
    /// <param name="step">What happened before.</param>
    /// <returns>A task that completes after the check.</returns>
    private async Task ReportAsync(string step)
    {
        await UiInstallation.PhaseAsync($"Verify files and registration after we {step}", token => UiInstallation.RequireInstalledAsync(version, _files, token));
        await Console.Out.WriteLineAsync($"{version}: {step}. All {_files.Count} files and the registration are right.");
    }
}

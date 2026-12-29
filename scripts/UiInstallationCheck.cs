// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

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
        UiInstallation.RequireRemoved();

        // A stable version would otherwise install a newer public release when it closes.
        _ = Directory.CreateDirectory(Path.GetDirectoryName(UiInstallation.Settings)!);
        await File.WriteAllTextAsync(UiInstallation.Settings, """{ "AutomaticUpdates": false }""");
        await InstallOlderAsync();
        using (var running = await UiInstallation.StartAsync())
        {
            await UiInstallation.RunAsync("/i", installation.Installer);
            await UiInstallation.RequireEndedAsync(running);
        }

        await ReportAsync("upgraded the running application");
        await UiInstallation.RunAsync("/i", installation.Older, fatalError);
        await ReportAsync("refused an older version");
        await StartAndEndAsync();
        await UiInstallation.SimulateUpdateAsync();
        await UiInstallation.RunAsync("/x", installation.Installer);
        UiInstallation.RequireRemoved();
        await Console.Out.WriteLineAsync("Removed everything after an update of the application itself.");
    }

    /// <summary>Upgrades a version that has updated itself, then removes it but keeps the files of the user.</summary>
    /// <returns>A task that completes after all checks.</returns>
    internal async Task UpgradeUpdatedAsync()
    {
        await InstallOlderAsync();
        await UiInstallation.SimulateUpdateAsync();
        await UiInstallation.RunAsync("/i", installation.Installer);
        await ReportAsync("replaced an application that had updated itself");
        await StartAndEndAsync();

        var database = Path.Combine(UiInstallation.Folder, Database);
        await File.WriteAllTextAsync(database, Database);
        await UiInstallation.RunAsync("/x", installation.Installer);
        UiInstallation.RequireRemoved(Database);
        UiInstallation.Require(File.Exists(UiInstallation.Settings), "The settings of the user are gone.");
        File.Delete(database);
        Directory.Delete(UiInstallation.Folder);
        await Console.Out.WriteLineAsync("Removed the application and kept the files of the user.");
    }

    /// <summary>Installs the older package, which has one more file.</summary>
    /// <returns>A task that completes after the check.</returns>
    private async Task InstallOlderAsync()
    {
        await UiInstallation.RunAsync("/i", installation.Older);
        UiInstallation.Require(File.Exists(Path.Combine(UiInstallation.Folder, UiInstaller.OlderFile)), "The older package is not installed.");
        await Console.Out.WriteLineAsync($"Installed {UiInstaller.OlderVersion}.");
    }

    /// <summary>Starts the installed application and closes it like a user.</summary>
    /// <returns>A task that completes after the end.</returns>
    private async Task StartAndEndAsync()
    {
        using (var process = await UiInstallation.StartAsync())
        {
            UiInstallation.Require(process.CloseMainWindow(), "The window of the application cannot be closed.");
            await UiInstallation.RequireEndedAsync(process);
        }

        await ReportAsync("started and closed the application");
    }

    /// <summary>Requires the tested package and reports the step.</summary>
    /// <param name="step">What happened before.</param>
    /// <returns>A task that completes after the check.</returns>
    private async Task ReportAsync(string step)
    {
        await UiInstallation.RequireInstalledAsync(version, _files);
        await Console.Out.WriteLineAsync($"{version}: {step}. All {_files.Count} files and the registration are right.");
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views.Sources;

namespace ReactiveDB.UI.Features.Sources;

/// <summary>Helps when the files of a database are damaged. The damaged files are never changed.</summary>
internal static class RecoveryDialog
{
    /// <summary>Command of another feature that writes a backup to a new database.</summary>
    private const string RestoreCommand = "restore-backup";

    /// <summary>Version field.</summary>
    private const string Version = "version";

    /// <summary>File field.</summary>
    private const string Target = "file";

    /// <summary>Offers ways to continue until one was used or the user stops.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="path">Full path of the damaged database.</param>
    /// <param name="reason">Explanation of the damage.</param>
    /// <param name="isLate">Whether the user has continued with something else while the database was opened.</param>
    /// <returns>Whether to try to open the database again.</returns>
    internal static async Task<bool> AskAsync(AppShell shell, string path, string reason, bool isLate)
    {
        var name = Path.GetFileName(path);
        var text = $"{reason} Your files stay as they are, whatever you choose.";
        while (true)
        {
            var choices = new List<ChoiceItem>
            {
                new("Recover an earlier version", "Finds the newest version that can still be read and saves it as a new database.", RecoveryStep.Recover),
                new("Check the files", "Shows which versions can be read. This does not repair anything.", RecoveryStep.Check),
                new("Try again", "Choose this after you replaced or repaired the files.", RecoveryStep.Retry),
            };
            if (shell.Commands.Find(RestoreCommand) is not null)
            {
                choices.Insert(1, new("Restore a backup…", "Writes a backup to a new database.", RecoveryStep.Restore));
            }

            var answer = await ChoiceDialog.AskAsync(shell, $"{name} is damaged", text, "Continue", choices, isLate: isLate);
            if (answer?.Value is RecoveryStep.Retry)
            {
                return true;
            }

            var inputs = shell.Inputs;
            if (await RunAsync(shell, path, answer?.Value as RecoveryStep?) is not { } result)
            {
                return false;
            }

            (text, isLate) = (result, shell.Interrupts(inputs));
        }
    }

    /// <summary>Runs a chosen step.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="path">Full path of the damaged database.</param>
    /// <param name="step">Step, or null when the user canceled.</param>
    /// <returns>A result to show above the choices, or null when the user is done.</returns>
    private static async Task<string?> RunAsync(AppShell shell, string path, RecoveryStep? step)
    {
        switch (step)
        {
            case RecoveryStep.Recover:
            {
                return await RecoverAsync(shell, path);
            }

            case RecoveryStep.Check:
            {
                return await CheckAsync(shell, path);
            }

            case RecoveryStep.Restore:
            {
                await shell.Commands.RunAsync(RestoreCommand);
                return null;
            }

            default:
            {
                return null;
            }
        }
    }

    /// <summary>Tells which versions can be read.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="path">Full path of the damaged database.</param>
    /// <returns>The result, or null when the user canceled.</returns>
    private static async Task<string?> CheckAsync(AppShell shell, string path)
    {
        if (await FindAsync(shell, path) is not { } found)
        {
            return null;
        }

        var (readable, lost) = found;
        if (readable.Count == 0)
        {
            return $"No version of {Path.GetFileName(path)} can be read, because the database file itself is damaged. Restore a backup.";
        }

        if (lost == 0)
        {
            return $"Every version of {Path.GetFileName(path)} can be read. The newest one is {Describe(readable[0])}. Try again to open it.";
        }

        var missing = lost == 1 ? "the latest one is lost" : $"the latest {lost:N0} are lost";
        return $"{StatusText.Count(readable.Count, "version")} can be read, and {missing}. The newest readable version is {Describe(readable[0])}.";
    }

    /// <summary>Saves a readable version as a new database and opens it.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="path">Full path of the damaged database.</param>
    /// <returns>An explanation when nothing can be recovered, or null when the user is done.</returns>
    private static async Task<string?> RecoverAsync(AppShell shell, string path)
    {
        if (await FindAsync(shell, path) is not { } found)
        {
            return null;
        }

        if (found.Readable.Count == 0)
        {
            return $"No version of {Path.GetFileName(path)} can be read, because the database file itself is damaged. Restore a backup.";
        }

        var versions = new List<FormChoice>(found.Readable.Count);
        foreach (var version in found.Readable)
        {
            versions.Add(new(Describe(version), version));
        }

        var destination = string.Empty;
        var form = new FormSpec($"Recover {Path.GetFileName(path)}", "Recover", [
            FormField.Choice(Version, "Version to recover", [.. versions]) with
            {
                Help = found.Lost == 1 ? "The latest version is damaged and cannot be recovered." : $"The latest {found.Lost:N0} versions are damaged and cannot be recovered.",
            },
            FormField.SaveFile(Target, "New database file", ("ReactiveDB database", [SourceFactory.DatabaseExtension])) with { Default = NewFile.Beside(path, "recovered"), IsRequired = true },
        ])
        {
            Loss = WorkRequest.Repeat,
            Text = "The recovered version is written to a new file, which opens afterwards. The damaged files are kept.",
            Submit = async (values, progress, token) =>
            {
                destination = NewFile.Checked(values.Text(Target), SourceFactory.DatabaseExtension);
                await DatabaseRecovery.RecoverAsync(path, values.Choice<DatabaseVersion>(Version)!.Version, destination, new TextProgress(progress), token).ConfigureAwait(false);
            },
        };
        if (await FormDialog.ShowAsync(shell, form) is not null)
        {
            _ = await shell.Sources.OpenPathAsync(destination);
        }

        return null;
    }

    /// <summary>Finds the versions that can be read.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="path">Full path of the damaged database.</param>
    /// <returns>Readable versions and the number of lost ones, or null after a failure.</returns>
    private static async Task<(IReadOnlyList<DatabaseVersion> Readable, int Lost)?> FindAsync(AppShell shell, string path)
    {
        var (succeeded, found) = await shell.Work.RunAsync(
            new($"Checking {Path.GetFileName(path)}"),
            (progress, token) => DatabaseRecovery.FindAsync(path, new TextProgress(progress), token));
        return succeeded ? found : null;
    }

    /// <summary>Describes a version.</summary>
    /// <param name="version">Version.</param>
    /// <returns>Its number and time.</returns>
    private static string Describe(DatabaseVersion version) => $"version {version.Version:N0} from {version.Saved.ToLocalTime():g}";
}

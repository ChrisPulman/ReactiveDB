// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features.Sources;

/// <summary>Creates and copies database files.</summary>
internal static class DatabaseForms
{
    /// <summary>File field.</summary>
    private const string Target = "file";

    /// <summary>Format field.</summary>
    private const string Format = "format";

    /// <summary>Extension of new SQLite databases.</summary>
    private const string SqliteExtension = ".db";

    /// <summary>Open field.</summary>
    private const string Opens = "open";

    /// <summary>Creates a ReactiveDB database at a chosen place and opens it.</summary>
    /// <param name="shell">Application.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task CreateDatabaseAsync(AppShell shell)
    {
        NativeSession? session = null;
        var form = new FormSpec("New ReactiveDB database", "Create", [
            FormField.SaveFile(Target, "Database file", ("ReactiveDB database", [SourceFactory.DatabaseExtension])) with
            {
                Default = NewFile.InDocuments("database", SourceFactory.DatabaseExtension),
                IsRequired = true,
            },
            FormField.Choice(
                Format,
                "Storage format",
                new("Compact", CheckpointFormat.Compact, "Smallest file"),
                new("Paged (4 KiB)", CheckpointFormat.Paged, "A checksum for every page"),
                new("Incremental (16 KiB)", CheckpointFormat.Incremental, "Writes only changed parts")) with
            {
                Help = "Compact suits most databases. Choose 'Incremental' for a large database that changes often. You can convert it later.",
            },
        ])
        {
            Submit = async (values, progress, token) =>
            {
                var path = NewFile.Checked(values.Text(Target), SourceFactory.DatabaseExtension);
                progress.Report(new("Creating the file"));
                session = await SourceFactory.OpenDatabaseAsync(path, new NativeOpenOptions { Create = true }, token).ConfigureAwait(false);
                if (values.Choice<CheckpointFormat>(Format) is var format and not CheckpointFormat.Compact)
                {
                    await NativeMaintenance.ConvertAsync(session.Store, format, new TextProgress(progress), token).ConfigureAwait(false);
                }
            },
        };
        var inputs = shell.Inputs;
        var created = await FormDialog.ShowAsync(shell, form) is not null;
        await FinishAsync(shell, session, created, inputs);
    }

    /// <summary>Creates a SQLite database at a chosen place and opens it.</summary>
    /// <param name="shell">Application.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task CreateSqliteAsync(AppShell shell)
    {
        IDataSession? session = null;
        var form = new FormSpec("New SQLite database", "Create", [
            FormField.SaveFile(Target, "Database file", ("SQLite database", [.. SourceFactory.SqliteExtensions])) with
            {
                Default = NewFile.InDocuments("database", SqliteExtension),
                IsRequired = true,
            },
        ])
        {
            Submit = async (values, _, token) =>
            {
                var path = NewFile.Checked(values.Text(Target), SqliteExtension);
                session = await SourceFactory.OpenSqliteAsync(path, true, token).ConfigureAwait(false);
            },
        };
        var inputs = shell.Inputs;
        var created = await FormDialog.ShowAsync(shell, form) is not null;
        await FinishAsync(shell, session, created, inputs);
    }

    /// <summary>Writes a copy of an open database to a new file.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Open database.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task SaveCopyAsync(AppShell shell, NativeSession session)
    {
        var destination = string.Empty;
        var form = new FormSpec($"Save a copy of {session.Name}", "Save copy", [
            FormField.SaveFile(Target, "New database file", ("ReactiveDB database", [SourceFactory.DatabaseExtension])) with
            {
                Default = SourceList.IsMemory(session)
                    ? NewFile.InDocuments(session.Name, SourceFactory.DatabaseExtension)
                    : NewFile.Beside(session.IsCopy ? Path.Combine(session.WorkingFolder ?? string.Empty, Path.GetFileName(session.Store.Path)!) : session.Location, "copy"),
                IsRequired = true,
            },
            FormField.Check(Opens, "Open the copy afterwards"),
        ])
        {
            Loss = WorkRequest.Repeat,
            Text = "The copy has everything that is stored now. You can continue to work while it is written.",
            Submit = async (values, progress, token) =>
            {
                destination = NewFile.Checked(values.Text(Target), SourceFactory.DatabaseExtension);
                await NativeMaintenance.BackUpAsync(session.Store, destination, new TextProgress(progress), token).ConfigureAwait(false);
            },
        };
        var inputs = shell.Inputs;
        if (await FormDialog.ShowAsync(shell, form) is not { } answer)
        {
            return;
        }

        shell.Settings.Update(current => current.WithoutEditors(destination));
        shell.Work.Report($"Saved a copy as {destination}.");

        // Whoever has closed the dialog before the copy was complete is doing something else now.
        if (answer.Flag(Opens) && !shell.Interrupts(inputs))
        {
            _ = await shell.Sources.OpenPathAsync(destination);
        }
    }

    /// <summary>Shows a created database. A dialog closed while it was working must not leave an open file behind.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Created database, or null.</param>
    /// <param name="created">Whether the dialog succeeded.</param>
    /// <param name="inputs">Number of keys and clicks before the dialog was shown. The user can close it before the database is complete.</param>
    /// <returns>Completion after the database is shown or closed.</returns>
    private static async Task FinishAsync(AppShell shell, IDataSession? session, bool created, long inputs)
    {
        if (session is null)
        {
            return;
        }

        if (!created)
        {
            await session.DisposeAsync();
            return;
        }

        // Unsaved editors of an earlier file at this place do not belong to the new one.
        shell.Settings.Update(current => current.WithoutEditors(session.Location));
        await shell.Sources.AddAsync(session, new(string.Empty, session.Location), inputs);
    }
}

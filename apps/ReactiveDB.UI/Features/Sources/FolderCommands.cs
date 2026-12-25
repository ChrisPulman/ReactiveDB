// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Hub;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Sources;

namespace ReactiveDB.UI.Features.Sources;

/// <summary>Controls which files the queries of a database can use.</summary>
/// <param name="shell">Application.</param>
/// <param name="memory">Remembered folders.</param>
internal sealed class FolderCommands(AppShell shell, SourceMemory memory)
{
    /// <summary>Position after the commands that protect the source.</summary>
    private const int LaterOrder = 13;

    /// <summary>Text above the fields.</summary>
    private const string Explanation =
        "Queries can read and write files only in this folder and the folders in it. Write names relative to it, for example SELECT * FROM read_csv('sales.csv').";

    /// <summary>Folder field.</summary>
    private const string Target = "folder";

    /// <summary>Field that remembers the folder.</summary>
    private const string Keeps = "keeps";

    /// <summary>Registers the command.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Register() => shell.Commands.Register(
        new AppCommand("working-folder", "Working folder…", CommandGroup.Sources, target => ChangeAsync(target.Source.Name, EngineOf(target.Source)!))
        {
            Order = LaterOrder,
            Tip = "Choose the folder whose files queries can read and write",
            NeedsSource = true,
            Accepts = static session => EngineOf(session) is not null,
            Places = CommandPlaces.SourceMenu,
        });

    /// <summary>Finds the database that runs the queries of a source.</summary>
    /// <param name="session">Source.</param>
    /// <returns>The database, or null when another program runs the queries.</returns>
    private static NativeSession? EngineOf(IDataSession? session) => (session as HubSession)?.Engine ?? session as NativeSession;

    /// <summary>Asks for the folder.</summary>
    /// <param name="name">Name of the source.</param>
    /// <param name="session">Database that runs the queries.</param>
    /// <returns>Completion after the change.</returns>
    private async Task ChangeAsync(string name, NativeSession session)
    {
        var path = session.IsCopy ? null : session.Store.Path;
        var form = new FormSpec($"Working folder of {name}", "Apply", [
            FormField.Folder(Target, "Folder") with
            {
                Default = session.WorkingFolder ?? string.Empty,
                Help = "Leave it empty to stop queries from using files.",
                Validate = static values => values.Text(Target) is { Length: > 0 } folder && !Directory.Exists(folder) ? "This folder does not exist." : null,
            },
            FormField.Check(Keeps, $"Use it again when {name} opens", path is not null) with { IsVisible = _ => path is not null },
        ]) { Text = Explanation };
        if (await FormDialog.ShowAsync(shell, form) is not { } values)
        {
            return;
        }

        var folder = values.Text(Target) is { Length: > 0 } text ? Path.GetFullPath(text) : null;
        session.WorkingFolder = folder;
        if (path is not null && values.Flag(Keeps))
        {
            // The folder of the database is what it uses without a remembered one.
            var kept = folder == NativeStore.Root(path) ? null : folder ?? string.Empty;
            memory.Update(path, record => record with { WorkingFolder = kept });
        }

        shell.Work.Report(folder is null ? $"Queries in {name} cannot use files." : $"Queries in {name} can use the files in {folder}.");
    }
}

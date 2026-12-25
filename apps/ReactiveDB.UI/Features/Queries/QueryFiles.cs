// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Stored;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Queries;

/// <summary>Opens and saves SQL files.</summary>
/// <param name="shell">Application.</param>
/// <param name="pages">Opens editors.</param>
/// <param name="saved">Queries with a name.</param>
internal sealed class QueryFiles(AppShell shell, QueryPages pages, SavedQueries saved)
{
    /// <summary>Command that opens an empty database in memory.</summary>
    private const string NewMemory = "new-memory";

    /// <summary>Name of the file type.</summary>
    private const string TypeName = "SQL script";

    /// <summary>Chooses and opens a file.</summary>
    /// <returns>Completion of opening.</returns>
    internal async Task ChooseAsync()
    {
        if (await shell.Files.OpenAsync("Open a SQL file", [(TypeName, [SqlFile.Extension])]) is { } path)
        {
            _ = await OpenAsync(path);
        }
    }

    /// <summary>Opens a file from the command line, a drop or a dialog.</summary>
    /// <param name="path">Local path.</param>
    /// <returns>Whether the path is a SQL file.</returns>
    internal async Task<bool> OpenAsync(string path)
    {
        if (!SqlFile.Matches(path))
        {
            return false;
        }

        var name = Path.GetFileName(path);
        var (succeeded, content) = await shell.Work.RunAsync($"Opening {name}", token => SqlFile.ReadAsync(path, token));
        if (succeeded && await ChooseSourceAsync(name) is { } session)
        {
            var page = pages.OpenStored(session, name, content.Text, editor => editor.File?.Path == content.File.Path);
            page.File ??= content.File;
        }

        return true;
    }

    /// <summary>Saves an editor to its file or its named query, and asks for a file when it has neither.</summary>
    /// <param name="page">Editor.</param>
    /// <returns>Whether it was saved.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task<bool> SaveAsync(QueryPage page) => Queue(page, StoreAsync);

    /// <summary>Saves an editor to a chosen file.</summary>
    /// <param name="page">Editor.</param>
    /// <returns>Whether it was saved.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task<bool> SaveAsAsync(QueryPage page) => Queue(page, ChooseTargetAsync);

    /// <summary>Saves an editor after its earlier saves, so that an older text never replaces a newer one.</summary>
    /// <param name="page">Editor.</param>
    /// <param name="save">Saves the text that the editor has then.</param>
    /// <returns>Whether it was saved.</returns>
    private static Task<bool> Queue(QueryPage page, Func<QueryPage, Task<bool>> save)
    {
        var saving = SaveAfterAsync(page.Saving);
        page.Saving = saving;
        return saving;

        async Task<bool> SaveAfterAsync(Task earlier)
        {
            await earlier.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
            return !page.IsClosed && await save(page);
        }
    }

    /// <summary>Saves an editor to its file or its named query, and asks for a file when it has neither.</summary>
    /// <param name="page">Editor.</param>
    /// <returns>Whether it was saved.</returns>
    private async Task<bool> StoreAsync(QueryPage page)
    {
        if (page.Stored is { } query)
        {
            var version = page.Version;
            page.Stored = await saved.ChangeAsync(query, query with { Sql = page.Sql });
            page.MarkSaved(version);
            shell.Work.Report($"Saved the query {query.Path}.");
            return true;
        }

        if (page.File is not { } file)
        {
            return await ChooseTargetAsync(page);
        }

        var name = Path.GetFileName(file.Path);
        var isReplaced = !await Task.Run(file.IsChangedOutside) || await shell.Dialogs.ConfirmAsync(
            $"Replace {name}?",
            $"Another program changed {file.Path} after this editor opened it. Saving removes those changes.",
            "Replace file",
            true);
        return isReplaced && await WriteAsync(page, file);
    }

    /// <summary>Asks for a file and saves an editor to it.</summary>
    /// <param name="page">Editor.</param>
    /// <returns>Whether it was saved.</returns>
    private async Task<bool> ChooseTargetAsync(QueryPage page)
    {
        var name = Path.GetFileNameWithoutExtension(page.File?.Path ?? page.Title.Value.Text);
        return await shell.Files.SaveAsync("Save SQL", name, (TypeName, SqlFile.Extension)) is { } path && await WriteAsync(page, new(path, default));
    }

    /// <summary>Writes the text of an editor on a worker thread.</summary>
    /// <param name="page">Editor.</param>
    /// <param name="file">Destination.</param>
    /// <returns>Whether it was written.</returns>
    private async Task<bool> WriteAsync(QueryPage page, SqlFile file)
    {
        var text = page.Query.Editor.Buffer.Text;
        var version = page.Version;
        var sql = page.Sql;
        var name = Path.GetFileName(file.Path);
        var (succeeded, written) = await shell.Work.RunAsync($"Saving {name}", token => file.WriteAsync(sql.ReplaceLineEndings(text.FileEnding), token));
        if (!succeeded)
        {
            return false;
        }

        if (!page.IsClosed)
        {
            page.File = written;
            page.Stored = null;
            page.Title.Value = page.Title.Value with { Text = name };
            page.MarkSaved(version);
        }

        shell.Work.Report($"Saved {file.Path}.");
        return true;
    }

    /// <summary>Finds the source for a script. A new database in memory is used when nothing is open.</summary>
    /// <param name="name">File name.</param>
    /// <returns>The source, or null when the user canceled.</returns>
    private async Task<IDataSession?> ChooseSourceAsync(string name)
    {
        if (shell.Target.Session is { } session)
        {
            return session;
        }

        if (shell.Sources.Items.Count == 0)
        {
            await shell.Commands.RunAsync(NewMemory);
            return shell.Sources.Items is [.., var created] ? created : null;
        }

        return shell.Sources.Items is [var only] ? only : await SourcePicker.ChooseAsync(shell, $"Open {name}", shell.Sources.Items);
    }
}

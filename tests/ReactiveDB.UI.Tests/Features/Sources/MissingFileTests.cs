// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Features.Tables;
using ReactiveDB.UI.Tests.Features.Transfer;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Features.Sources;

/// <summary>Checks what the application says when the file of an open database was deleted, moved or renamed.</summary>
public sealed class MissingFileTests
{
    /// <summary>Statements that create the table.</summary>
    private const string Script = "CREATE TABLE goods (id INTEGER PRIMARY KEY, name VARCHAR(20)); INSERT INTO goods VALUES (1, 'tea'), (2, 'rice')";

    /// <summary>File of the database.</summary>
    private const string DatabaseName = "shop.dbrx";

    /// <summary>SQLite file.</summary>
    private const string FileName = "shop.sqlite";

    /// <summary>Table of the page.</summary>
    private const string Goods = "goods";

    /// <summary>Notice of a page.</summary>
    private const string Gone = "no longer exists";

    /// <summary>Button that keeps the changes.</summary>
    private const string SaveBoth = "Save, then save a copy…";

    /// <summary>The page says that the file is gone, the next save asks first, and the copy has the changes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DeletedDatabaseIsCopied() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var (path, copy) = (directory.File(DatabaseName), directory.File("rescued.dbrx"));
        await CreateAsync(path);
        var session = (await view.Shell.Sources.OpenPathAsync(path))!;
        var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, Goods, "main"));
        await Assert.That(view.Shell.Pages.Notice.Text).IsEmpty();

        File.Delete(path);
        await Interface.UntilAsync(() => view.Shell.Pages.Notice.Text.Contains(Gone, StringComparison.Ordinal));
        await Assert.That(LayoutCheck.Problems(view)).IsEmpty();
        Change(page);
        await Interface.UntilAsync(() => FormKeys.Shows(view, Gone));
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen && !page.Rows.IsSaving);
        await Assert.That(page.Rows.HasChanges).IsTrue();

        page.Press(PhysicalKey.S, RawInputModifiers.Control);
        await Interface.UntilAsync(() => FormKeys.Shows(view, Gone));
        Interface.Click(view.Shell.Dialogs, SaveBoth);
        await Interface.UntilAsync(() => FormKeys.Shows(view, "New database file"));
        await Assert.That(page.Message).IsEqualTo("Kept 1 change of goods in the open database only, because its file no longer exists. Save a copy to keep the changes.");
        FormKeys.Enter(view, "New database file", copy);
        Interface.Click(view.Shell.Dialogs, "Save copy");
        await Interface.UntilAsync(() => page.Message.Contains(copy, StringComparison.Ordinal));
        await using var saved = await SourceFactory.OpenPathAsync(copy, CancellationToken.None);
        await Assert.That(await TablePage.ReadAsync(saved, "SELECT name FROM goods ORDER BY id")).IsEqualTo("coffee rice");
    });

    /// <summary>The notice disappears when the file is back, and it belongs only to the pages of its database.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NoticeFollowsTheFile() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var (path, other) = (directory.File(DatabaseName), directory.File("moved.dbrx"));
        await CreateAsync(path);
        var first = await TablePage.OpenAsync(view, (await view.Shell.Sources.OpenPathAsync(path))!, new(CatalogKind.Table, Goods, "main"));
        var firstPage = view.Shell.Pages.Current!;
        _ = await TablePage.OpenAsync(view, await TablePage.CreateAsync(Script), new(CatalogKind.Table, Goods, "main"));
        File.Move(path, other);
        await Interface.UntilAsync(() => first.Message.Contains(Gone, StringComparison.Ordinal));
        await Assert.That(view.Shell.Pages.Notice.Text).IsEmpty();
        view.Shell.Pages.Activate(firstPage);
        await Assert.That(view.Shell.Pages.Notice.Text).Contains(DatabaseName);
        File.Move(other, path);
        await Interface.UntilAsync(() => view.Shell.Pages.Notice.Text.Length == 0);
    });

    /// <summary>SQLite refuses changes to a deleted file. That is said before the save, the changes stay on the page, and a backup has the stored rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DeletedSqliteFileIsReported() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var (path, copy) = (directory.File(FileName), directory.File("rescued.sqlite"));
        var page = await OpenFileAsync(view, path);
        if (OperatingSystem.IsWindows())
        {
            // Windows protects the file while SQLite has it open, so nothing has to be rescued.
            await Assert.That(() => File.Delete(path)).Throws<IOException>();
            return;
        }

        File.Delete(path);
        await SaveCopyAsync(view, page, copy);
        await Interface.UntilAsync(() => page.Message.Contains(copy, StringComparison.Ordinal));
        await Assert.That(page.Rows.HasChanges).IsTrue();
        await Assert.That(File.Exists(path)).IsFalse();
        await using var saved = await SourceFactory.OpenPathAsync(copy, CancellationToken.None);
        await Assert.That(await TablePage.ReadAsync(saved, "SELECT name FROM goods ORDER BY id")).IsEqualTo("tea rice");
    });

    /// <summary>SQLite closes an unused file after some minutes. When it is deleted after that, a copy fails with an explanation, no file is left, and the page keeps the changes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DeletedUnusedSqliteFileIsReported() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var (path, copy) = (directory.File(FileName), directory.File("rescued.sqlite"));
        var page = await OpenFileAsync(view, path);
        await ProviderConnection.ClearPoolAsync(ProviderDialect.Sqlite, ProviderText.Sqlite(path, false));
        File.Delete(path);
        await SaveCopyAsync(view, page, copy);
        await Interface.UntilAsync(() => page.Message.Contains("The database file cannot be opened.", StringComparison.Ordinal));
        await Assert.That(page.Rows.HasChanges).IsTrue();
        await Assert.That(File.Exists(path) || File.Exists(copy)).IsFalse();
    });

    /// <summary>Creates a SQLite file and shows its table.</summary>
    /// <param name="view">View.</param>
    /// <param name="path">File.</param>
    /// <returns>Page of the table.</returns>
    private static async Task<TablePage> OpenFileAsync(MainView view, string path)
    {
        var session = await SourceFactory.OpenSqliteAsync(path, true, CancellationToken.None);
        _ = await session.ExecuteAsync(Script, CancellationToken.None);
        return await TablePage.OpenAsync(view, session, new(CatalogKind.Table, Goods));
    }

    /// <summary>Saves a change without the file and accepts the offer to write a copy.</summary>
    /// <param name="view">View.</param>
    /// <param name="page">Page.</param>
    /// <param name="copy">File of the copy.</param>
    /// <returns>Completion after the copy was started.</returns>
    private static async Task SaveCopyAsync(MainView view, TablePage page, string copy)
    {
        await Interface.UntilAsync(() => view.Shell.Pages.Notice.Text.Contains("Save a copy now.", StringComparison.Ordinal));
        Change(page);
        await Interface.UntilAsync(() => FormKeys.Shows(view, "The changes to shop.sqlite cannot be saved"));
        Interface.Click(view.Shell.Dialogs, "Save a copy…");
        await Interface.UntilAsync(() => FormKeys.Shows(view, "Back up shop.sqlite"));
        FormKeys.Enter(view, nameof(File), copy);
        Interface.Click(view.Shell.Dialogs, "Back up");
    }

    /// <summary>Changes a name and saves it.</summary>
    /// <param name="page">Page.</param>
    private static void Change(TablePage page)
    {
        page.Select(0, "name");
        page.Type("coffee");
        page.Press(PhysicalKey.Enter);
        page.Press(PhysicalKey.S, RawInputModifiers.Control);
    }

    /// <summary>Creates a database file with the table.</summary>
    /// <param name="path">File.</param>
    /// <returns>Completion after the file is closed.</returns>
    private static async Task CreateAsync(string path)
    {
        await using var session = await SourceFactory.OpenDatabaseAsync(path, true, CancellationToken.None);
        _ = await session.ExecuteAsync(Script, CancellationToken.None);
    }
}

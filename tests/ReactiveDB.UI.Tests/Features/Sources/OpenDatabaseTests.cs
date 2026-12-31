// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.AccessControl;
using System.Security.Principal;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Features.Sources;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Features.Transfer;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Sources;

namespace ReactiveDB.UI.Tests.Features.Sources;

/// <summary>Opens, creates and copies ReactiveDB files with the keyboard.</summary>
public sealed class OpenDatabaseTests
{
    /// <summary>Name of the test database.</summary>
    private const string Name = "shop.dbrx";

    /// <summary>Choice that opens a database in a temporary private directory.</summary>
    private const string OpenCopy = "Open a private copy";

    /// <summary>Content that no program reads.</summary>
    private const string Damaged = "damaged";

    /// <summary>Counts the rows of the test table.</summary>
    private const string Count = "SELECT count(*) FROM items";

    /// <summary>Rows of the test table.</summary>
    private const int Rows = 4;

    /// <summary>A database that another program uses opens as a private copy, which leaves nothing behind.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UsedDatabaseOpensAsCopy() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var path = directory.File(Name);
        await DatabaseSamples.CreateAsync(path, Rows);
        await using var owner = await Task.Run(() => SourceFactory.OpenDatabaseAsync(path, false, CancellationToken.None));
        var opening = view.Shell.Sources.OpenPathAsync(path);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        await Assert.That(LayoutCheck.Problems(view)).IsEmpty();
        await Assert.That(Interface.Find<ChoiceList>(view).Selected!.Title).IsEqualTo(OpenCopy);
        await Interface.SubmitAsync(view.Shell.Dialogs);
        _ = await opening;
        var copy = (NativeSession)view.Shell.Sources.Items[0];
        await Assert.That(copy.Name).IsEqualTo("shop.dbrx (copy)");
        await Assert.That(copy.IsReadOnly).IsTrue();
        await Assert.That(view.Shell.Settings.State.Value.Recent).IsEmpty();
        await Assert.That(await SessionReader.TextAsync(copy, Count)).IsEqualTo("4");
        var folder = Path.GetDirectoryName(copy.Store.Path)!;
        await Assert.That(await view.Shell.Sources.CloseAsync(copy)).IsTrue();
        await Assert.That(Directory.Exists(folder)).IsFalse();
    });

    /// <summary>A question about a database takes no key when the user has continued with something else while the database was opened.</summary>
    /// <param name="problem">What the question is about.</param>
    /// <param name="question">Part of the question.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("used", "Another program has it open")]
    [Arguments("protected", "it is not allowed to write in")]
    [Arguments(Damaged, "Your files stay as they are")]
    [Arguments("application", "Which field identifies a row of")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateQuestionsTakeNoKey(string problem, string question) => Interface.RunWithFilesAsync(async (view, directory) =>
    {
        var path = directory.File(Name);
        await using var owner = await PrepareAsync(path, problem);
        using var typing = Interface.ContinueDuring(view.Shell, "Opening shop");
        var opening = view.Shell.Sources.OpenPathAsync(path);
        await FormKeys.StaysAsync(view, question);

        // The first key only warns, because it can have been meant for something else as well.
        Interface.Press(view, PhysicalKey.Escape);
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(await opening).IsNull();
    });

    /// <summary>A recent file that is looked for shows its progress, and stays in the list when the user was typing while it was not found.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateMissingFileStaysInTheList() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var shell = view.Shell;
        var recent = new RecentSource(string.Empty, directory.File(Name));
        shell.Settings.Update(current => current.WithRecent(recent));
        using var typing = Interface.ContinueDuring(shell, "Looking for shop.dbrx");
        var opening = shell.Sources.OpenRecentAsync(recent);
        await FormKeys.StaysAsync(view, "shop.dbrx was not found");
        Interface.Click(shell.Dialogs, "Cancel");
        await opening;
        await Assert.That(shell.Settings.State.Value.Recent).Contains(recent);
    });

    /// <summary>A database whose file somebody deleted is only in memory, so that it does not close without a question.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DeletedFileIsNoticedBeforeClosing() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        const string discard = "Discard shop.dbrx";
        var path = directory.File(Name);
        await DatabaseSamples.CreateAsync(path, Rows);
        var session = (NativeSession)(await view.Shell.Sources.OpenPathAsync(path))!;

        File.Delete(path);
        var closing = view.Shell.Sources.CloseAsync(session);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        await Assert.That(HasText(view, "was moved, renamed or deleted")).IsTrue();
        await Assert.That(LayoutCheck.Problems(view)).IsEmpty();
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(await closing).IsFalse();
        await Assert.That(await SessionReader.TextAsync(session, Count)).IsEqualTo("4");
        closing = view.Shell.Sources.CloseAsync(session);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        await Interface.SubmitAsync(view.Shell.Dialogs, discard);
        await Assert.That(await closing).IsTrue();
    });

    /// <summary>A database in a folder where nothing can be written opens as a private copy, and is not said to be in use.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ProtectedDatabaseOpensAsCopy() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var path = directory.File(Name);
        await DatabaseSamples.CreateAsync(path, Rows);

        // A folder in place of the lock file is refused like a file without write access, also for administrators.
        File.Delete($"{path}.lock");
        _ = Directory.CreateDirectory($"{path}.lock");
        var opening = view.Shell.Sources.OpenPathAsync(path);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        await Assert.That(HasText(view, "it is not allowed to write in")).IsTrue();
        await Assert.That(LayoutCheck.Problems(view)).IsEmpty();
        await Interface.SubmitAsync(view.Shell.Dialogs, OpenCopy);
        _ = await opening;
        await Assert.That(await SessionReader.TextAsync(view.Shell.Sources.Items[0], Count)).IsEqualTo("4");
    });

    /// <summary>Startup opens a Unicode path from a folder that cannot accept a database lease.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task StartupOpensCopyFromReadOnlyFolder() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var folder = Directory.CreateDirectory(directory.File("Protected folder"));
        var path = Path.Combine(folder.FullName, "Café stock.dbrx");
        await DatabaseSamples.CreateAsync(path, Rows);
        File.Delete($"{path}.lock");
        var original = await File.ReadAllBytesAsync(path);
        var restore = MakeFolderReadOnly(folder);
        try
        {
            var opening = view.Shell.Sources.OpenPathsAsync([path]);
            await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
            await Assert.That(HasText(view, "it is not allowed to write in")).IsTrue();
            await Interface.SubmitAsync(view.Shell.Dialogs, OpenCopy);
            await opening;
            await Assert.That(view.Shell.Sources.Items.Count).IsEqualTo(1);
            var session = view.Shell.Sources.Items[0];
            await Assert.That(session.IsReadOnly).IsTrue();
            await Assert.That(await SessionReader.TextAsync(session, Count)).IsEqualTo("4");
            await Assert.That(await File.ReadAllBytesAsync(path)).IsEquivalentTo(original);
            await Assert.That(File.Exists($"{path}.lock")).IsFalse();
        }
        finally
        {
            restore();
        }
    });

    /// <summary>A failure that was shown before is not repeated for a file that opens or is open already.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EarlierFailureIsNotRepeated() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var path = directory.File(Name);
        await File.WriteAllTextAsync(path, Damaged);
        view.Shell.Work.Report(new IOException("An earlier failure."));
        var opening = view.Shell.Sources.OpenPathsAsync([path]);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        Interface.Press(view, PhysicalKey.Escape);
        await opening;
        await Assert.That(view.Shell.Work.Latest.Value.Text).DoesNotContain(Name);
    });

    /// <summary>The message about a file that did not open stays when the next one opens, until the same file opens or the user dismisses it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FailuresStayUntilTheirFileOpens() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        const string broken = "goods.sqlite";
        const string other = "stock.sqlite";
        var good = directory.File("good.csv");
        await File.WriteAllTextAsync(good, "id,name\n1,tea\n");
        await File.WriteAllTextAsync(directory.File(broken), Damaged);
        await File.WriteAllTextAsync(directory.File(other), Damaged);
        await view.Shell.Sources.OpenPathsAsync([directory.File(broken)]);
        await Assert.That(view.Shell.Work.Latest.Value.Text).Contains(broken);
        await view.Shell.Sources.OpenPathsAsync([good]);
        await Assert.That(view.Shell.Work.Latest.Value.Text).Contains(broken);
        await view.Shell.Sources.OpenPathsAsync([directory.File(other)]);
        await Assert.That(view.Shell.Work.Latest.Value.Text).Contains(broken);
        await Assert.That(view.Shell.Work.Latest.Value.Text).Contains(other);
        view.Shell.Work.Report(string.Empty);
        await view.Shell.Sources.OpenPathsAsync([directory.File(other)]);
        await Assert.That(view.Shell.Work.Latest.Value.Text).DoesNotContain(broken);
    });

    /// <summary>A file that another start of the application hands over waits until the open question is answered.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HandedOverFilesWaitForTheDialog() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var (first, second) = (directory.File("first.dbrx"), directory.File("Café stock.dbrx"));
        await DatabaseSamples.CreateAsync(first, Rows);
        await DatabaseSamples.CreateAsync(second, Rows);
        var question = view.Shell.Dialogs.ConfirmAsync("Discard the changes?", "They are not saved.", "Discard");
        var starts = new OtherStarts(view.Shell, (Window)TopLevel.GetTopLevel(view)!);
        var opening = starts.OpenAsync([first]);
        await starts.OpenAsync([second]);
        await Assert.That(view.Shell.Work.Latest.Value.Text).StartsWith("first.dbrx opens when");
        await Assert.That(view.Shell.Sources.Items.Count).IsEqualTo(0);
        await Assert.That(view.Shell.Dialogs.IsOpen).IsTrue();
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(await question).IsFalse();
        await opening;
        await Assert.That(view.Shell.Sources.Items.Count).IsEqualTo(1 + 1);
        await Assert.That(view.Shell.Sources.Items[1].Location).IsEqualTo(second);
        await starts.OpenAsync([second]);
        await Assert.That(view.Shell.Sources.Items.Count).IsEqualTo(1 + 1);
    });

    /// <summary>A name with a dot gets the extension without which the file could not be opened as a database.</summary>
    /// <param name="name">Entered name.</param>
    /// <param name="extension">Extension of the database.</param>
    /// <param name="expected">Name of the file.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("sales.2024", ".dbrx", "sales.2024.dbrx")]
    [Arguments("sales.db", ".dbrx", "sales.db.dbrx")]
    [Arguments("sales.DBRX", ".dbrx", "sales.DBRX")]
    [Arguments("sales", ".db", "sales.db")]
    [Arguments("sales.sqlite", ".db", "sales.sqlite")]
    [Arguments("sales.dbrx", ".db", "sales.dbrx.db")]
    public async Task NamesGetTheirExtension(string name, string extension, string expected)
    {
        using var directory = new TemporaryDirectory();
        await Assert.That(NewFile.Checked(directory.File(name), extension)).IsEqualTo(directory.File(expected));
    }

    /// <summary>The newest readable version of a damaged database is saved as a new database, and the damaged files stay.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DamagedDatabaseIsRecovered() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var path = directory.File(Name);
        await DatabaseSamples.CreateAsync(path, Rows);
        DatabaseSamples.Damage(path);
        var before = await File.ReadAllBytesAsync(path);
        var opening = view.Shell.Sources.OpenPathAsync(path);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);

        // The check explains what can be read and returns to the choices.
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(Interface.Find<ChoiceList>(view).Selected!.Title).IsEqualTo("Restore a backup…");
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(Interface.Find<ChoiceList>(view).Selected!.Title).IsEqualTo("Check the files");
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => HasText(view, "the latest one is lost"));
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => HasText(view, "New database file"));
        await Assert.That(LayoutCheck.Problems(view)).IsEmpty();
        Interface.Focus(Interface.Find<TextBox>(view.Shell.Dialogs, static box => AutomationProperties.GetName(box) == "New database file"));
        await Interface.SubmitAsync(view.Shell.Dialogs);
        _ = await opening;
        var recovered = view.Shell.Sources.Items[0];
        await Assert.That(recovered.Location).IsEqualTo(directory.File("shop recovered.dbrx"));
        await Assert.That(await SessionReader.TextAsync(recovered, Count)).IsEqualTo("3");
        await Assert.That(await File.ReadAllBytesAsync(path)).IsEquivalentTo(before);
    });

    /// <summary>A database whose own file is damaged cannot be recovered, which is explained. Escape ends the attempt.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DamagedFileIsExplained() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var path = directory.File(Name);
        await File.WriteAllTextAsync(path, "This is not a database, but its name says so.");
        var opening = view.Shell.Sources.OpenPathAsync(path);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => HasText(view, "the database file itself is damaged"));
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(await opening).IsNull();
        await Assert.That(view.Shell.Sources.Items).IsEmpty();
    });

    /// <summary>The field that identifies a row is asked for once, and can be chosen again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ApplicationTableAsksOnce() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var path = directory.File(Name);
        await DatabaseSamples.CreateApplicationAsync(path);
        var opening = view.Shell.Sources.OpenPathAsync(path);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        await Assert.That(LayoutCheck.Problems(view)).IsEmpty();
        var suggestion = Interface.Find<ChoiceList>(view).Selected;
        await Assert.That(suggestion?.Title).IsEqualTo("Id (suggested)");
        await Assert.That(suggestion?.Detail).Contains("  ·  ");
        Interface.Press(view, PhysicalKey.Enter);
        var session = (NativeSession)(await opening)!;
        await Assert.That(session.Store.ApplicationTables[0]).IsEqualTo(new(DatabaseSamples.Orders, "Id"));
        await Assert.That(view.Shell.Work.Latest.Value.Text).Contains("created by a .NET application");

        // The answer is remembered.
        _ = await view.Shell.Sources.CloseAsync(session);
        session = (NativeSession)(await view.Shell.Sources.OpenPathAsync(path))!;
        view.Shell.Explorer.Select(session, null);
        var asking = view.Shell.Commands.RunAsync("table-fields");
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        Interface.Press(view, PhysicalKey.End);
        await Interface.SubmitAsync(view.Shell.Dialogs, asking);
        await Assert.That(((NativeSession)view.Shell.Sources.Items[0]).Store.ApplicationTables[0].Key).IsNull();
    });

    /// <summary>Changes are refused in a read-only database until the user allows them, and the recent list keeps the choice.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReadOnlyDatabaseRefusesChanges() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var path = directory.File(Name);
        await DatabaseSamples.CreateAsync(path, Rows);
        var recent = new RecentSource(string.Empty, path, Extra: RecentSource.ReadOnly);
        await view.Shell.Sources.OpenRecentAsync(recent);
        var session = view.Shell.Sources.Items[0];
        await Assert.That(session.IsReadOnly).IsTrue();
        await Assert.That(view.Shell.Settings.State.Value.Recent[0]).IsEqualTo(recent);
        await Assert.That(() => SessionReader.TextAsync(session, "DELETE FROM items")).Throws<InvalidOperationException>();
        await Interface.UntilAsync(() => HasProtectedRow(view));
        view.Shell.Explorer.Select(session, null);
        await view.Shell.Commands.RunAsync("protect-source");
        await Interface.UntilAsync(() => !HasProtectedRow(view));
        await Assert.That(await SessionReader.TextAsync(session, "DELETE FROM items WHERE id = 1")).IsEqualTo("affected 1");
    });

    /// <summary>The dialog for a new database creates the chosen format at the entered path.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DatabaseIsCreated() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var creating = view.Shell.Commands.RunAsync("new-database");
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        await Assert.That(LayoutCheck.Problems(view)).IsEmpty();
        Enter(view, directory.File("missing/new"));
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => HasText(view, "does not exist"));
        Enter(view, directory.File("new"));
        Interface.Find<ComboBox>(view.Shell.Dialogs).SelectedIndex = 1;
        await Interface.SubmitAsync(view.Shell.Dialogs, creating);
        var session = (NativeSession)view.Shell.Sources.Items[0];
        await Assert.That(session.Location).IsEqualTo(directory.File("new.dbrx"));
        await Assert.That(await NativeMaintenance.FormatAsync(session.Store, CancellationToken.None)).IsEqualTo(CheckpointFormat.Paged);
    });

    /// <summary>A copy has the stored rows and can open at once.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CopyIsSaved() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var path = directory.File(Name);
        await DatabaseSamples.CreateAsync(path, Rows);
        _ = await view.Shell.Sources.OpenPathAsync(path);
        var saving = view.Shell.Commands.RunAsync("save-copy");
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        Interface.Find<CheckBox>(view.Shell.Dialogs).IsChecked = true;
        await Interface.SubmitAsync(view.Shell.Dialogs, saving);
        var copy = view.Shell.Sources.Items[1];
        await Assert.That(copy.Location).IsEqualTo(directory.File("shop copy.dbrx"));
        await Assert.That(await SessionReader.TextAsync(copy, Count)).IsEqualTo("4");
    });

    /// <summary>A database that is ready after its dialog was closed does not take the keyboard from the user.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateDatabaseLeavesTheKeyboard() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var shell = view.Shell;
        var creating = shell.Commands.RunAsync("new-database");
        await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
        Enter(view, directory.File(Name));
        Interface.ContinueAfterDialogs(shell);
        await Interface.SubmitAsync(view.Shell.Dialogs, creating);
        await Assert.That(shell.Sources.Items[0].Name).IsEqualTo(Name);
        await Assert.That(shell.Work.Latest.Value.Text).IsEqualTo($"{Name} is open.");

        // The copy is saved, but it does not open.
        var saving = shell.Commands.RunAsync("save-copy", new(shell, shell.Sources.Items[0]));
        await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
        Interface.Find<CheckBox>(shell.Dialogs).IsChecked = true;
        await Interface.SubmitAsync(view.Shell.Dialogs, saving);
        await Assert.That(shell.Work.Latest.Value.Text).Contains("Saved a copy as");
        await Assert.That(shell.Sources.Items.Count).IsEqualTo(1);
    });

    /// <summary>Prevents creating sidecar files while leaving the database readable.</summary>
    /// <param name="folder">Folder owned by this test.</param>
    /// <returns>Restores the permissions for cleanup.</returns>
    private static Action MakeFolderReadOnly(DirectoryInfo folder)
    {
        if (OperatingSystem.IsWindows())
        {
            using var identity = WindowsIdentity.GetCurrent();
            var original = folder.GetAccessControl();
            var restricted = folder.GetAccessControl();
            restricted.AddAccessRule(new(identity.User!, FileSystemRights.CreateFiles, AccessControlType.Deny));
            folder.SetAccessControl(restricted);
            return () =>
            {
                if (!OperatingSystem.IsWindows())
                {
                    return;
                }

                folder.SetAccessControl(original);
            };
        }

        var mode = File.GetUnixFileMode(folder.FullName);
        File.SetUnixFileMode(folder.FullName, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        return () =>
        {
            if (OperatingSystem.IsWindows())
            {
                return;
            }

            File.SetUnixFileMode(folder.FullName, mode);
        };
    }

    /// <summary>Creates a database that does not open without a question.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="problem">What the question is about.</param>
    /// <returns>Another user of the database, or null.</returns>
    private static async Task<IAsyncDisposable?> PrepareAsync(string path, string problem)
    {
        switch (problem)
        {
            case Damaged:
            {
                await File.WriteAllTextAsync(path, Damaged);
                return null;
            }

            case "application":
            {
                await DatabaseSamples.CreateApplicationAsync(path);
                return null;
            }

            case "protected":
            {
                await DatabaseSamples.CreateAsync(path, Rows);
                File.Delete($"{path}.lock");
                _ = Directory.CreateDirectory($"{path}.lock");
                return null;
            }

            default:
            {
                await DatabaseSamples.CreateAsync(path, Rows);
                return await Task.Run(() => SourceFactory.OpenDatabaseAsync(path, false, CancellationToken.None));
            }
        }
    }

    /// <summary>Replaces the text of the first input of a dialog.</summary>
    /// <param name="view">Application view.</param>
    /// <param name="text">New text.</param>
    private static void Enter(MainView view, string text)
    {
        var box = Interface.Find<TextBox>(view.Shell.Dialogs);
        Interface.Enter(box, text);
    }

    /// <summary>Reports whether the explorer describes a source as protected.</summary>
    /// <param name="view">Application view.</param>
    /// <returns>Whether such a source is visible.</returns>
    private static bool HasProtectedRow(MainView view)
    {
        foreach (var visual in view.GetVisualDescendants())
        {
            if (visual is ListBoxItem row && AutomationProperties.GetName(row)?.Contains("ReactiveDB, read-only", StringComparison.Ordinal) == true)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reports whether a visible text contains a part.</summary>
    /// <param name="view">Application view.</param>
    /// <param name="text">Expected part.</param>
    /// <returns>Whether the text is visible.</returns>
    private static bool HasText(MainView view, string text)
    {
        foreach (var visual in view.GetVisualDescendants())
        {
            if (visual is TextBlock { IsEffectivelyVisible: true, Text: { } shown } && shown.Contains(text, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}

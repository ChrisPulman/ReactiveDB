// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks user workflows through the real controls.</summary>
public sealed class WorkbenchTests
{
    /// <summary>File used by the checks.</summary>
    private const string FileName = "sales.csv";

    /// <summary>Rows in the file.</summary>
    private const string Rows = "id,name\n1,Tea\n2,Coffee\n";

    /// <summary>Data rows in the file.</summary>
    private const int FileRows = 2;

    /// <summary>Rows returned by the script.</summary>
    private const int ScriptRows = 3;

    /// <summary>Script that creates and reads a table.</summary>
    private const string Script = "CREATE TABLE items(id INTEGER); INSERT INTO items VALUES (1),(2),(3); SELECT * FROM items;";

    /// <summary>Theme buttons repaint open controls at once and store the choice.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ThemeChangesWithoutRestart() => Interface.RunAsync(static async (application, view) =>
    {
        view.Actions.NewQuery();
        Press("Dark theme");
        await Assert.That(view.ActualThemeVariant).IsEqualTo(ThemeVariant.Dark);
        await Assert.That(application.Settings!.State.Value.Theme).IsEqualTo(ThemeChoice.Dark);
        var dark = view.Background;
        Press("Light theme");
        await Assert.That(view.ActualThemeVariant).IsEqualTo(ThemeVariant.Light);
        await Assert.That(((ISolidColorBrush)view.Background!).Color).IsNotEqualTo(((ISolidColorBrush)dark!).Color);
        Press("Follow the system theme");
        await Assert.That(application.RequestedThemeVariant).IsEqualTo(ThemeVariant.Default);

        void Press(string name)
        {
            var button = Interface.Find<ToggleButton>(view, button => ToolTip.GetTip(button) as string == name);
            button.RaiseEvent(new(Button.ClickEvent));
        }
    });

    /// <summary>A file with one table opens with its rows, and a failed path stays visible.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OpensFilesAndReportsFailures() => Interface.RunAsync(static async (_, view) =>
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File(FileName);
        await File.WriteAllTextAsync(path, Rows);
        await view.Actions.OpenPathsAsync([directory.File("missing.dbrx"), path]);
        await Assert.That(view.Actions.Work.Latest.Value.IsError).IsTrue();
        await Assert.That(view.Actions.Work.Latest.Value.Text).StartsWith("missing.dbrx");
        await Assert.That(view.Actions.Sessions.Count).IsEqualTo(1);
        var query = Interface.Find<QueryView>(view);
        await Interface.UntilAsync(() => query.Current is { Phase.Value: RunPhase.Completed });
        await Assert.That(query.Current!.Buffer!.Count).IsEqualTo(FileRows);
        await view.Actions.OpenPathsAsync([path]);
        await Assert.That(view.Actions.Sessions.Count).IsEqualTo(1);
    });

    /// <summary>A script shows rows and refreshes the explorer, and closing removes everything.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RunsScriptInNewDatabase() => Interface.RunAsync(static async (_, view) =>
    {
        Click(view.Actions.NewCommands(), "In-memory database");
        var explorer = Interface.Find<ExplorerView>(view);
        await Interface.UntilAsync(() => explorer.Nodes.Count > 1);
        var query = Interface.Find<QueryView>(view);
        query.Sql = Script;
        await Assert.That(view.Actions.HandleKey(Key.F5, false)).IsTrue();
        await Interface.UntilAsync(() => query.Current is { Phase.Value: RunPhase.Completed });
        await Assert.That(query.Current!.Buffer!.Count).IsEqualTo(ScriptRows);
        await Interface.UntilAsync(() => explorer.OnlyRelation(query.Session) is not null);
        query.Sql = "SELECT missing FROM items";
        query.Run();
        await Interface.UntilAsync(() => query.Current is { Phase.Value: RunPhase.Failed });
        await Assert.That(query.Current.Error).IsNotNull();
        Click(view.Actions.SelectedCommands(), "Close memory 1");
        await Interface.UntilAsync(() => explorer.Nodes.Count == 0);
        await Assert.That(view.Actions.Sessions).IsEmpty();
    });

    /// <summary>Invalid connection input is explained in the dialog, which stays open.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ConnectionErrorsStayInDialog() => Interface.RunAsync(static async (_, view) =>
    {
        view.Actions.Connect(new("PostgreSQL", "127.0.0.1", 0, "none", "nobody"));
        var dialogs = Interface.Find<DialogHost>(view);
        await Assert.That(dialogs.IsOpen).IsTrue();
        var connect = Interface.Find<Button>(dialogs, static button => button.IsDefault);
        await Assert.That(connect.Focus()).IsTrue();
        connect.RaiseEvent(new(Button.ClickEvent));
        await Interface.UntilAsync(() => dialogs.IsOpen);
        await Assert.That(Interface.Find<TextBlock>(dialogs, static text => text.Text?.StartsWith("Enter a port", StringComparison.Ordinal) is true).IsVisible).IsTrue();
        await Assert.That(view.Actions.HandleKey(Key.N, true)).IsFalse();
        TopLevel.GetTopLevel(view)!.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await Interface.UntilAsync(() => !dialogs.IsOpen);
    });

    /// <summary>Runs a menu command.</summary>
    /// <param name="commands">Menu contents.</param>
    /// <param name="name">Command name.</param>
    private static void Click(IReadOnlyList<Control> commands, string name)
    {
        foreach (var command in commands)
        {
            if (command is MenuItem item && item.Header as string == name)
            {
                item.RaiseEvent(new(MenuItem.ClickEvent));
            }
        }
    }
}

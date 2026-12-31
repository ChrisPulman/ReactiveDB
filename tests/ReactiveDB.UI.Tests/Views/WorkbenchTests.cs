// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using ReactiveDB.UI.Features.Sources;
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

    /// <summary>Command that creates a database in memory.</summary>
    private const string NewMemory = "new-memory";

    /// <summary>Script that creates and reads a table.</summary>
    private const string Script = "CREATE TABLE items(id INTEGER); INSERT INTO items VALUES (1),(2),(3); SELECT * FROM items;";

    /// <summary>Theme buttons repaint open controls at once and store the choice.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ThemeChangesWithoutRestart() => Interface.RunAsync(static async (application, view) =>
    {
        await view.Shell.Commands.RunAsync(NewMemory);
        Press("Dark theme");
        await Assert.That(view.ActualThemeVariant).IsEqualTo(ThemeVariant.Dark);
        await Assert.That(application.Settings!.State.Value.Theme).IsEqualTo(ThemeChoice.Dark);
        var dark = view.Background;
        Press("Dark theme");
        await Assert.That(view.ActualThemeVariant).IsEqualTo(ThemeVariant.Dark);
        Press("Light theme");
        await Assert.That(view.ActualThemeVariant).IsEqualTo(ThemeVariant.Light);
        await Assert.That(((ISolidColorBrush)view.Background!).Color).IsNotEqualTo(((ISolidColorBrush)dark!).Color);
        Press("Follow the system theme");
        await Assert.That(application.RequestedThemeVariant).IsEqualTo(ThemeVariant.Default);

        void Press(string name) => Interface.Click(Interface.Find<ToggleButton>(view, button => ToolTip.GetTip(button) as string == name));
    });

    /// <summary>A file with one table opens with its rows, and a failed path stays visible.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OpensFilesAndReportsFailures() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var path = directory.File(FileName);
        await File.WriteAllTextAsync(path, Rows);
        var missing = directory.File("missing.dbrx");
        await view.Shell.Sources.OpenPathsAsync([missing, path]);
        await Assert.That(File.Exists(missing)).IsFalse();
        await Assert.That(File.Exists($"{missing}.lock")).IsFalse();
        await Assert.That(view.Shell.Work.Latest.Value.IsError).IsTrue();
        await Assert.That(view.Shell.Work.Latest.Value.Text).StartsWith("missing.dbrx");
        await Assert.That(view.Shell.Sources.Items.Count).IsEqualTo(1);
        var grid = Interface.Find<ResultGrid>(view);
        await Interface.UntilAsync(() => grid.Source?.Count == FileRows);
        await view.Shell.Sources.OpenPathsAsync([path]);
        await Assert.That(view.Shell.Sources.Items.Count).IsEqualTo(1);
        await Assert.That(view.Shell.Pages.Items.Count).IsEqualTo(1);
    });

    /// <summary>A script typed without a click shows rows and refreshes the explorer, and closing the database asks before it discards tables.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RunsScriptInNewDatabase() => Interface.RunAsync(static async view =>
    {
        await view.Shell.Commands.RunAsync(NewMemory);
        var explorer = view.Shell.Explorer;
        await Interface.UntilAsync(() => explorer.Nodes.Count > 1);
        Interface.Press(view, PhysicalKey.N, RawInputModifiers.Control);
        var query = Interface.Find<QueryView>(view);
        query.Sql = Script;
        Interface.Press(view, PhysicalKey.F5);
        await Interface.UntilAsync(() => !query.Bar.IsRunning && query.Current is { Phase.Value: RunPhase.Completed });
        await Assert.That(query.Current!.Rows!.Count).IsEqualTo(ScriptRows);
        await Interface.UntilAsync(() => explorer.OnlyRelation(query.Session) is not null);
        query.Sql = "SELECT missing FROM items";
        Interface.Press(view, PhysicalKey.Enter, RawInputModifiers.Control);
        await Interface.UntilAsync(() => !query.Bar.IsRunning && query.Current is { Phase.Value: RunPhase.Failed });
        await Assert.That(query.Current.Error).IsNotNull();
        var closing = view.Shell.Commands.RunAsync("close-source");
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        Interface.Click(view.Shell.Dialogs, "Discard changes");
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        Interface.Click(view.Shell.Dialogs, "Discard memory 1");
        await Interface.UntilAsync(() => explorer.Nodes.Count == 0);
        await closing;
        await Assert.That(view.Shell.Sources.Items).IsEmpty();
        await Assert.That(view.Shell.Pages.Items).IsEmpty();
    });

    /// <summary>The explorer lists what a script created before its failure.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ShowsTablesOfAFailedScript() => Interface.RunAsync(static async view =>
    {
        await view.Shell.Commands.RunAsync(NewMemory);
        Interface.Press(view, PhysicalKey.N, RawInputModifiers.Control);
        var query = Interface.Find<QueryView>(view);
        query.Sql = "CREATE TABLE kept(id INTEGER); INSERT INTO missing VALUES (1);";
        Interface.Press(view, PhysicalKey.F5);
        await Interface.UntilAsync(() => !query.Bar.IsRunning && query.Current is { Phase.Value: RunPhase.Failed });
        await Interface.UntilAsync(() => view.Shell.Explorer.OnlyRelation(query.Session)?.Name == "kept");
        await Assert.That(ErrorText.Describe(query.Current!.Failure!, query.Sql).Message).Contains("There is no table or view named 'missing'");
    });

    /// <summary>Invalid connection input is explained in the dialog, which stays open and keeps shortcuts away from the view behind it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ConnectionErrorsStayInDialog() => Interface.RunAsync(static async view =>
    {
        var dialogs = view.Shell.Dialogs;
        var closed = ConnectDialog.ShowAsync(view.Shell, new("PostgreSQL", "127.0.0.1", 0, "none", "nobody"));
        await Interface.UntilAsync(() => dialogs.IsOpen);
        var port = Interface.Find<TextBox>(dialogs, static box => Avalonia.Automation.AutomationProperties.GetName(box) == "Port");
        port.Text = "70000";
        Interface.Click(dialogs, "Connect");
        await Interface.UntilAsync(() => HasText("Enter a port from 1 to 65535."));
        await Assert.That(dialogs.IsOpen).IsTrue();
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(port);
        Interface.Press(view, PhysicalKey.N, RawInputModifiers.Control);
        Interface.Press(view, PhysicalKey.P, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Assert.That(view.Shell.Pages.Items).IsEmpty();
        Interface.Press(view, PhysicalKey.Escape);
        await closed;
        await Assert.That(dialogs.IsOpen).IsFalse();

        bool HasText(string text)
        {
            foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dialogs))
            {
                if (visual is TextBlock block && block.Text == text && block.IsEffectivelyVisible)
                {
                    return true;
                }
            }

            return false;
        }
    });

    /// <summary>A connection that fails reports the reason inside the dialog and can be tried again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FailedConnectionCanBeRepeated() => Interface.RunAsync(static async view =>
    {
        var dialogs = view.Shell.Dialogs;
        var closed = ConnectDialog.ShowAsync(view.Shell, new("PostgreSQL", "127.0.0.1", 1, "none", "nobody"));
        await Interface.UntilAsync(() => dialogs.IsOpen);
        await Assert.That(Avalonia.Automation.AutomationProperties.GetName(Interface.Focused(view)!)).IsEqualTo("Password");
        var connect = Interface.Find<Button>(dialogs, static button => Interface.NameOf(button) == "Connect");
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(HasFailure);
        await Assert.That(dialogs.IsOpen).IsTrue();
        Interface.Click(dialogs, "Cancel");
        await closed;
        await Assert.That(view.Shell.Sources.Items).IsEmpty();

        bool HasFailure()
        {
            foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dialogs))
            {
                if (visual is SelectableTextBlock { Text.Length: > 0, IsEffectivelyVisible: true })
                {
                    return connect.IsEnabled;
                }
            }

            return false;
        }
    });
}

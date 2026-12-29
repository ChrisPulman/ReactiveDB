// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Checks declarative forms with real keys.</summary>
public sealed class FormDialogTests
{
    /// <summary>Text field.</summary>
    private const string Name = "name";

    /// <summary>Number field.</summary>
    private const string Count = "count";

    /// <summary>Choice field.</summary>
    private const string Kind = "kind";

    /// <summary>Column field.</summary>
    private const string Columns = "columns";

    /// <summary>Title of the column field.</summary>
    private const string ColumnsTitle = "Columns";

    /// <summary>Switch field.</summary>
    private const string Unique = "unique";

    /// <summary>Primary button.</summary>
    private const string Create = "Create";

    /// <summary>Choice of the first position.</summary>
    private const string Ordered = "Ordered";

    /// <summary>Choice of the second position.</summary>
    private const string Hashed = "Hashed";

    /// <summary>Label of a field that is not always visible.</summary>
    private const string Condition = "Condition";

    /// <summary>First entered table.</summary>
    private const string Orders = "orders";

    /// <summary>Second entered table.</summary>
    private const string Stores = "stores";

    /// <summary>Smallest window width.</summary>
    private const double SmallestWidth = 640;

    /// <summary>Smallest window height.</summary>
    private const double SmallestHeight = 420;

    /// <summary>Largest number.</summary>
    private const int Largest = 9;

    /// <summary>Columns of a wide table.</summary>
    private const int Many = 40;

    /// <summary>Number of these columns that contain the search text.</summary>
    private const int Matching = 2;

    /// <summary>Entered number.</summary>
    private const int Entered = 7;

    /// <summary>A value that the form is about to suggest counts already. The Enter key can come before the form shows it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SuggestedValuesCountAtOnce() => Interface.RunAsync(static async view =>
    {
        var suggestion = string.Empty;
        using var form = FormView.Create(new(string.Empty, string.Empty, [FormField.Text(Name, Name) with { IsRequired = true, Suggest = _ => suggestion }]), view.Shell.Files, null);
        await Assert.That(form.Validate()).IsFalse();
        suggestion = Orders;
        form.Refresh();
        await Assert.That(form.Validate()).IsTrue();
        await Assert.That(form.Values.Text(Name)).IsEqualTo(Orders);
    });

    /// <summary>The keyboard starts in the first field, missing and wrong values are marked, and typed values are returned.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ValidatesAndReturnsTypedValues() => Interface.RunAsync(static async view =>
    {
        FormField[] fields =
        [
            FormField.Text(Name, "Name") with { IsRequired = true },
            FormField.Number(Count, "Parts") with { Maximum = Largest, Minimum = 1, IsWhole = true },
            FormField.Choice(Kind, "Kind", new FormChoice(Ordered, nameof(IComparable)), new FormChoice(Hashed, nameof(GetHashCode))),
            FormField.Check(Unique, "Unique values"),
        ];
        var shown = FormDialog.ShowAsync(view.Shell, new("New index", Create, fields));
        await Assert.That(NameOf(Interface.Focused(view))).IsEqualTo("Name");
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => HasText(view, "Enter a value."));
        await Assert.That(NameOf(Interface.Focused(view))).IsEqualTo("Name");
        Interface.Type(view, "by_city");
        Interface.Press(view, PhysicalKey.Tab);
        Interface.Type(view, "70");
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => HasText(view, "Enter a number from 1 to 9."));
        Interface.Press(view, PhysicalKey.Backspace);
        Interface.Press(view, PhysicalKey.Tab);
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.Tab);
        Interface.Press(view, PhysicalKey.Space);
        await Interface.SubmitAsync(view.Shell.Dialogs, Create);
        var values = await shown;
        await Assert.That(values!.Text(Name)).IsEqualTo("by_city");
        await Assert.That(values.Whole(Count)).IsEqualTo(Entered);
        await Assert.That(values.Choice<string>(Kind)).IsEqualTo(nameof(GetHashCode));
        await Assert.That(values.Flag(Unique)).IsTrue();
    });

    /// <summary>Fields appear with other values, suggestions follow them until the user types, and the SQL follows both.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FieldsAndSqlFollowValues() => Interface.RunAsync(static async view =>
    {
        FormField[] fields =
        [
            FormField.Check(Unique, "Unique values"),
            FormField.Text(Kind, Condition) with { IsVisible = static values => values.Flag(Unique) },
            FormField.Text(Name, "Name") with { Suggest = static values => values.Flag(Unique) ? "unique_index" : "index" },
        ];
        var spec = new FormSpec("Index", Create, fields) { Sql = static values => $"CREATE {(values.Flag(Unique) ? "UNIQUE " : string.Empty)}INDEX {values.Text(Name)}" };
        var shown = FormDialog.ShowAsync(view.Shell, spec);
        var form = Interface.Find<FormView>(view);
        await Interface.UntilAsync(() => form.Sql == "CREATE INDEX index");
        await Assert.That(HasText(view, Condition)).IsFalse();
        Interface.Press(view, PhysicalKey.Space);
        await Interface.UntilAsync(() => form.Sql == "CREATE UNIQUE INDEX unique_index");
        await Assert.That(HasText(view, Condition)).IsTrue();
        var name = Interface.Find<TextBox>(form, static box => AutomationProperties.GetName(box) == "Name");
        name.Text = "mine";
        Interface.Press(view, PhysicalKey.Space);
        await Interface.UntilAsync(() => form.Sql == "CREATE INDEX mine");
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(await shown).IsNull();
    });

    /// <summary>Columns are chosen and ordered with keys, and Enter submits the form.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ColumnsKeepTheirOrder() => Interface.RunAsync(static async view =>
    {
        var spec = new FormSpec("Key", Create, [FormField.Columns(Columns, ColumnsTitle, FormChoice.From("id", "city", "name")) with { IsRequired = true }]);
        var shown = FormDialog.ShowAsync(view.Shell, spec);
        Interface.Click(view.Shell.Dialogs, Create);
        await Interface.UntilAsync(() => HasText(view, "Select at least one column."));
        foreach (var name in (string[])["id", "name"])
        {
            Interface.Click(Interface.Find<CheckBox>(view, box => NameOf(box) == name));
        }

        await Assert.That(Interface.Focused(view)).IsTypeOf<ListBoxItem>();
        Interface.Press(view, PhysicalKey.ArrowUp, RawInputModifiers.Alt);
        await Assert.That(Interface.Focused(view)).IsTypeOf<ListBoxItem>();
        Interface.Press(view, PhysicalKey.ArrowUp, RawInputModifiers.Alt);
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(string.Join(' ', (await shown)!.Columns(Columns))).IsEqualTo("name id");
    });

    /// <summary>A long list of columns can be searched. Columns that are not listed keep their state and their order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LongListsCanBeSearched() => Interface.RunAsync(static async view =>
    {
        var names = Array.ConvertAll([.. Enumerable.Range(1, Many)], static number => $"part {number}");
        var spec = new FormSpec("Key", Create, [FormField.Columns(Columns, ColumnsTitle, FormChoice.From(names))]);
        var shown = FormDialog.ShowAsync(view.Shell, spec);
        var search = Interface.Find<TextBox>(view, static box => NameOf(box) == "Find a column");
        Interface.Enter(search, "T 4");
        await Interface.UntilAsync(() => Listed() == Matching);
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.Space);
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.Space);
        Interface.Press(view, PhysicalKey.ArrowUp, RawInputModifiers.Alt);
        search.Text = "part 7";
        await Interface.UntilAsync(() => Listed() == 1);
        Interface.Click(Interface.Find<CheckBox>(view, static box => NameOf(box) == "part 7"));
        search.Text = string.Empty;
        await Interface.UntilAsync(() => Listed() == Many);
        Interface.Click(view.Shell.Dialogs, Create);
        await Assert.That(string.Join(' ', (await shown)!.Columns(Columns))).IsEqualTo("part 40 part 4 part 7");

        int Listed() => Interface.Find<ListBox>(view.Shell.Dialogs).ItemCount;
    });

    /// <summary>The action runs inside the dialog, which shows its error and stays open.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ActionErrorKeepsForm() => Interface.RunAsync(static async view =>
    {
        var attempts = 0;
        var spec = new FormSpec("Rename", "Rename", [FormField.Text(Name, "New name", "old")])
        {
            Submit = (_, _, _) => Interlocked.Increment(ref attempts) == 1 ? throw new InvalidOperationException("The name is in use.") : Task.CompletedTask,
        };
        var shown = FormDialog.ShowAsync(view.Shell, spec);
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => HasText(view, "The name is in use."));
        await Assert.That(shown.IsCompleted).IsFalse();
        await Interface.UntilAsync(() => NameOf(Interface.Focused(view)) == "New name");
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That((await shown)!.Text(Name)).IsEqualTo("old");
    });

    /// <summary>The arrow keys choose a value in the open list of a field.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeysChooseInAnOpenList() => Interface.RunAsync(static async view =>
    {
        FormField[] fields = [FormField.Text(Name, "Name"), FormField.Choice(Kind, "Kind", new FormChoice(Ordered, nameof(IComparable)), new FormChoice(Hashed, nameof(GetHashCode)))];
        var shown = FormDialog.ShowAsync(view.Shell, new("Another index", Create, fields));
        var list = Interface.Find<ComboBox>(view.Shell.Dialogs);
        Interface.Focus(list);
        list.IsDropDownOpen = true;
        await Interface.UntilAsync(() => Interface.Focused(view) is ComboBoxItem);
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(list.IsDropDownOpen).IsFalse();
        await Assert.That(shown.IsCompleted).IsFalse();
        await Interface.SubmitAsync(view.Shell.Dialogs, Create);
        var values = await shown;
        await Assert.That(values!.Choice<string>(Kind)).IsEqualTo(nameof(GetHashCode));
    });

    /// <summary>Choices can be read from a source and are read again when another value changes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChoicesAreLoaded() => Interface.RunAsync(static async view =>
    {
        FormField[] fields = [FormField.Text(Name, "Table", Orders), FormField.Choice(Kind, "Column") with { DependsOn = [Name], Load = LoadAsync, IsRequired = true }];
        var shown = FormDialog.ShowAsync(view.Shell, new("Reference", Create, fields));
        var form = Interface.Find<FormView>(view);
        await Interface.UntilAsync(() => form.Values.Text(Kind) == "orders_id");
        Interface.Find<TextBox>(form).Text = Stores;
        await Interface.UntilAsync(() => form.Values.Text(Kind) == "stores_id");
        Interface.Click(view.Shell.Dialogs, Create);
        await Assert.That((await shown)!.Text(Kind)).IsEqualTo("stores_id");

        static async Task<IReadOnlyList<FormChoice>> LoadAsync(FormValues values, CancellationToken token)
        {
            await Task.Yield();
            token.ThrowIfCancellationRequested();
            return [new($"{values.Text(Name)}_id")];
        }
    });

    /// <summary>When a value changes again while an earlier read is being stopped, only the newest value counts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OlderChoicesDoNotReturn() => Interface.RunAsync(static async view =>
    {
        using var release = new ManualResetEventSlim();
        var stopped = 0;
        var read = new System.Collections.Concurrent.ConcurrentQueue<string>();
        FormField[] fields = [FormField.Text(Name, "Table", Orders), FormField.Choice(Kind, "Column") with { DependsOn = [Name], Load = LoadAsync, IsRequired = true }];
        var shown = FormDialog.ShowAsync(view.Shell, new("Reference", Create, fields));
        var form = Interface.Find<FormView>(view);
        foreach (var name in (string[])[Orders, Stores, "items"])
        {
            Interface.Find<TextBox>(form).Text = name;
            await Interface.UntilAsync(() => name == Stores ? form.Values.Text(Name) == name : form.Values.Text(Kind) == $"{name}_id");
        }

        release.Set();
        await Interface.UntilAsync(() => Volatile.Read(ref stopped) != 0);
        Interface.Find<TextBox>(form).Text = "people";
        await Interface.UntilAsync(() => form.Values.Text(Kind) == "people_id");
        await Assert.That(string.Join(',', read)).IsEqualTo("orders,items,people");
        await Interface.SubmitAsync(view.Shell.Dialogs, Create);
        _ = await shown;

        async Task<IReadOnlyList<FormChoice>> LoadAsync(FormValues values, CancellationToken token)
        {
            await Task.Yield();
            var name = values.Text(Name);
            read.Enqueue(name);

            // The source needs a moment to stop.
            _ = token.UnsafeRegister(static state => ((Action)state!)(), (Action)Stop);
            return [new($"{name}_id")];
        }

        void Stop()
        {
            release.Wait(CancellationToken.None);
            _ = Interlocked.Increment(ref stopped);
        }
    });

    /// <summary>The explanation of the selected value is shown below a choice and read by screen readers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChosenValueIsExplained() => Interface.RunAsync(static async view =>
    {
        const string first = "Sorted by key";
        const string second = "Fast for one value";
        var field = FormField.Choice(Kind, "Kind", new("Tree", 0, first), new("Hash", 1, second), new("None", null));
        var shown = FormDialog.ShowAsync(view.Shell, new("Index kind", Create, [field]));
        var list = Interface.Find<ComboBox>(view.Shell.Dialogs);
        await Interface.UntilAsync(() => HasText(view, first));
        await Assert.That(AutomationProperties.GetHelpText(list)).IsEqualTo(first);
        list.SelectedIndex++;
        await Interface.UntilAsync(() => HasText(view, second));
        await Assert.That(HasText(view, first)).IsFalse();
        await Assert.That(AutomationProperties.GetHelpText(list)).IsEqualTo(second);
        list.SelectedIndex++;
        await Interface.UntilAsync(() => !HasText(view, second));
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(await shown).IsNull();
    });

    /// <summary>A long path shows the name of its file until the user types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PathsShowTheirEnd() => Interface.RunAsync(static async view =>
    {
        const string file = "/a/folder/file.dbrx";
        FormField[] fields = [FormField.SaveFile(Name, "First") with { Default = file }, FormField.SaveFile(Kind, "Second") with { Suggest = static values => $"{values.Text(Name)}.gz" }];
        var shown = FormDialog.ShowAsync(view.Shell, new("Copy", Create, fields));
        var (first, second) = (BoxOf("First"), BoxOf("Second"));
        await Interface.UntilAsync(() => second.Text == $"{file}.gz");
        await Assert.That(first.CaretIndex).IsEqualTo(file.Length);
        await Interface.UntilAsync(() => second.CaretIndex == second.Text!.Length);
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(await shown).IsNull();

        TextBox BoxOf(string label) => Interface.Find<TextBox>(view.Shell.Dialogs, box => AutomationProperties.GetName(box) == label);
    });

    /// <summary>Every kind of field fits into the smallest window.</summary>
    /// <param name="wide">Whether the form is wide.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task AllFieldsFit(bool wide) => Interface.RunAsync(async view =>
    {
        Interface.Resize(view, SmallestWidth, SmallestHeight);
        FormField[] fields =
        [
            FormField.Heading("Texts"),
            FormField.Text("text", "Text") with { Help = "A long explanation that needs more than one line in a narrow dialog, because it says everything there is to know." },
            FormField.MultiLine("lines", "Lines"),
            FormField.Password("password", "Password"),
            FormField.Number("number", "Number"),
            FormField.EditableChoice("editable", "Editable choice", FormChoice.From("one", "two")),
            FormField.Date("date", "Date"),
            FormField.OpenFile("open", "File to read"),
            FormField.SaveFile("save", "File to write"),
            FormField.Folder("folder", "Folder"),
            FormField.Columns(Columns, ColumnsTitle, FormChoice.From("a column with a very long name that does not fit into the narrow dialog at all, so it is shortened", "id")),
            FormField.Note("A note that explains the consequences of the action before it starts."),
        ];
        var spec = new FormSpec("Every field", "Apply", fields) { IsWide = wide, Text = "This form has every kind of field.", Sql = static _ => "SELECT 1" };
        var shown = FormDialog.ShowAsync(view.Shell, spec);
        await Assert.That(string.Join('\n', LayoutCheck.Problems(Interface.Find<DialogLayer>(view)))).IsEmpty();
        var apply = Interface.Find<Button>(view, static button => Interface.NameOf(button) == "Apply");
        var bottom = Avalonia.VisualExtensions.TranslatePoint(apply, new(0, apply.Bounds.Height), view)!.Value.Y;
        await Assert.That(bottom).IsLessThan(view.Bounds.Height);
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(await shown).IsNull();
        await Assert.That(ErrorText.For(new InputException("Correct the marked field."))).IsEqualTo("Correct the marked field.");
    });

    /// <summary>A form stays open with its values while other work has reserved the source that its action needs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FormsStayOpenWhileTheirSourceIsReserved() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        await shell.Commands.RunAsync(CommandIds.Sample);
        var end = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var source = shell.Sources.Items[0];
        var work = shell.Work.RunAsync(new("Merging the change log", source), async (_, _) =>
        {
            await end.Task;
            return true;
        });
        var shown = FormDialog.ShowAsync(shell, new("Copy", Create, [FormField.Text(Name, "Name")]) { Reserves = source });
        Interface.Type(view, Orders);
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => shown.IsCompleted || HasText(view, "Wait until this finishes, or cancel it: Merging the change log."));
        await Assert.That(shell.Dialogs.IsOpen).IsTrue();
        end.SetResult();
        await Assert.That((await work).Succeeded).IsTrue();
        Interface.Click(shell.Dialogs, Create);
        await Assert.That((await shown)!.Text(Name)).IsEqualTo(Orders);
    });

    /// <summary>Returns the accessible name of a control.</summary>
    /// <param name="control">Control.</param>
    /// <returns>The name.</returns>
    private static string? NameOf(Control? control) => control is null ? null : AutomationProperties.GetName(control) ?? (control as ContentControl)?.Content as string;

    /// <summary>Reports whether a visible text exists in the dialog.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="text">Text.</param>
    /// <returns>Whether it is visible.</returns>
    private static bool HasText(MainView view, string text)
    {
        foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view.Shell.Dialogs))
        {
            if (visual is TextBlock { IsEffectivelyVisible: true } block && block.Text == text)
            {
                return true;
            }
        }

        return false;
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Code;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Disposables;

namespace ReactiveDB.UI.Views.Code;

/// <summary>An editor with scroll bars, a find bar and a context menu.</summary>
internal sealed class CodePanel : UserControl, IDisposable
{
    /// <summary>Smallest text size.</summary>
    private const double MinimumSize = 9;

    /// <summary>Largest text size.</summary>
    private const double MaximumSize = 28;

    /// <summary>Vertical scroll bar.</summary>
    private readonly ScrollBar _vertical = new() { Orientation = Orientation.Vertical, AllowAutoHide = false };

    /// <summary>Horizontal scroll bar.</summary>
    private readonly ScrollBar _horizontal = new() { Orientation = Orientation.Horizontal, AllowAutoHide = false };

    /// <summary>Subscriptions to the editor.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <summary>Finds and replaces text.</summary>
    private readonly CodeFindBar _find;

    /// <summary>Whether scroll bar values are being copied from the editor.</summary>
    private bool _synchronizing;

    /// <summary>Initializes a new instance of the <see cref="CodePanel"/> class.</summary>
    /// <param name="syntax">Language of the text.</param>
    private CodePanel(CodeSyntax syntax)
    {
        Editor = CodeEditor.Create(syntax);
        _find = CodeFindBar.Create(Editor);
    }

    /// <summary>Gets the editor.</summary>
    internal CodeEditor Editor { get; }

    /// <summary>Gets or sets the function that adds commands to the start of the context menu.</summary>
    internal Func<IReadOnlyList<Control>>? Commands { get; set; }

    /// <inheritdoc/>
    public void Dispose()
    {
        _subscriptions.Dispose();
        _find.Dispose();
        Editor.Dispose();
    }

    /// <summary>Creates a panel.</summary>
    /// <param name="syntax">Language of the text.</param>
    /// <param name="settings">Preferences with the text size.</param>
    /// <returns>The panel.</returns>
    internal static CodePanel Create(CodeSyntax syntax, SettingsStore settings)
    {
        const int barRow = 2;
        var panel = new CodePanel(syntax);
        var layout = new Grid { RowDefinitions = new("Auto,*,Auto"), ColumnDefinitions = new("*,Auto") };
        Grid.SetColumnSpan(panel._find, 1 + 1);
        layout.Children.Add(panel._find);
        layout.Children.Add(Build.Placed(panel.Editor, 1, 0));
        layout.Children.Add(Build.Placed(panel._vertical, 1, 1));
        layout.Children.Add(Build.Placed(panel._horizontal, barRow, 0));
        panel.Content = layout;
        panel.Editor.Menu = panel.CreateMenu;
        panel._vertical.ValueChanged += (_, _) => panel.MoveEditor();
        panel._horizontal.ValueChanged += (_, _) => panel.MoveEditor();
        _ = panel.Editor.Scrolled.Subscribe(_ => panel.MoveBars()).DisposeWith(panel._subscriptions);
        _ = panel.Editor.Zoomed.Subscribe(steps => settings.Update(state => state with { EditorTextSize = Math.Clamp(state.EditorTextSize + steps, MinimumSize, MaximumSize) }))
            .DisposeWith(panel._subscriptions);
        return panel;
    }

    /// <summary>Adds popups that belong to the editor.</summary>
    /// <param name="popups">Popups.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void AddPopups(IReadOnlyList<Control> popups) => ((Grid)Content!).Children.AddRange(popups);

    /// <summary>Opens the find bar.</summary>
    /// <param name="replace">Whether to show the inputs that replace text.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void ShowFind(bool replace) => _find.OpenText(replace);

    /// <summary>Asks for a line number.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void ShowGoTo() => _find.OpenLine();

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
        {
            return;
        }

        // A plus needs Shift on many keyboards.
        var zoom = Gestures.IsCommand(e.KeyModifiers) && (e.KeyModifiers & KeyModifiers.Alt) == 0;
        var command = zoom && (e.KeyModifiers & KeyModifiers.Shift) == 0;
        Action? action = e.Key switch
        {
            Key.F3 => () => _find.FindAsync((e.KeyModifiers & KeyModifiers.Shift) == 0).Watch(),
            Key.F when command => () => ShowFind(false),
            Key.H when command => () => ShowFind(true),
            Key.G when command => ShowGoTo,
            Key.OemPlus or Key.Add when zoom => () => Editor.Zoomed.OnNext(1),
            Key.OemMinus or Key.Subtract when zoom => () => Editor.Zoomed.OnNext(-1),
            Key.Escape when _find.IsVisible => _find.Close,
            _ => null,
        };
        action?.Invoke();
        e.Handled = action is not null;
    }

    /// <summary>Creates a command with its shortcut.</summary>
    /// <param name="text">Name.</param>
    /// <param name="gesture">Shortcut.</param>
    /// <param name="click">Action.</param>
    /// <param name="isEnabled">Whether it can run now.</param>
    /// <returns>The menu item.</returns>
    private static MenuItem Command(string text, KeyGesture gesture, Action click, bool isEnabled = true)
    {
        var item = Build.Command(text, click, isEnabled);
        item.InputGesture = gesture;
        return item;
    }

    /// <summary>Creates the context menu.</summary>
    /// <returns>Menu items.</returns>
    private List<Control> CreateMenu()
    {
        var items = new List<Control>();
        if (Commands?.Invoke() is { Count: > 0 } commands)
        {
            items.AddRange(commands);
            items.Add(new Separator());
        }

        var buffer = Editor.Buffer;
        items.AddRange(
        [
            Command("Cut", new(Key.X, KeyModifiers.Control), () => Editor.CutAsync().Watch()),
            Command("Copy", new(Key.C, KeyModifiers.Control), () => Editor.CopyAsync().Watch()),
            Command("Paste", new(Key.V, KeyModifiers.Control), () => Editor.PasteAsync().Watch()),
            Command("Select all", new(Key.A, KeyModifiers.Control), Editor.SelectAll),
            new Separator(),
            Command("Undo", new(Key.Z, KeyModifiers.Control), () => _ = buffer.Undo(), buffer.CanUndo),
            Command("Redo", new(Key.Y, KeyModifiers.Control), () => _ = buffer.Redo(), buffer.CanRedo),
            Command("Comment or uncomment lines", new(Key.OemQuestion, KeyModifiers.Control), () => CodeCommands.ToggleComment(buffer)),
            new MenuItem
            {
                Header = "Lines",
                ItemsSource = new List<Control>
                {
                    Command("Duplicate", new(Key.D, KeyModifiers.Control), () => CodeCommands.Duplicate(buffer)),
                    Command("Move up", new(Key.Up, KeyModifiers.Alt), () => CodeCommands.MoveLines(buffer, false)),
                    Command("Move down", new(Key.Down, KeyModifiers.Alt), () => CodeCommands.MoveLines(buffer, true)),
                    Command("Delete", new(Key.K, KeyModifiers.Control | KeyModifiers.Shift), () => CodeCommands.DeleteLines(buffer)),
                },
            },
            new Separator(),
            Command("Find…", new(Key.F, KeyModifiers.Control), () => ShowFind(false)),
            Command("Replace…", new(Key.H, KeyModifiers.Control), () => ShowFind(true)),
            Command("Go to line…", new(Key.G, KeyModifiers.Control), ShowGoTo),
        ]);
        return items;
    }

    /// <summary>Moves the editor to the scroll bar positions.</summary>
    private void MoveEditor()
    {
        if (!_synchronizing)
        {
            Editor.Offset = new(_horizontal.Value, _vertical.Value);
        }
    }

    /// <summary>Moves the scroll bars to the editor position.</summary>
    private void MoveBars()
    {
        _synchronizing = true;
        var (extent, viewport, step) = (Editor.Extent, Editor.Viewport, Editor.Font.LineHeight);
        Arrange(_vertical, extent.Height, viewport.Height, Editor.Offset.Y);
        Arrange(_horizontal, extent.Width, viewport.Width, Editor.Offset.X);
        _synchronizing = false;

        void Arrange(ScrollBar bar, double whole, double visible, double value)
        {
            bar.Maximum = Math.Max(0, whole - visible);
            bar.ViewportSize = visible;
            bar.LargeChange = visible;
            bar.SmallChange = step;
            bar.Value = value;
            bar.IsVisible = whole > visible;
        }
    }
}

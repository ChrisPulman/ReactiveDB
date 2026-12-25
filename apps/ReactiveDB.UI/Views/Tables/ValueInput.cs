// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data.Editing;

namespace ReactiveDB.UI.Views.Tables;

/// <summary>An input for one value: text with help that suits its type, or a list of the accepted values.</summary>
internal sealed class ValueInput : DockPanel
{
    /// <summary>Largest height of text with several lines before it scrolls.</summary>
    private const double LargestHeight = 120;

    /// <summary>Text before the time in ISO form.</summary>
    private const int DateLength = 10;

    /// <summary>Space around text in a cell.</summary>
    private static readonly Thickness CellPadding = new(6, 0);

    /// <summary>What the input accepts and offers.</summary>
    private readonly ValueField _field;

    /// <summary>Text input, or null for a list.</summary>
    private readonly TextBox? _box;

    /// <summary>List of the accepted values, or null for text.</summary>
    private readonly ComboBox? _list;

    /// <summary>Whether the text is being replaced by the owner.</summary>
    private bool _isShowing;

    /// <summary>Open calendar, or null.</summary>
    private Flyout? _calendar;

    /// <summary>Initializes a new instance of the <see cref="ValueInput"/> class.</summary>
    /// <param name="field">What the input accepts and offers.</param>
    private ValueInput(ValueField field)
    {
        _field = field;
        if (field is { Choices.Count: not 0, IsReadOnly: false })
        {
            _list = new() { ItemsSource = field.Choices, HorizontalAlignment = HorizontalAlignment.Stretch };
        }
        else
        {
            _box = new() { IsReadOnly = field.IsReadOnly, AcceptsReturn = field.IsMultiLine };
        }
    }

    /// <summary>Gets the control that takes the keyboard.</summary>
    internal Control Editor => _box is { } box ? box : _list!;

    /// <summary>Gets a value indicating whether the text can have several lines. The Tab key does not select such a text.</summary>
    internal bool IsMultiLine => _field.IsMultiLine;

    /// <summary>Gets a value indicating whether a list or calendar of this input is open.</summary>
    internal bool IsOpen => _calendar is not null || _list is { IsDropDownOpen: true };

    /// <summary>Gets or sets the text of the value.</summary>
    internal string Text
    {
        get => _box is { } box ? box.Text ?? string.Empty : _list!.SelectedItem as string ?? string.Empty;
        set
        {
            _isShowing = true;
            if (_box is { } box)
            {
                box.Text = value;
            }
            else
            {
                Choose(value);
            }

            _isShowing = false;
        }
    }

    /// <summary>Checks for a key that opens the list or calendar of an input.</summary>
    /// <param name="e">Key details.</param>
    /// <returns>Whether it is F4 or Alt+Down.</returns>
    internal static bool IsOpening(KeyEventArgs e) => e is { Key: Key.F4, KeyModifiers: KeyModifiers.None } or { Key: Key.Down, KeyModifiers: KeyModifiers.Alt };

    /// <summary>Creates an input.</summary>
    /// <param name="field">What the input accepts and offers.</param>
    /// <returns>The input.</returns>
    internal static ValueInput Create(ValueField field)
    {
        var input = new ValueInput(field) { HorizontalSpacing = field.IsCompact ? 0 : Build.Gap };
        input.AddButtons();
        input.Children.Add(input.Editor);
        AutomationProperties.SetName(input.Editor, field.Name);
        if (input._box is { } box)
        {
            input.PrepareText(box);
        }
        else
        {
            input.PrepareList(input._list!);
        }

        return input;
    }

    /// <summary>Chooses whether the text can be changed now.</summary>
    /// <param name="isReadOnly">Whether the text can only be read and copied.</param>
    /// <param name="isWaiting">Whether the text can be changed in a moment. A list keeps the keyboard until then, and the owner refuses a choice.</param>
    internal void SetReadOnly(bool isReadOnly, bool isWaiting)
    {
        if (_box is { } box)
        {
            box.IsReadOnly = isReadOnly || isWaiting;
        }
        else
        {
            _list!.IsEnabled = !isReadOnly;
        }
    }

    /// <summary>Shows what an empty input means.</summary>
    /// <param name="text">Text such as <c>null</c>.</param>
    internal void SetPlaceholder(string text)
    {
        if (_box is { } box)
        {
            box.PlaceholderText = text;
        }
        else
        {
            _list!.PlaceholderText = text;
        }
    }

    /// <summary>Selects the complete text, or places the caret at its end to continue typing.</summary>
    /// <param name="all">Whether the text is selected.</param>
    internal void Select(bool all)
    {
        if (_box is not { } box)
        {
            return;
        }

        if (!all)
        {
            box.CaretIndex = box.Text?.Length ?? 0;
            return;
        }

        // With the caret behind a selected text, the End key goes to the start of the text.
        box.CaretIndex = 0;
        box.SelectAll();
    }

    /// <summary>Opens the list, the calendar or the rows of the other table.</summary>
    /// <returns>Whether there is something to open.</returns>
    internal bool Open()
    {
        if (_list is { } list)
        {
            list.IsDropDownOpen = true;
            return true;
        }

        if (_field.Lookup is { } lookup)
        {
            lookup();
            return true;
        }

        if (!HasCalendar())
        {
            return false;
        }

        OpenCalendar();
        return true;
    }

    /// <summary>Closes the list or calendar without a choice, because the row for which it was opened is not shown any more.</summary>
    internal void Close()
    {
        _calendar?.Hide();
        if (_list is { IsDropDownOpen: true } list)
        {
            list.IsDropDownOpen = false;
        }
    }

    /// <summary>Selects the entry of an open list that the arrow keys marked.</summary>
    /// <returns>Whether a list is open.</returns>
    internal bool TakeMarked()
    {
        if (_list is not { IsDropDownOpen: true } list)
        {
            return false;
        }

        if (FocusFinder.Current(list) is ComboBoxItem item && list.IndexFromContainer(item) is >= 0 and var index)
        {
            list.SelectedIndex = index;
        }

        return true;
    }

    /// <summary>Opens the value in a larger editor, if that helps with its type.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Expand() => _field.Expand?.Invoke();

    /// <summary>Selects the first choice that starts with typed text.</summary>
    /// <param name="text">Typed text.</param>
    internal void Suggest(string text)
    {
        foreach (var choice in _field.Choices)
        {
            if (!choice.StartsWith(text, StringComparison.CurrentCultureIgnoreCase))
            {
                continue;
            }

            Text = choice;
            return;
        }
    }

    /// <summary>Finds the date in a text.</summary>
    /// <param name="text">Text of a date, or of a date and time.</param>
    /// <returns>The date, or null.</returns>
    private static DateOnly? DateOf(string text) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) || DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.None, out date)
            ? DateOnly.FromDateTime(date)
            : null;

    /// <summary>Reports whether the value contains a date.</summary>
    /// <returns>Whether a calendar helps.</returns>
    private bool HasCalendar() => _field is { IsReadOnly: false, Format.Kind: ValueKind.Date or ValueKind.Timestamp or ValueKind.Instant };

    /// <summary>Prepares the text input.</summary>
    /// <param name="box">Input.</param>
    private void PrepareText(TextBox box)
    {
        if (_field.IsMultiLine)
        {
            box.TextWrapping = TextWrapping.Wrap;
            box.MaxHeight = LargestHeight;
            box.VerticalContentAlignment = VerticalAlignment.Top;
        }

        if (_field.IsCompact)
        {
            box.MinHeight = 0;
            box.MinWidth = 0;
            box.Padding = CellPadding;
            box.CornerRadius = default;
            _ = Build.Paint(box, TextBox.FontSizeProperty, TextSizes.Grid);
        }

        if (!_field.IsMultiLine)
        {
            box.VerticalContentAlignment = VerticalAlignment.Center;
        }

        box.TextChanged += (_, _) => Announce();
    }

    /// <summary>Prepares the list.</summary>
    /// <param name="list">List.</param>
    private void PrepareList(ComboBox list)
    {
        if (_field.IsCompact)
        {
            list.MinHeight = 0;
            list.MinWidth = 0;
            list.Padding = CellPadding;
            list.CornerRadius = default;
            list.VerticalAlignment = VerticalAlignment.Stretch;
            _ = Build.Paint(list, ComboBox.FontSizeProperty, TextSizes.Grid);
        }

        list.SelectionChanged += (_, _) => Announce();
    }

    /// <summary>Tells the owner about a change by the user.</summary>
    private void Announce()
    {
        if (!_isShowing)
        {
            _field.Changed?.Invoke();
        }
    }

    /// <summary>Selects a value of the list. A value that the list does not have is added, so that it can be seen.</summary>
    /// <param name="value">Text.</param>
    private void Choose(string value)
    {
        var index = -1;
        for (var position = 0; position < _field.Choices.Count && index < 0; position++)
        {
            index = _field.Choices[position].Equals(value, StringComparison.OrdinalIgnoreCase) ? position : -1;
        }

        _list!.ItemsSource = index >= 0 || value.Length == 0 ? _field.Choices : [.. _field.Choices, value];
        _list.SelectedIndex = index < 0 && value.Length != 0 ? _field.Choices.Count : index;
    }

    /// <summary>Adds the buttons that help to find a value.</summary>
    private void AddButtons()
    {
        if (_field is { IsReadOnly: false, Lookup: { } lookup })
        {
            AddButton(Icons.Search, $"Choose from {_field.LookupName} (F4)", lookup);
        }

        if (HasCalendar())
        {
            AddButton(Icons.Expanded, $"Choose a date for {_field.Name} (F4)", OpenCalendar);
        }

        if (_field.Expand is { } expand)
        {
            AddButton(Icons.More, $"Open {_field.Name} in a larger window (Shift+F2)", expand);
        }
    }

    /// <summary>Adds a button at the end of the input.</summary>
    /// <param name="icon">Shape.</param>
    /// <param name="name">Name and tooltip.</param>
    /// <param name="click">Action.</param>
    private void AddButton(Geometry icon, string name, Action click)
    {
        var button = Build.IconAction(icon, name, click);
        button.Focusable = !_field.IsCompact;

        // Tab goes from value to value. The keys in the names do the same as the buttons.
        button.IsTabStop = false;
        if (_field.IsCompact)
        {
            button.Padding = default;
            button.CornerRadius = default;
            _ = Build.Paint(button, BackgroundProperty, Palette.Surface);
        }

        Children.Add(Build.Docked(button, Dock.Right));
    }

    /// <summary>Shows a calendar. The arrow keys move the date, and Enter or a click on a day chooses it.</summary>
    private void OpenCalendar()
    {
        var calendar = new Avalonia.Controls.Calendar { SelectionMode = CalendarSelectionMode.SingleDate, BorderThickness = default };
        _ = Build.Paint(calendar, BackgroundProperty, Palette.Surface);
        _ = Build.Paint(calendar, Avalonia.Controls.Calendar.HeaderBackgroundProperty, Palette.Surface);
        if (DateOf(Text) is { } date)
        {
            calendar.SelectedDate = date.ToDateTime(TimeOnly.MinValue);
            calendar.DisplayDate = calendar.SelectedDate.Value;
        }

        var flyout = new Flyout { Content = calendar, Placement = PlacementMode.BottomEdgeAlignedRight };
        calendar.SelectedDatesChanged += (_, _) => Write(calendar.SelectedDate);
        calendar.AddHandler(PointerReleasedEvent, (_, e) => CloseAfterDay(flyout, e), RoutingStrategies.Bubble, true);
        calendar.AddHandler(KeyDownEvent, (_, e) => CloseAfterKey(flyout, e), RoutingStrategies.Tunnel);
        flyout.Opened += (_, _) => _ = calendar.Focus();
        flyout.Closed += (_, _) =>
        {
            _calendar = null;
            _ = Editor.Focus();
        };
        _calendar = flyout;
        flyout.ShowAt(this);

        static void CloseAfterDay(Flyout flyout, PointerReleasedEventArgs e)
        {
            if ((e.Source as Visual)?.FindAncestorOfType<CalendarDayButton>(true) is not null)
            {
                flyout.Hide();
            }
        }

        static void CloseAfterKey(Flyout flyout, KeyEventArgs e)
        {
            if (e.Key is not Key.Enter)
            {
                return;
            }

            flyout.Hide();
            e.Handled = true;
        }
    }

    /// <summary>Replaces the date of the text and keeps its time.</summary>
    /// <param name="date">Date, or null when none is selected.</param>
    private void Write(DateTime? date)
    {
        if (date is not { } day || _box is not { } box)
        {
            return;
        }

        var text = Text;
        var isIso = text.Length > DateLength && DateOnly.TryParseExact(text.AsSpan(0, DateLength), TimeText.DatePattern, out _);
        box.Text = $"{day.ToString(TimeText.DatePattern, CultureInfo.InvariantCulture)}{(isIso ? text.AsSpan(DateLength) : string.Empty)}";
    }
}

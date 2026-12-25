// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Tables;

namespace ReactiveDB.UI.Views.Tables;

/// <summary>One value of a row with its name, type and mistake.</summary>
internal sealed class RowField : StackPanel
{
    /// <summary>Space between the parts.</summary>
    private const double PartGap = 2;

    /// <summary>Longest text that is edited in the form. Longer text opens a larger window.</summary>
    private const int LongestText = 20_000;

    /// <summary>Rows with their unsaved changes.</summary>
    private readonly TableRows _rows;

    /// <summary>Column of the table.</summary>
    private readonly int _column;

    /// <summary>Actions of the owner.</summary>
    private readonly RowFormActions _actions;

    /// <summary>Input of the value.</summary>
    private readonly ValueInput _input;

    /// <summary>Name and type.</summary>
    private readonly TextBlock _name;

    /// <summary>What to correct.</summary>
    private readonly TextBlock _error = Build.Text(string.Empty, Palette.Danger);

    /// <summary>Removes the value.</summary>
    private readonly Button _clear;

    /// <summary>Whether values of the column can be typed.</summary>
    private readonly bool _isEditable;

    /// <summary>Displayed row, or -1.</summary>
    private int _row = -1;

    /// <summary>Row that receives the typed text, wherever a refresh moves it, or null while it is loading.</summary>
    private EditRow? _place;

    /// <summary>Text before the user changed it.</summary>
    private string _shown = string.Empty;

    /// <summary>Whether the text does not contain the complete value, or describes bytes.</summary>
    private bool _isShortened;

    /// <summary>Whether the field is being filled.</summary>
    private bool _isShowing;

    /// <summary>Whether the row was still being read when the field was filled.</summary>
    private bool _isWaiting;

    /// <summary>Whether the user selected everything while the row was still being read.</summary>
    private bool _selectsAll;

    /// <summary>Initializes a new instance of the <see cref="RowField"/> class.</summary>
    /// <param name="rows">Rows with their unsaved changes.</param>
    /// <param name="column">Column of the table.</param>
    /// <param name="actions">Actions of the owner.</param>
    private RowField(TableRows rows, int column, RowFormActions actions)
    {
        var model = rows.Table.Columns[column];
        _rows = rows;
        _column = column;
        _actions = actions;
        _isEditable = rows.Edits is { } edits && edits.Refusal(column) is null && rows.Format(column).Kind is not (ValueKind.Fixed or ValueKind.Binary);
        _input = ValueInput.Create(ValueField.For(rows, column, () => actions.LookUp(_column), Expand) with
        {
            IsReadOnly = !_isEditable,
            Changed = OnChanged,
        });
        _name = Build.Label(model.Required ? $"{model.Name}, {model.Type}, required" : $"{model.Name}, {model.Type}", Palette.Muted);
        _clear = Build.Action("Set to null", "Remove the value (Ctrl+0)", Clear);
        _clear.IsVisible = false;
        _clear.Focusable = false;
        _clear.Padding = new(Build.Gap, 0);
    }

    /// <summary>Gets the column of the table.</summary>
    internal int Column => _column;

    /// <summary>Gets the control that takes the keyboard.</summary>
    internal Control Editor => _input.Editor;

    /// <summary>Gets a value indicating whether typed text has not been written into the row.</summary>
    internal bool HasInput => _isEditable && !_isShortened && _row >= 0 && _input.Text != _shown;

    /// <summary>Gets a value indicating whether the user is changing the value, with typed text or with an open list or calendar.</summary>
    internal bool IsUsed => HasInput || _input.IsOpen;

    /// <summary>Gets the reason why a value that can usually be changed cannot be changed now, or null.</summary>
    private string? Refusal => (_isEditable, _row) switch
    {
        (false, _) or (_, < 0) => null,
        _ => _rows.Busy ?? (_place is null || !Read(_row).IsLoaded ? EditBuffer.Loading : null),
    };

    /// <summary>Creates a field.</summary>
    /// <param name="rows">Rows with their unsaved changes.</param>
    /// <param name="column">Column of the table.</param>
    /// <param name="actions">Actions of the owner.</param>
    /// <returns>The field.</returns>
    internal static RowField Create(TableRows rows, int column, RowFormActions actions)
    {
        var field = new RowField(rows, column, actions) { Spacing = PartGap };
        var heading = new DockPanel { HorizontalSpacing = Build.Gap };
        heading.Children.Add(Build.Docked(field._clear, Dock.Right));
        heading.Children.Add(field._name);
        ToolTip.SetTip(field._name, field._name.Text);
        AutomationProperties.SetLiveSetting(field._error, AutomationLiveSetting.Polite);
        field._error.IsVisible = false;
        field.Children.AddRange([heading, field._input, field._error]);
        field.LostFocus += (_, _) => field.OnLeft();
        field.KeyDown += (_, e) => field.OnKey(e);
        field.AddHandler(TextInputEvent, field.OnTextInput, RoutingStrategies.Tunnel);
        field.AddHandler(KeyDownEvent, field.OnFirstKey, RoutingStrategies.Tunnel);
        return field;
    }

    /// <summary>Shows the value of a row. Text that was typed for the same row stays.</summary>
    /// <param name="row">Row.</param>
    internal void Show(int row)
    {
        var place = _isEditable && row >= 0 && row < _rows.Rows.Count ? _rows.Edits!.At(row) : null;
        var isTyped = row == _row && _input.Text != _shown;
        if (place?.IsSame(_place) is false)
        {
            LeaveRow(isTyped);
        }
        else if (isTyped)
        {
            Lock();
            ShowError();
            return;
        }

        _row = row;
        _place = place;
        Fill(row);
        ShowError();
    }

    /// <summary>Goes on with the same row at another place. Typed text, the caret and an open list or calendar stay as they are.</summary>
    /// <param name="row">Present place of the row.</param>
    internal void Follow(int row) => _row = row;

    /// <summary>Closes an open list or calendar, because no row is shown any more.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Leave() => _input.Close();

    /// <summary>Writes typed text into the row. A change that still reads its rows began later, so it does not matter here.</summary>
    internal void Commit()
    {
        if (!HasInput || _rows.IsSaving)
        {
            return;
        }

        Write();
        Show(_row);
    }

    /// <summary>Gets the explanation of a value without text.</summary>
    /// <param name="value">Value.</param>
    /// <returns>The placeholder.</returns>
    private static string PlaceholderOf(object? value) => value switch
    {
        null => "null",
        DefaultValue => "default",
        _ => string.Empty,
    };

    /// <summary>Finishes the work on the row that was shown, because another one takes its place.</summary>
    /// <param name="isTyped">Whether text was typed for it.</param>
    private void LeaveRow(bool isTyped)
    {
        if (isTyped)
        {
            Write();
        }

        // A choice in an open list or calendar would go into the other row.
        _input.Close();
    }

    /// <summary>Replaces the text of the input with a value.</summary>
    /// <param name="row">Row.</param>
    private void Fill(int row)
    {
        _isShowing = true;
        var (value, isLoaded) = Read(row);
        var text = TextOf(value);
        var isLong = text.Length > LongestText;
        _isShortened = isLong || value is byte[] or Blob;
        _shown = isLong ? $"{text.AsSpan(0, LongestText)}…" : text;
        if (_input.Text != _shown)
        {
            _input.Text = _shown;
        }

        // A list also has to forget the choice of the row before.
        _shown = _input.Text;
        _input.SetPlaceholder(isLoaded ? PlaceholderOf(value) : "loading…");
        Lock();
        _clear.IsVisible = _isEditable && value is not null && !_rows.Table.Columns[_column].Required;
        _isShowing = false;
        SelectArrived(isLoaded);
    }

    /// <summary>Selects a value that arrived after the keyboard. The next letters replace it, as they do when the keyboard comes later.</summary>
    /// <param name="isLoaded">Whether the value is known.</param>
    private void SelectArrived(bool isLoaded)
    {
        if (_isWaiting && isLoaded && _input.IsKeyboardFocusWithin && (_selectsAll || !_input.IsMultiLine))
        {
            _input.Select(true);
        }

        _isWaiting = !isLoaded;
        _selectsAll &= _isWaiting;
    }

    /// <summary>Gets the text of a value.</summary>
    /// <param name="value">Value.</param>
    /// <returns>Text to edit, or to read when the value cannot be typed.</returns>
    private string TextOf(object? value) => value switch
    {
        null or DefaultValue => string.Empty,
        RejectedText rejected => rejected.ToString(),
        byte[] or Blob => CellText.Preview(value),
        _ => ValueText.For(value, _rows.Format(_column)),
    };

    /// <summary>Reads the value of a row.</summary>
    /// <param name="row">Row.</param>
    /// <returns>The value, and whether the row is loaded.</returns>
    private (object? Value, bool IsLoaded) Read(int row)
    {
        var values = row < _rows.Rows.Count ? _rows.Rows.Row(row) : null;
        return (values is not null && _column < values.Length ? values[_column] : null, values is not null);
    }

    /// <summary>Allows changes only of a complete, loaded value while nothing else changes or saves the rows.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Lock() => _input.SetReadOnly(!_isEditable || _isShortened || _row < 0, Refusal is not null);

    /// <summary>Removes the value.</summary>
    private void Clear()
    {
        if (!_isEditable || _row < 0)
        {
            return;
        }

        if (Refuses())
        {
            return;
        }

        _shown = _input.Text;
        if (_rows.Edits!.Set(_place, _column, null) is { } error)
        {
            _actions.Report(error);
        }

        Show(_row);
    }

    /// <summary>Explains why the value cannot be changed now.</summary>
    /// <returns>Whether there is a reason.</returns>
    private bool Refuses()
    {
        if (Refusal is not { } refusal)
        {
            return false;
        }

        _actions.Report(refusal);
        return true;
    }

    /// <summary>Stores the typed text and opens it in a larger window.</summary>
    private void Expand()
    {
        Commit();
        _actions.Expand(_column);
    }

    /// <summary>Hands the typed text over to the changes.</summary>
    private void Write()
    {
        _shown = _input.Text;
        _ = _rows.Edits!.Type(_place, _column, _shown);
    }

    /// <summary>Stores a choice at once. Typed text is stored when the keyboard leaves the field.</summary>
    private void OnChanged()
    {
        if (_isShowing || Editor is not ComboBox)
        {
            return;
        }

        if (Refuses())
        {
            _input.Text = _shown;
            return;
        }

        Commit();
    }

    /// <summary>Stores typed text when the keyboard leaves the field.</summary>
    private void OnLeft()
    {
        if (!_input.IsOpen)
        {
            Commit();
        }
    }

    /// <summary>Explains why text cannot be typed now, because a locked input ignores it.</summary>
    /// <param name="sender">Field.</param>
    /// <param name="e">Text details.</param>
    private void OnTextInput(object? sender, TextInputEventArgs e) => e.Handled |= !_isShortened && Refuses();

    /// <summary>Explains why the keys that remove, cut and insert text do nothing now, because a locked input ignores them.</summary>
    /// <param name="sender">Field.</param>
    /// <param name="e">Key details.</param>
    private void OnFirstKey(object? sender, KeyEventArgs e)
    {
        _selectsAll |= _isWaiting && e.Key is Key.A && Gestures.IsCommand(e.KeyModifiers);
        var isChange = e.Key is Key.Back or Key.Delete || (e.Key is Key.V or Key.X && Gestures.IsCommand(e.KeyModifiers));
        e.Handled |= isChange && !_isShortened && Refuses();
    }

    /// <summary>Stores the text with Enter and moves on, and opens the help of the input.</summary>
    /// <param name="e">Key details.</param>
    private void OnKey(KeyEventArgs e)
    {
        var command = Gestures.IsCommand(e.KeyModifiers);
        switch (e.Key)
        {
            case Key.Enter when e.KeyModifiers == KeyModifiers.None:
            {
                Commit();
                _ = TopLevel.GetTopLevel(this)?.FocusManager?.TryMoveFocus(NavigationDirection.Next);
                break;
            }

            case Key.F4 or Key.Down when ValueInput.IsOpening(e):
            {
                _ = (Editor is ComboBox && Refuses()) || _input.Open();
                break;
            }

            case Key.F2 when e.KeyModifiers == KeyModifiers.Shift:
            {
                _input.Expand();
                break;
            }

            case Key.D0 or Key.NumPad0 when command:
            {
                Clear();
                break;
            }

            case Key.Escape when _input.Text != _shown:
            {
                _input.Text = _shown;
                break;
            }

            default:
            {
                return;
            }
        }

        e.Handled = true;
    }

    /// <summary>Shows what to correct and marks a changed value.</summary>
    private void ShowError()
    {
        var edits = _rows.Edits;
        var error = _row < 0 ? null : edits?.Error(_row, _column);
        _error.Text = error;
        _error.IsVisible = error is not null;
        _name.FontWeight = _row >= 0 && edits?.Edit(_row) is { IsDeleted: false, Original: not null } edit && edit.Changes(_column)
            ? Avalonia.Media.FontWeight.SemiBold
            : Avalonia.Media.FontWeight.Normal;
    }
}

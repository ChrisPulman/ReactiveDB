// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Shell;

/// <summary>A drop-down of a form whose entries can be read again. A choice of the user is never replaced by another entry. When it is no longer offered, the form asks for a value.</summary>
internal sealed class ChoiceInput
{
    /// <summary>Space between the drop-down and the text below it.</summary>
    private const double DetailGap = 3;

    /// <summary>Description of the field.</summary>
    private readonly FormField _field;

    /// <summary>Called after every change of the value.</summary>
    private readonly Action _changed;

    /// <summary>Explains the chosen entry.</summary>
    private readonly TextBlock _detail = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Offered entries.</summary>
    private readonly EntryList<FormChoice> _entries;

    /// <summary>Entry that the user has chosen, or null while the form has chosen one.</summary>
    private FormChoice? _picked;

    /// <summary>Initializes a new instance of the <see cref="ChoiceInput"/> class.</summary>
    /// <param name="field">Description.</param>
    /// <param name="changed">Called after every change of the value.</param>
    internal ChoiceInput(FormField field, Action changed)
    {
        _field = field;
        _changed = changed;
        View = new() { Spacing = DetailGap };
        View.Children.AddRange([Box, _detail]);
        _entries = EntryList<FormChoice>.Create(Box, static choice => choice.Result, Pick, Complete);
        Offer(field.Choices);
    }

    /// <summary>Gets the drop-down.</summary>
    internal ComboBox Box { get; } = new() { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };

    /// <summary>Gets the drop-down with the text below it.</summary>
    internal StackPanel View { get; }

    /// <summary>Gets the chosen value, or null.</summary>
    internal object? Value => _entries.Chosen?.Result;

    /// <summary>Gets the text of the chosen entry, or null.</summary>
    internal string? Text => _entries.Chosen?.Text;

    /// <summary>Gets the problem of a choice that is no longer offered, or null.</summary>
    internal string? Problem => _entries is { Chosen: null, Entries.Count: > 0 } ? FormInput.NoChoice : null;

    /// <summary>Finds the entry that is chosen whenever it is offered.</summary>
    /// <param name="choices">Entries.</param>
    /// <returns>Its position, or -1.</returns>
    internal static int Start(IReadOnlyList<FormChoice> choices)
    {
        for (var index = 0; index < choices.Count; index++)
        {
            if (choices[index].IsChecked)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Offers other entries. An open list keeps its entries until it closes, unless it is read when it opens.</summary>
    /// <param name="choices">Entries.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Offer(IReadOnlyList<FormChoice> choices) => _entries.Fill(choices, _field.LoadsWhenOpened);

    /// <summary>Notices that the next entries belong to something else, such as another table. They can replace the present choice, but not one that the user makes from now on.</summary>
    internal void Renew() => _picked = null;

    /// <summary>Finds an entry by its text. The table of another source can have the same name, but is another value.</summary>
    /// <param name="choices">Entries.</param>
    /// <param name="text">Text of the earlier choice.</param>
    /// <returns>Its position, or -1.</returns>
    private static int Find(IReadOnlyList<FormChoice> choices, string text)
    {
        for (var index = 0; index < choices.Count; index++)
        {
            if (choices[index].Text == text)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Notices the choice of the user.</summary>
    private void Pick()
    {
        _picked = _entries.Chosen;
        Explain();
        _changed();
    }

    /// <summary>Chooses the entry that suits the offered ones.</summary>
    private void Complete()
    {
        if (_picked is null)
        {
            Suggest();
        }
        else if (_entries.Chosen is null)
        {
            Replace(_picked.Text);
        }

        Explain();
        _changed();
    }

    /// <summary>Chooses an entry while the user has not chosen one: the recommended one, the present one, the first value of the field, or the first entry.</summary>
    private void Suggest()
    {
        var start = Start(_entries.Entries);
        if (start < 0 && _entries.Chosen is not null)
        {
            return;
        }

        var index = start < 0 ? _entries.IndexOf(_field.Default) : start;
        _entries.Select(index < 0 ? Math.Min(0, _entries.Entries.Count - 1) : index);
    }

    /// <summary>Chooses the entry that replaces the one of the user, if there is one.</summary>
    /// <param name="text">Text of the earlier choice.</param>
    private void Replace(string text)
    {
        var start = Start(_entries.Entries);
        var index = start < 0 ? Find(_entries.Entries, text) : start;
        if (index < 0)
        {
            return;
        }

        _entries.Select(index);
        _picked = _entries.Chosen;
    }

    /// <summary>Shows the details of the chosen entry.</summary>
    private void Explain()
    {
        _detail.Text = _entries.Chosen?.Detail ?? string.Empty;
        _detail.IsVisible = _detail.Text.Length != 0;
        Box.PlaceholderText = Problem ?? _field.Placeholder;
        AutomationProperties.SetHelpText(Box, $"{_detail.Text} {_field.Help}".Trim());
    }
}

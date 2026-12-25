// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Media;

namespace ReactiveDB.UI.Views.Sources;

/// <summary>Explains a situation and offers ways to continue, of which one is selected.</summary>
internal sealed class ChoiceList : UserControl
{
    /// <summary>Largest height of the choices before they scroll.</summary>
    private const double ListHeight = 300;

    /// <summary>Space between the title and the explanation of a choice.</summary>
    private const double LineGap = 1;

    /// <summary>Offered choices.</summary>
    private readonly ListBox _list = new() { MaxHeight = ListHeight, BorderThickness = new(1) };

    /// <summary>Initializes a new instance of the <see cref="ChoiceList"/> class.</summary>
    private ChoiceList()
    {
    }

    /// <summary>Gets the selected choice, or null when there is none.</summary>
    internal ChoiceItem? Selected => _list.SelectedItem as ChoiceItem;

    /// <summary>Creates the control.</summary>
    /// <param name="text">Explanation above the choices.</param>
    /// <param name="name">Accessible name of the choices.</param>
    /// <param name="choices">Choices in display order.</param>
    /// <param name="selected">Position of the choice that is selected first.</param>
    /// <returns>The control.</returns>
    internal static ChoiceList Create(string text, string name, IReadOnlyList<ChoiceItem> choices, int selected)
    {
        var view = new ChoiceList();
        view._list.ItemsSource = choices;
        view._list.ItemTemplate = new FuncDataTemplate<ChoiceItem>(static (choice, _) => choice is null ? new Panel() : CreateRow(choice));
        view._list.SelectedIndex = selected;
        view._list.DoubleTapped += (_, _) => ListKeys.Accept(view);
        ListKeys.PassEnter(view._list, view);
        AutomationProperties.SetName(view._list, name);
        _ = Build.Paint(view._list, BorderBrushProperty, Palette.Border);
        var layout = new StackPanel { Spacing = Build.Gap + Build.Gap };
        layout.Children.AddRange([Build.Text(text), view._list]);
        view.Content = layout;
        return view;
    }

    /// <summary>Moves the keyboard to the selected choice.</summary>
    internal void FocusSelected()
    {
        UpdateLayout();
        if (_list.ContainerFromIndex(Math.Max(0, _list.SelectedIndex)) is not { } row || !row.Focus(NavigationMethod.Tab))
        {
            _ = _list.Focus(NavigationMethod.Tab);
        }
    }

    /// <summary>Creates a row.</summary>
    /// <param name="choice">Choice.</param>
    /// <returns>The row.</returns>
    private static StackPanel CreateRow(ChoiceItem choice)
    {
        var title = Build.Text(choice.Title);
        title.FontWeight = FontWeight.SemiBold;
        var row = new StackPanel { Spacing = LineGap };
        row.Children.Add(title);
        if (choice.Detail.Length != 0)
        {
            row.Children.Add(Build.Text(choice.Detail, Palette.Muted));
        }

        return row;
    }
}

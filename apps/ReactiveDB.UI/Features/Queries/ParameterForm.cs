// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using ReactiveDB.UI.State.Code;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Queries;

/// <summary>Asks for a typed value for each parameter of a script.</summary>
internal sealed class ParameterForm : UserControl
{
    /// <summary>Column of the types.</summary>
    private const int TypeColumn = 2;

    /// <summary>Smallest width of a value.</summary>
    private const double ValueWidth = 180;

    /// <summary>Inputs in the order of the parameters.</summary>
    private readonly List<(TextBox Text, ComboBox Type)> _inputs = [];

    /// <summary>Gets the present inputs in the order of the parameters.</summary>
    internal IReadOnlyList<ParameterInput> Inputs => _inputs.ConvertAll(static input => new ParameterInput(input.Text.Text ?? string.Empty, (ParameterType)input.Type.SelectedIndex));

    /// <summary>Creates a form.</summary>
    /// <param name="parameters">Labels and first inputs.</param>
    /// <returns>The form.</returns>
    internal static ParameterForm Create(IReadOnlyList<(string Label, ParameterInput Input)> parameters)
    {
        var form = new ParameterForm();
        var layout = new Grid { ColumnDefinitions = new("Auto,*,Auto"), RowSpacing = Build.Gap, ColumnSpacing = Build.Gap };
        foreach (var (label, input) in parameters)
        {
            var row = layout.RowDefinitions.Count;
            layout.RowDefinitions.Add(new(GridLength.Auto));
            var name = Build.Label(label);
            name.FontFamily = Build.Monospace;
            name.VerticalAlignment = VerticalAlignment.Center;
            var text = new TextBox { Text = input.Text, MinWidth = ValueWidth };
            AutomationProperties.SetName(text, $"Value of {label}");
            var type = new ComboBox { ItemsSource = ParameterInput.TypeNames, SelectedIndex = (int)input.Type, VerticalAlignment = VerticalAlignment.Stretch };
            AutomationProperties.SetName(type, $"Type of {label}");
            ToolTip.SetTip(type, "Automatic sends a number, date or logical value when the text looks like one, and text otherwise.");
            type.SelectionChanged += (_, _) => text.IsEnabled = type.SelectedIndex != (int)ParameterType.Null;
            text.IsEnabled = input.Type is not ParameterType.Null;
            form._inputs.Add((text, type));
            layout.Children.AddRange([Build.Placed(name, row, 0), Build.Placed(text, row, 1), Build.Placed(type, row, TypeColumn)]);
        }

        form.Content = layout;
        return form;
    }

    /// <summary>Moves the keyboard to a value, or to its type when that is a missing value.</summary>
    /// <param name="index">Parameter.</param>
    internal void Focus(int index)
    {
        var (text, type) = _inputs[index];
        if (!text.Focus())
        {
            _ = type.Focus();
        }

        text.SelectAll();
    }
}

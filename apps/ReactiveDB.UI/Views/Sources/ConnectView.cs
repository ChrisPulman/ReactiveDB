// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Views.Sources;

/// <summary>Shows the connection form, which can be filled again from a connection string, and the result of a test.</summary>
internal sealed class ConnectView : UserControl, IDisposable
{
    /// <summary>Shown instead of the result of a test that has tried earlier settings.</summary>
    internal const string ChangedText = "The settings were changed during the test. Test them again.";

    /// <summary>Largest height of a result before it scrolls.</summary>
    private const double ResultHeight = 120;

    /// <summary>Holds the current form.</summary>
    private readonly ContentControl _host = new() { HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };

    /// <summary>Result of the latest test.</summary>
    private readonly SelectableTextBlock _result = new() { TextWrapping = TextWrapping.Wrap };

    /// <summary>Scrolls a long result.</summary>
    private readonly ScrollViewer _resultArea = new() { MaxHeight = ResultHeight, IsVisible = false };

    /// <summary>Result of the buttons above the form.</summary>
    private readonly TextBlock _note = Build.Text(string.Empty);

    /// <summary>Shows that a test is running.</summary>
    private readonly ProgressBar _progress = new() { IsIndeterminate = true, IsVisible = false };

    /// <summary>Initializes a new instance of the <see cref="ConnectView"/> class.</summary>
    /// <param name="form">First form.</param>
    private ConnectView(FormView form) => Form = form;

    /// <summary>Gets the current form.</summary>
    internal FormView Form { get; private set; }

    /// <summary>Gets the number of changes by the user. A difference tells that a test did not try the present settings.</summary>
    internal int Changes { get; private set; }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => Form.Dispose();

    /// <summary>Creates the view.</summary>
    /// <param name="form">First form.</param>
    /// <param name="buttons">Buttons above the form.</param>
    /// <returns>The view.</returns>
    internal static ConnectView Create(FormView form, Control buttons)
    {
        var view = new ConnectView(form);
        view._host.Content = form;
        view._resultArea.Content = view._result;
        view._note.IsVisible = false;
        AutomationProperties.SetLiveSetting(view._result, AutomationLiveSetting.Polite);
        AutomationProperties.SetLiveSetting(view._note, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(view._progress, "Testing the connection");
        view._host.AddHandler(TextBox.TextChangedEvent, (_, change) => view.HideResult(change.Source));
        view._host.AddHandler(SelectingItemsControl.SelectionChangedEvent, (_, change) => view.HideResult(change.Source));
        view._host.AddHandler(ToggleButton.IsCheckedChangedEvent, (_, change) => view.HideResult(change.Source));
        var layout = new StackPanel { Spacing = Build.Gap + Build.Gap };
        layout.Children.AddRange([buttons, view._note, view._host, view._progress, view._resultArea]);
        view.Content = layout;
        return view;
    }

    /// <summary>Reports whether the user has changed an input. Values that a form loads or suggests do not count.</summary>
    /// <param name="input">Changed input.</param>
    /// <returns>Whether the user uses it.</returns>
    internal static bool IsUsed(object? input) =>
        input is TextBox { IsKeyboardFocusWithin: true } or CheckBox { IsKeyboardFocusWithin: true } or ComboBox { IsDropDownOpen: true } or ComboBox { IsKeyboardFocusWithin: true };

    /// <summary>Replaces the form, which gives every field a new value.</summary>
    /// <param name="form">New form.</param>
    internal void Replace(FormView form)
    {
        var previous = Form;
        Changes++;
        Form = form;
        _host.Content = form;
        previous.Dispose();
    }

    /// <summary>Shows the result of a button above the form.</summary>
    /// <param name="text">Result.</param>
    /// <param name="isError">Whether something went wrong.</param>
    internal void ShowNote(string text, bool isError)
    {
        _note.Text = text;
        _ = Build.Paint(_note, TextBlock.ForegroundProperty, isError ? Palette.Danger : Palette.Text);
        _note.IsVisible = true;
    }

    /// <summary>Shows that a test is running.</summary>
    internal void ShowRunning()
    {
        _resultArea.IsVisible = false;
        _progress.IsVisible = true;
        _progress.BringIntoView();
    }

    /// <summary>Shows a result, and scrolls to it unless the user works in the form.</summary>
    /// <param name="text">Result, or an empty string for none.</param>
    /// <param name="isError">Whether the test failed.</param>
    internal void ShowResult(string text, bool isError)
    {
        _progress.IsVisible = false;
        _result.Text = text;
        _ = Build.Paint(_result, TextBlock.ForegroundProperty, isError ? Palette.Danger : Palette.Text);
        _resultArea.IsVisible = text.Length != 0;
        if (text.Length == 0 || _host.IsKeyboardFocusWithin)
        {
            return;
        }

        UpdateLayout();
        _resultArea.BringIntoView();
    }

    /// <summary>Hides the result when the user changes the settings that it belongs to. Values that the form loads or suggests keep it.</summary>
    /// <param name="input">Changed input.</param>
    private void HideResult(object? input)
    {
        if (!IsUsed(input))
        {
            return;
        }

        Changes++;
        _resultArea.IsVisible = false;
    }
}

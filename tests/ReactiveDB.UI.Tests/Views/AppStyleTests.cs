// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Tests the styles that add to the theme.</summary>
public sealed class AppStyleTests
{
    /// <summary>Largest difference that nobody notices.</summary>
    private const double Tolerance = 0.6;

    /// <summary>Space between the border of a menu and its text.</summary>
    private const double SmallestSpace = 11;

    /// <summary>Height that a line of text does not reach. A higher box shows its text at the top.</summary>
    private const double LineHeight = 18;

    /// <summary>Text of the fields.</summary>
    private const string Words = "text";

    /// <summary>The text of selection boxes is as high as the text of the text box beside them, in every height that the application uses.</summary>
    /// <param name="height">Height of the fields.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(24.0)]
    [Arguments(25.0)]
    [Arguments(26.0)]
    [Arguments(30.0)]
    [Arguments(33.0)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TextOfFieldsLinesUp(double height) => Interface.RunAsync(async _ =>
    {
        var text = new TextBox { Text = Words, Height = height, VerticalAlignment = VerticalAlignment.Top, VerticalContentAlignment = VerticalAlignment.Center };
        var typed = new ComboBox { IsEditable = true, Text = Words, Height = height, VerticalAlignment = VerticalAlignment.Top, VerticalContentAlignment = VerticalAlignment.Center };
        var chosen = new ComboBox { ItemsSource = new[] { Words }, SelectedIndex = 0, Height = height, VerticalAlignment = VerticalAlignment.Top };
        var window = new Window { Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { text, typed, chosen } } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var expected = Middle(text.FindDescendantOfType<TextPresenter>()!, window);
        var written = typed.FindDescendantOfType<TextPresenter>()!;
        await Assert.That(written.Bounds.Height).IsLessThan(LineHeight);
        await Assert.That(Middle(written, window)).IsBetween(expected - Tolerance, expected + Tolerance);
        await Assert.That(Middle(Chosen(chosen), window)).IsBetween(expected - Tolerance, expected + Tolerance);
        window.Close();
    });

    /// <summary>A selection box that accepts typing looks like the others while it is disabled, without a second gray layer.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DisabledFieldsLookAlike() => Interface.RunAsync(static async _ =>
    {
        var typed = new ComboBox { IsEditable = true, Text = Words, IsEnabled = false };
        var window = new Window { Content = typed };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var layer = Interface.Find<Border>(typed.FindDescendantOfType<TextBox>()!, static border => border.Name == "PART_BorderElement");
        await Assert.That(layer.Background).IsEqualTo(Avalonia.Media.Brushes.Transparent);
        window.Close();
    });

    /// <summary>The text box inside a selection box has the name and the help of the box, because it has the keyboard.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TypedChoicesHaveNames() => Interface.RunAsync(static async _ =>
    {
        const string help = "Choose a type or write one.";
        var typed = new ComboBox { IsEditable = true, Text = Words };
        AutomationProperties.SetName(typed, Words);
        AutomationProperties.SetHelpText(typed, help);
        var window = new Window { Content = typed };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var box = typed.FindDescendantOfType<TextBox>()!;
        await Assert.That($"{AutomationProperties.GetName(box)}|{AutomationProperties.GetHelpText(box)}").IsEqualTo($"{Words}|{help}");
        window.Close();
    });

    /// <summary>Selected text of a text box stays readable, because its background is the one of selected rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SelectedTextStaysReadable() => Interface.RunAsync(static async _ =>
    {
        var box = new TextBox { Text = Words };
        var window = new Window { Content = box };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await Assert.That(box.SelectionBrush).IsNotNull();
        await Assert.That(box.SelectionBrush).IsSameReferenceAs(box.FindResource(box.ActualThemeVariant, Palette.Selection));
        window.Close();
    });

    /// <summary>A list has the background of text boxes in both themes. The one of the theme is a gray that does not suit the dark colors.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ListsHaveTheColorOfFields() => Interface.RunAsync(static async _ =>
    {
        var (box, list) = (new TextBox(), new ListBox { ItemsSource = new[] { Words } });
        var window = new Window { Content = new StackPanel { Children = { box, list } } };
        window.Show();
        foreach (var theme in new[] { Avalonia.Styling.ThemeVariant.Light, Avalonia.Styling.ThemeVariant.Dark })
        {
            window.RequestedThemeVariant = theme;
            Dispatcher.UIThread.RunJobs();
            await Assert.That(list.Background).IsNotNull();
            await Assert.That(list.Background).IsSameReferenceAs(box.Background);
        }

        window.Close();
    });

    /// <summary>The text of a menu starts where its separators start, and not at the border.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TextOfMenusHasSpace() => Interface.RunAsync(static async view =>
    {
        var item = new MenuItem { Header = Words };
        var menu = new ContextMenu { ItemsSource = new Control[] { item, new Separator(), new MenuItem { Header = "other" } } };
        menu.Open(view);
        Dispatcher.UIThread.RunJobs();
        var text = Interface.Find<TextBlock>(item, static block => block.Text == Words);
        await Assert.That(text.TranslatePoint(default, menu)!.Value.X).IsGreaterThanOrEqualTo(SmallestSpace);
        menu.Close();
    });

    /// <summary>Finds the text of the chosen entry.</summary>
    /// <param name="box">Selection box.</param>
    /// <returns>The text.</returns>
    /// <exception cref="InvalidOperationException">Nothing is chosen.</exception>
    private static TextBlock Chosen(ComboBox box)
    {
        foreach (var part in box.GetVisualDescendants())
        {
            if (part is TextBlock { Text: Words } text)
            {
                return text;
            }
        }

        throw new InvalidOperationException("The chosen entry is not visible.");
    }

    /// <summary>Gets the vertical middle of a text.</summary>
    /// <param name="text">Text.</param>
    /// <param name="window">Window with the text.</param>
    /// <returns>Position in the window.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static double Middle(Visual text, Visual window) => text.TranslatePoint(new(0, text.Bounds.Height / (1 + 1)), window)!.Value.Y;
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Tests the styles that add to the theme.</summary>
public sealed class AppStyleTests
{
    /// <summary>Height of the fields.</summary>
    private const double FieldHeight = 30;

    /// <summary>Largest difference that nobody notices.</summary>
    private const double Tolerance = 0.6;

    /// <summary>Space between the border of a menu and its text.</summary>
    private const double SmallestSpace = 11;

    /// <summary>Text of the fields.</summary>
    private const string Words = "text";

    /// <summary>The text of selection boxes is as high as the text of the text box beside them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TextOfFieldsLinesUp() => Interface.RunAsync(static async _ =>
    {
        var text = new TextBox { Text = Words, Height = FieldHeight, VerticalAlignment = VerticalAlignment.Top, VerticalContentAlignment = VerticalAlignment.Center };
        var typed = new ComboBox { IsEditable = true, Text = Words, Height = FieldHeight, VerticalAlignment = VerticalAlignment.Top, VerticalContentAlignment = VerticalAlignment.Center };
        var chosen = new ComboBox { ItemsSource = new[] { Words }, SelectedIndex = 0, Height = FieldHeight, VerticalAlignment = VerticalAlignment.Top };
        var window = new Window { Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { text, typed, chosen } } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var expected = Middle(text.FindDescendantOfType<TextPresenter>()!, window);
        await Assert.That(Middle(typed.FindDescendantOfType<TextPresenter>()!, window)).IsBetween(expected - Tolerance, expected + Tolerance);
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

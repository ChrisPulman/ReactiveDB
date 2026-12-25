// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Styling;

namespace ReactiveDB.UI.Views;

/// <summary>Styles that add to the Fluent theme.</summary>
internal static class AppStyles
{
    /// <summary>Class of the button that a dialog or page is about, defined by the Fluent theme.</summary>
    internal const string Accent = "accent";

    /// <summary>Class of a button that destroys something.</summary>
    internal const string Danger = "danger";

    /// <summary>Class of a list whose rows are close together.</summary>
    internal const string Dense = "dense";

    /// <summary>State of a control that cannot be used.</summary>
    private const string Disabled = ":disabled";

    /// <summary>Name of the text box inside a selection box that accepts typing.</summary>
    private const string TypedChoice = "PART_EditableTextBox";

    /// <summary>Opacity of a destructive button under the pointer.</summary>
    private const double HoverOpacity = 0.85;

    /// <summary>Size of a day that lets a week fill the width of a calendar.</summary>
    private const double DaySize = 40;

    /// <summary>Text size of a day.</summary>
    private const double DayTextSize = 14;

    /// <summary>Space around a row of a dense list.</summary>
    private static readonly Thickness DensePadding = new(4, 1);

    /// <summary>Space around the text of a selection box. Above and below it is as wide as the border of a text box, so that both texts are equally high.</summary>
    private static readonly Thickness ChoicePadding = new(12, 1, 0, 1);

    /// <summary>Space around the text of a menu entry, which puts it in line with the separators. The compact theme leaves almost none.</summary>
    private static readonly Thickness MenuPadding = new(12, 4);

    /// <summary>Creates the styles.</summary>
    /// <returns>Styles in order of precedence.</returns>
    internal static Styles Create() =>
    [
        new Style(static selector => selector.OfType<Button>().Class(Danger))
        {
            Setters =
            {
                new Setter(TemplatedControl.BackgroundProperty, new DynamicResourceExtension(Palette.Danger)),
                new Setter(TemplatedControl.ForegroundProperty, new DynamicResourceExtension(Palette.OnDanger)),
            },
        },
        Hovered(":pointerover"),
        Hovered(":pressed"),
        new Style(static selector => selector.OfType<ListBox>().Class(Dense).Descendant().OfType<ListBoxItem>())
        {
            Setters = { new Setter(TemplatedControl.PaddingProperty, DensePadding), new Setter(Avalonia.Layout.Layoutable.MinHeightProperty, 0D) },
        },
        new Style(static selector => selector.OfType<CalendarDayButton>())
        {
            Setters =
            {
                new Setter(Avalonia.Layout.Layoutable.MinWidthProperty, DaySize),
                new Setter(Avalonia.Layout.Layoutable.MinHeightProperty, DaySize),
                new Setter(TemplatedControl.FontSizeProperty, DayTextSize),
            },
        },

        // The text box inside a selection box has a background of its own when it is disabled, which made the box much darker than the others.
        Clear(static selector => selector.OfType<ComboBox>().Class(Disabled).Template().OfType<TextBox>().Name(TypedChoice).Template().OfType<Border>().Name("PART_BorderElement")),
        new Style(static selector => selector.OfType<ComboBox>().PropertyEquals(ComboBox.IsEditableProperty, true).Template().OfType<TextBox>().Name(TypedChoice))
        {
            // The keyboard is in this text box, so screen readers need the name there too. The template puts the text at the top of a box with a fixed height.
            Setters =
            {
                new Setter(AutomationProperties.NameProperty, new TemplateBinding(AutomationProperties.NameProperty)),
                new Setter(AutomationProperties.HelpTextProperty, new TemplateBinding(AutomationProperties.HelpTextProperty)),
                new Setter(Avalonia.Layout.Layoutable.VerticalAlignmentProperty, Avalonia.Layout.VerticalAlignment.Stretch),
                new Setter(TextBox.VerticalContentAlignmentProperty, Avalonia.Layout.VerticalAlignment.Center),
            },
        },
        TipBeside(static selector => selector.Is<Button>(), PlacementMode.BottomEdgeAlignedLeft),
        TipBeside(static selector => selector.Is<ComboBox>(), PlacementMode.BottomEdgeAlignedLeft),
        TipBeside(static selector => selector.Is<TextBox>(), PlacementMode.BottomEdgeAlignedLeft),
        TipBeside(static selector => selector.Is<MenuItem>(), PlacementMode.RightEdgeAlignedTop),
        new Style(static selector => selector.Is<MenuItem>()) { Setters = { new Setter(TemplatedControl.PaddingProperty, MenuPadding) } },

        // Only a style with a condition takes precedence over the values of a template.
        Clear(static selector => selector.OfType<CalendarItem>().PropertyEquals(Visual.IsVisibleProperty, true).Template().OfType<Border>().Name("BackgroundLayer")),
        Clear(static selector => selector.OfType<CalendarDayButton>().Class(":inactive").Template().OfType<Border>().Name("Root")),
    ];

    /// <summary>Puts the text of selection boxes at the height of the text in text boxes.</summary>
    /// <param name="resources">Resources of the application.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static void AlignChoices(IResourceDictionary resources) => resources["ComboBoxPadding"] = ChoicePadding;

    /// <summary>Shows tooltips beside a control. At the lower edge of the screen, a tooltip at the pointer moves over the control and takes the click that is meant for it.</summary>
    /// <param name="selector">Finds the controls.</param>
    /// <param name="side">Side on which there usually is space.</param>
    /// <returns>The style.</returns>
    private static Style TipBeside(Func<Selector?, Selector> selector, PlacementMode side) => new(selector)
    {
        Setters = { new Setter(ToolTip.PlacementProperty, side), new Setter(ToolTip.VerticalOffsetProperty, 0D) },
    };

    /// <summary>Removes a gray area of the Fluent theme, which does not suit the colors of the application.</summary>
    /// <param name="selector">Finds the area.</param>
    /// <returns>The style.</returns>
    private static Style Clear(Func<Selector?, Selector> selector) => new(selector) { Setters = { new Setter(Border.BackgroundProperty, Avalonia.Media.Brushes.Transparent) } };

    /// <summary>Keeps the colors of a destructive button while the pointer is over it.</summary>
    /// <param name="state">Pseudo-class.</param>
    /// <returns>The style.</returns>
    private static Style Hovered(string state) => new(
        selector => selector.OfType<Button>().Class(Danger).Class(state).Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"))
    {
        Setters =
        {
            new Setter(ContentPresenter.BackgroundProperty, new DynamicResourceExtension(Palette.Danger)),
            new Setter(ContentPresenter.ForegroundProperty, new DynamicResourceExtension(Palette.OnDanger)),
            new Setter(Visual.OpacityProperty, HoverOpacity),
        },
    };
}

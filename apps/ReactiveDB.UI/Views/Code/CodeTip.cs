// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Media;
using ReactiveDB.UI.State.Code;

namespace ReactiveDB.UI.Views.Code;

/// <summary>Shows help beside a place of an editor without taking the keyboard.</summary>
internal sealed class CodeTip
{
    /// <summary>Radius of the corners.</summary>
    private const double Corner = 4;

    /// <summary>Largest width of a text.</summary>
    private const double TextWidth = 460;

    /// <summary>Most forms of a function that are shown.</summary>
    private const int VisibleForms = 4;

    /// <summary>Space around the text.</summary>
    private static readonly Thickness Inset = new(10, 7);

    /// <summary>Popup over the editor.</summary>
    private readonly Popup _popup;

    /// <summary>Displayed texts.</summary>
    private readonly StackPanel _content = new() { Spacing = 4 };

    /// <summary>Initializes a new instance of the <see cref="CodeTip"/> class.</summary>
    /// <param name="owner">Editor.</param>
    /// <param name="isAbove">Whether the help stays above the text.</param>
    internal CodeTip(Control owner, bool isAbove)
    {
        var border = new Border { Child = _content, Padding = Inset, BorderThickness = new(1), CornerRadius = new(Corner), IsHitTestVisible = false };
        _ = Build.Paint(border, Border.BackgroundProperty, Palette.Chrome);
        _ = Build.Paint(border, Border.BorderBrushProperty, Palette.Border);
        _popup = new()
        {
            Child = border,
            PlacementTarget = owner,
            Placement = PlacementMode.AnchorAndGravity,
            PlacementAnchor = isAbove ? PopupAnchor.TopLeft : PopupAnchor.BottomLeft,
            PlacementGravity = isAbove ? PopupGravity.TopRight : PopupGravity.BottomRight,
            PlacementConstraintAdjustment = PopupPositionerConstraintAdjustment.FlipY | PopupPositionerConstraintAdjustment.SlideX,
            ShouldUseOverlayLayer = true,
            IsLightDismissEnabled = false,
        };
    }

    /// <summary>Gets the popup, which belongs to the tree of the editor.</summary>
    internal Control View => _popup;

    /// <summary>Gets a value indicating whether help is visible.</summary>
    internal bool IsOpen => _popup.IsOpen;

    /// <summary>Hides the help.</summary>
    internal void Close() => _popup.IsOpen = false;

    /// <summary>Shows a function.</summary>
    /// <param name="function">Function.</param>
    /// <param name="argument">Argument that is written, or null to describe the whole function.</param>
    /// <param name="area">Place in the editor.</param>
    internal void Show(CodeFunction function, int? argument, in Rect area)
    {
        _content.Children.Clear();
        var forms = Forms(function, argument);
        for (var index = 0; index < Math.Min(forms.Count, VisibleForms); index++)
        {
            _content.Children.Add(CreateSignature(forms[index], argument));
        }

        if (forms.Count > VisibleForms)
        {
            _content.Children.Add(Build.Label($"and {forms.Count - VisibleForms:N0} more forms", Palette.Muted));
        }

        if (function.Description.Length != 0)
        {
            _content.Children.Add(CreateText(function.Description));
        }

        Open(area);
    }

    /// <summary>Shows a title with an explanation.</summary>
    /// <param name="title">Title, such as a column with its type.</param>
    /// <param name="text">Explanation, or an empty text.</param>
    /// <param name="area">Place in the editor.</param>
    internal void Show(string title, string text, in Rect area)
    {
        _content.Children.Clear();
        _content.Children.Add(CreateSignature(title, null));
        if (text.Length != 0)
        {
            _content.Children.Add(CreateText(text));
        }

        Open(area);
    }

    /// <summary>Lists the forms that have enough arguments first.</summary>
    /// <param name="function">Function.</param>
    /// <param name="argument">Argument that is written, or null.</param>
    /// <returns>The forms.</returns>
    private static List<string> Forms(CodeFunction function, int? argument)
    {
        var fitting = new List<string>();
        var others = new List<string>();
        foreach (var signature in function.Signatures)
        {
            var isFitting = argument is not { } written || signature.Contains("...", StringComparison.Ordinal) || Arguments(signature).Count > written;
            (isFitting ? fitting : others).Add(signature);
        }

        fitting.AddRange(others);
        return fitting;
    }

    /// <summary>Finds the arguments of a signature.</summary>
    /// <param name="signature">Signature.</param>
    /// <returns>Place and length of each argument.</returns>
    private static List<(int Start, int Length)> Arguments(string signature)
    {
        var arguments = new List<(int Start, int Length)>();
        var depth = 0;
        var start = signature.IndexOf('(', StringComparison.Ordinal) + 1;
        for (var index = start; index < signature.Length && depth >= 0; index++)
        {
            var character = signature[index];
            if (depth == 0 && character is ',' or ')')
            {
                arguments.Add((start, index - start));
                start = index + 1;
            }

            depth = character switch
            {
                '(' => depth + 1,
                ')' => depth - 1,
                _ => depth,
            };
        }

        return arguments;
    }

    /// <summary>Creates a wrapped explanation.</summary>
    /// <param name="text">Explanation.</param>
    /// <returns>The text.</returns>
    private static TextBlock CreateText(string text)
    {
        var block = Build.Text(text, Palette.Muted);
        block.MaxWidth = TextWidth;
        return block;
    }

    /// <summary>Creates a signature whose present argument stands out.</summary>
    /// <param name="signature">Signature.</param>
    /// <param name="argument">Argument, or null.</param>
    /// <returns>The text.</returns>
    private static TextBlock CreateSignature(string signature, int? argument)
    {
        var block = Build.Text(string.Empty);
        block.FontFamily = Build.Monospace;
        block.MaxWidth = TextWidth;
        var arguments = Arguments(signature);
        if (argument is not { } written || arguments.Count == 0)
        {
            block.Text = signature;
            return block;
        }

        var (start, length) = arguments[Math.Min(written, arguments.Count - 1)];
        block.Inlines = [new Run(signature[..start]), new Run(signature[start..(start + length)]) { FontWeight = FontWeight.Bold }, new Run(signature[(start + length)..])];
        return block;
    }

    /// <summary>Opens the popup at a place.</summary>
    /// <param name="area">Place in the editor.</param>
    private void Open(in Rect area)
    {
        _popup.PlacementRect = area;
        _popup.IsOpen = true;
    }
}

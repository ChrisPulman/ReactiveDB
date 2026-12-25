// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Input.TextInput;
using ReactiveDB.UI.State.Code;

namespace ReactiveDB.UI.Views.Code;

/// <summary>Connects an editor to input methods, which compose characters from several keys.</summary>
/// <param name="editor">Editor.</param>
internal sealed class CodeInputClient(CodeEditor editor) : TextInputMethodClient
{
    /// <inheritdoc/>
    public override Visual TextViewVisual => editor;

    /// <inheritdoc/>
    public override bool SupportsPreedit => true;

    /// <inheritdoc/>
    public override bool SupportsSurroundingText => true;

    /// <summary>Gets the text of the line with the caret.</summary>
    public override string SurroundingText => editor.Buffer.Text[editor.Buffer.Caret.Line];

    /// <inheritdoc/>
    public override Rect CursorRectangle => editor.CaretArea;

    /// <summary>Gets or sets the selected columns in the line with the caret.</summary>
    public override TextSelection Selection
    {
        get
        {
            var selection = editor.Buffer.Selection;
            var line = selection.Caret.Line;

            return new(selection.Start.Line == line ? selection.Start.Column : 0, selection.End.Line == line ? selection.End.Column : SurroundingText.Length);
        }

        set
        {
            var line = editor.Buffer.Caret.Line;
            editor.Buffer.Selection = new(new CodePosition(line, value.Start), new(line, value.End));
        }
    }

    /// <summary>Gets the text that is still being composed.</summary>
    internal string Preedit { get; private set; } = string.Empty;

    /// <inheritdoc/>
    public override void SetPreeditText(string? preeditText)
    {
        Preedit = preeditText ?? string.Empty;
        editor.InvalidateVisual();
        RaiseCursorRectangleChanged();
    }

    /// <summary>Tells the input method that the caret moved.</summary>
    internal void Follow()
    {
        RaiseCursorRectangleChanged();
        RaiseSurroundingTextChanged();
        RaiseSelectionChanged();
    }
}

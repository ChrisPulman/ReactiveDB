// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;

namespace ReactiveDB.UI.Views.Code;

/// <summary>Describes an editor to screen readers. The value is the text, and the help text reads the line with the caret.</summary>
/// <param name="owner">Editor.</param>
internal sealed class CodeEditorPeer(CodeEditor owner) : ControlAutomationPeer(owner), IValueProvider
{
    /// <summary>Longest text given to a screen reader. Longer texts are read line by line.</summary>
    private const int MaximumLength = 100_000;

    /// <summary>Value reported last.</summary>
    private string _reported = string.Empty;

    /// <summary>Gets a value indicating whether the text cannot be changed.</summary>
    public bool IsReadOnly => false;

    /// <summary>Gets the text, or the line with the caret in a very long text.</summary>
    public string Value => owner.Buffer.Text.Length <= MaximumLength ? owner.Buffer.Text.ToString() : owner.Buffer.Text[owner.Buffer.Caret.Line];

    /// <summary>Replaces the text as one step that can be undone.</summary>
    /// <param name="value">New text.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void SetValue(string? value) => owner.Buffer.Replace(default, owner.Buffer.Text.End, value ?? string.Empty);

    /// <summary>Tells screen readers about a changed text.</summary>
    internal void Report()
    {
        var value = Value;
        RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, _reported, value);
        _reported = value;
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Edit;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    protected override string GetClassNameCore() => nameof(CodeEditor);

    /// <inheritdoc/>
    protected override string GetHelpTextCore()
    {
        var caret = owner.Buffer.Caret;
        var line = owner.Buffer.Text[caret.Line];
        return string.Create(CultureInfo.CurrentCulture, $"Line {caret.Line + 1:N0} of {owner.Buffer.Text.Count:N0}, column {caret.Column + 1:N0}: {(line.Length == 0 ? "empty" : line)}");
    }
}

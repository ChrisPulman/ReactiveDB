// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Threading;
using ReactiveDB.UI.State.Code;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Concurrency;
using ReactiveUI.Primitives.Disposables;

namespace ReactiveDB.UI.Views.Code;

/// <summary>Marks the statement at the caret, so that it is visible what a command would run.</summary>
internal sealed class CodeStatementMarker : IDisposable
{
    /// <summary>Longest text that is divided at once. Longer ones wait for a pause and use a worker thread.</summary>
    private const int DirectLength = 100_000;

    /// <summary>Pause in typing before a long text is divided again.</summary>
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(250);

    /// <summary>Editor with the text.</summary>
    private readonly CodeEditor _editor;

    /// <summary>Subscriptions to the editor.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <summary>Divided version of the text.</summary>
    private int _version = -1;

    /// <summary>Divided text.</summary>
    private string _text = string.Empty;

    /// <summary>Statements of the divided text.</summary>
    private List<CodeStatement> _statements = [];

    /// <summary>Initializes a new instance of the <see cref="CodeStatementMarker"/> class.</summary>
    /// <param name="editor">Editor.</param>
    private CodeStatementMarker(CodeEditor editor) => _editor = editor;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _subscriptions.Dispose();

    /// <summary>Follows an editor.</summary>
    /// <param name="editor">Editor.</param>
    /// <returns>The marker.</returns>
    internal static CodeStatementMarker Create(CodeEditor editor)
    {
        var marker = new CodeStatementMarker(editor);
        var scheduler = AvaloniaScheduler.For(Dispatcher.UIThread);
        _ = editor.Buffer.Changed.Throttle(Delay).ObserveOn(scheduler).Subscribe(splice => _ = marker.RefreshAsync()).DisposeWith(marker._subscriptions);
        _ = editor.Buffer.Moved.Subscribe(_ => marker.OnMoved()).DisposeWith(marker._subscriptions);
        return marker;
    }

    /// <summary>Finds the statement at the caret. Later typing and moves of the caret do not count, because a long text takes time.</summary>
    /// <returns>Its start and text, or null when the text contains none.</returns>
    internal async Task<(int Start, string Sql)?> FindAsync()
    {
        var caret = _editor.Buffer.Text.Offset(_editor.Buffer.Caret);
        var (text, statements) = await DivideAsync();
        return CodeStatements.At(statements, caret, text) is { } statement
            ? (statement.Start, text[statement.Start..statement.End])
            : null;
    }

    /// <summary>Marks the statement after the caret moved. A long text that changed waits for a pause.</summary>
    private void OnMoved()
    {
        if (_version == _editor.Buffer.Text.Version || _editor.Buffer.Text.Length <= DirectLength)
        {
            _ = RefreshAsync();
        }
        else
        {
            _editor.Active = null;
        }
    }

    /// <summary>Divides the text and marks the statement at the caret.</summary>
    /// <returns>Completion of the mark.</returns>
    private async Task RefreshAsync()
    {
        await UpdateAsync();
        var text = _editor.Buffer.Text;
        var found = _version == text.Version && _statements.Count > 1 ? CodeStatements.At(_statements, text.Offset(_editor.Buffer.Caret), _text) : null;
        _editor.Active = found is { } statement ? new(text.Position(statement.Start), text.Position(statement.End)) : null;
    }

    /// <summary>Divides the text until the present one is known.</summary>
    /// <returns>Completion of the division.</returns>
    private async Task UpdateAsync()
    {
        while (_version != _editor.Buffer.Text.Version)
        {
            _ = await DivideAsync();
        }
    }

    /// <summary>Divides the present text unless that happened already.</summary>
    /// <returns>The text of this moment and its statements.</returns>
    private async Task<(string Text, List<CodeStatement> Statements)> DivideAsync()
    {
        var version = _editor.Buffer.Text.Version;
        if (_version == version)
        {
            return (_text, _statements);
        }

        var (text, syntax) = (_editor.Buffer.Text.ToString(), _editor.Syntax);
        var statements = text.Length <= DirectLength ? CodeStatements.Split(syntax, text) : await Task.Run(() => CodeStatements.Split(syntax, text));
        if (version > _version)
        {
            (_version, _text, _statements) = (version, text, statements);
        }

        return (text, statements);
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Code;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Disposables;

namespace ReactiveDB.UI.Views.Code;

/// <summary>Helps to write SQL: it proposes names, shows the arguments of functions and explains names below the pointer.</summary>
internal sealed class CodeAssistant : IDisposable
{
    /// <summary>Time for which the pointer rests before a name is explained.</summary>
    private static readonly TimeSpan HoverDelay = TimeSpan.FromMilliseconds(450);

    /// <summary>Editor with the text.</summary>
    private readonly CodeEditor _editor;

    /// <summary>Source of the editor.</summary>
    private readonly IDataSession _session;

    /// <summary>Returns the schema that is searched first.</summary>
    private readonly Func<string?> _schema;

    /// <summary>Visible proposals.</summary>
    private readonly CompletionPopup _proposals;

    /// <summary>Arguments of the function at the caret.</summary>
    private readonly CodeTip _arguments;

    /// <summary>Explanation of the name below the pointer.</summary>
    private readonly CodeTip _hover;

    /// <summary>Waits until the pointer rests.</summary>
    private readonly DispatcherTimer _rest = new() { Interval = HoverDelay };

    /// <summary>Subscriptions to the editor.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <summary>Place of the pointer.</summary>
    private Point _pointer;

    /// <summary>Whether the user asked for the visible proposals.</summary>
    private bool _isAsked;

    /// <summary>Whether a proposal is being inserted.</summary>
    private bool _isInserting;

    /// <summary>Initializes a new instance of the <see cref="CodeAssistant"/> class.</summary>
    /// <param name="editor">Editor.</param>
    /// <param name="session">Source.</param>
    /// <param name="schema">Returns the schema that is searched first.</param>
    private CodeAssistant(CodeEditor editor, IDataSession session, Func<string?> schema)
    {
        _editor = editor;
        _session = session;
        _schema = schema;
        _proposals = CompletionPopup.Create(editor, Accept);
        _arguments = new(editor, true);
        _hover = new(editor, false);
    }

    /// <summary>Gets the popups, which must be in the tree of the editor.</summary>
    internal IReadOnlyList<Control> Views => [_proposals.View, _arguments.View, _hover.View];

    /// <summary>Gets the visible proposals.</summary>
    internal CompletionPopup Proposals => _proposals;

    /// <summary>Gets the names of the source.</summary>
    private SourceNames Names => SourceNames.Of(_session);

    /// <inheritdoc/>
    public void Dispose()
    {
        _subscriptions.Dispose();
        _rest.Stop();
        Close();
    }

    /// <summary>Follows an editor.</summary>
    /// <param name="editor">Editor.</param>
    /// <param name="session">Source.</param>
    /// <param name="schema">Returns the schema that is searched first.</param>
    /// <returns>The assistant.</returns>
    internal static CodeAssistant Create(CodeEditor editor, IDataSession session, Func<string?> schema)
    {
        var assistant = new CodeAssistant(editor, session, schema);
        _ = editor.Typed.Subscribe(assistant.OnTyped).DisposeWith(assistant._subscriptions);
        _ = editor.Buffer.Moved.Subscribe(_ => assistant.OnMoved()).DisposeWith(assistant._subscriptions);
        _ = editor.Scrolled.Subscribe(_ => assistant._hover.Close()).DisposeWith(assistant._subscriptions);
        editor.LostFocus += (_, _) => assistant.Close();
        editor.GotFocus += (_, _) => _ = assistant.Names.ReadAsync();
        editor.PointerMoved += (_, e) => assistant.OnPointer(e.GetPosition(editor), e.GetCurrentPoint(editor).Properties.IsLeftButtonPressed);
        editor.PointerExited += (_, _) => assistant.OnPointer(default, true);
        assistant._rest.Tick += (_, _) => assistant.Explain();
        return assistant;
    }

    /// <summary>Handles a key before the editor.</summary>
    /// <param name="key">Key.</param>
    /// <param name="modifiers">Modifiers.</param>
    /// <returns>Whether the key was used.</returns>
    internal bool HandleKey(Key key, KeyModifiers modifiers)
    {
        _hover.Close();
        if (key is Key.Escape)
        {
            // Names that arrive later must not open the list again.
            _isAsked = false;
        }

        if (_proposals.HandleKey(key, modifiers))
        {
            return true;
        }

        if (key is Key.Escape && _arguments.IsOpen)
        {
            _arguments.Close();
            return true;
        }

        if (key is not Key.Space || !Gestures.IsCommand(modifiers))
        {
            return false;
        }

        if ((modifiers & KeyModifiers.Shift) == 0)
        {
            _ = ProposeAsync();
        }
        else
        {
            ShowArguments(Read());
        }

        return true;
    }

    /// <summary>Returns the function at the caret.</summary>
    /// <returns>The function whose name or arguments are at the caret, or null.</returns>
    internal CodeFunction? FunctionAtCaret()
    {
        var excerpt = Read();
        var functions = Names.Latest.Functions;
        var token = excerpt.Tokens.Find(token => token.Start <= excerpt.Offset && token.End >= excerpt.Offset);
        var named = token.Length == 0 ? null : functions.Find(CodeNames.Unquote(token.In(excerpt.Text)));
        return named ?? (CodeCall.Find(excerpt, functions) is { } call ? functions.Find(call.Name) : null);
    }

    /// <summary>Shows proposals because the user asked, also when nothing is typed.</summary>
    /// <returns>Completion after the names of the source are known.</returns>
    internal async Task ProposeAsync()
    {
        _isAsked = true;
        ShowProposals(Read());
        var (version, names) = (_editor.Buffer.Text.Version, Names.Latest);
        if (ReferenceEquals(await Names.ReadAsync(), names) || version != _editor.Buffer.Text.Version || !_isAsked || !_editor.IsFocused)
        {
            return;
        }

        ShowProposals(Read(), true);
    }

    /// <summary>Hides everything, also what is still looked up.</summary>
    internal void Close()
    {
        _isAsked = false;
        _proposals.Close();
        _arguments.Close();
        _hover.Close();
    }

    /// <summary>Counts the letters that a proposal replaces.</summary>
    /// <param name="excerpt">Statement at the caret.</param>
    /// <returns>Letters before the caret, with an opening quote.</returns>
    private static int Typed(CodeExcerpt excerpt) => excerpt.Offset - CompletionPlace.Find(excerpt).Start;

    /// <summary>Reads the statement at the caret.</summary>
    /// <returns>The statement.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private CodeExcerpt Read() => CodeExcerpt.Read(_editor.Buffer.Text, _editor.States, _editor.Syntax, _editor.Buffer.Caret);

    /// <summary>Follows typed text.</summary>
    /// <param name="text">Text.</param>
    private void OnTyped(string text)
    {
        if (text.Length == 0)
        {
            return;
        }

        var character = text[^1];
        var excerpt = Read();
        if (!_proposals.IsOpen && (char.IsLetter(character) || character is '_' or '.'))
        {
            _isAsked = false;
            _ = Names.ReadAsync();
            ShowProposals(excerpt);
        }

        if (character is '(' or ',')
        {
            ShowArguments(excerpt);
        }
    }

    /// <summary>Follows the caret while help is visible.</summary>
    private void OnMoved()
    {
        _hover.Close();
        if (_isInserting || (!_proposals.IsOpen && !_arguments.IsOpen))
        {
            return;
        }

        var excerpt = Read();
        if (_proposals.IsOpen)
        {
            ShowProposals(excerpt);
        }

        if (_arguments.IsOpen)
        {
            ShowArguments(excerpt);
        }
    }

    /// <summary>Shows proposals for the caret.</summary>
    /// <param name="excerpt">Statement at the caret.</param>
    /// <param name="keepsChoice">Whether a proposal that the user has moved to stays selected.</param>
    private void ShowProposals(CodeExcerpt excerpt, bool keepsChoice = false)
    {
        if (_editor.Syntax.Language is CodeLanguage.Plain || _editor.Buffer.Selection.IsEmpty is false)
        {
            _proposals.Close();
            return;
        }

        var completion = new CodeCompletion(_editor.Syntax, _session.Dialect, Names.Latest, _schema());
        var found = completion.Find(excerpt, _isAsked);
        _proposals.Show(found, _editor.CaretArea.Translate(new(-(excerpt.Offset - found.Start) * _editor.Font.Cell, 0)), keepsChoice);
    }

    /// <summary>Shows the arguments of the function at the caret.</summary>
    /// <param name="excerpt">Statement at the caret.</param>
    private void ShowArguments(CodeExcerpt excerpt)
    {
        var functions = Names.Latest.Functions;
        if (!excerpt.IsCode || CodeCall.Find(excerpt, functions) is not { } call || functions.Find(call.Name) is not { } function)
        {
            _arguments.Close();
            return;
        }

        _arguments.Show(function, call.Argument, _editor.CaretArea);
    }

    /// <summary>Inserts a proposal.</summary>
    /// <param name="item">Proposal.</param>
    private void Accept(CompletionItem item)
    {
        var buffer = _editor.Buffer;
        var end = buffer.Caret;
        var start = new CodePosition(end.Line, Math.Max(0, end.Column - Typed(Read())));
        var text = item.Insert;
        var line = buffer.Text[end.Line];
        if (text.EndsWith('(') && end.Column < line.Length && line[end.Column] is '(')
        {
            text = text[..^1];
        }

        _isInserting = true;
        buffer.Replace(start, end, text);
        _isInserting = false;
        ShowArguments(Read());
    }

    /// <summary>Follows the pointer.</summary>
    /// <param name="point">Place in the editor.</param>
    /// <param name="isBusy">Whether the user selects text or left the editor.</param>
    private void OnPointer(Point point, bool isBusy)
    {
        _hover.Close();
        _rest.Stop();
        if (isBusy)
        {
            return;
        }

        _pointer = point;
        _rest.Start();
    }

    /// <summary>Explains the name below the pointer.</summary>
    private void Explain()
    {
        _rest.Stop();
        if (_proposals.IsOpen || _editor.Syntax.Language is CodeLanguage.Plain || _pointer.X < _editor.Gutter)
        {
            return;
        }

        var place = _editor.PositionAt(_pointer);
        var excerpt = CodeExcerpt.Read(_editor.Buffer.Text, _editor.States, _editor.Syntax, place);
        var index = excerpt.Tokens.FindIndex(token => token.Start <= excerpt.Offset && token.End > excerpt.Offset);
        if (index < 0)
        {
            return;
        }

        var area = new Rect(_pointer.X, _editor.CaretArea.Y + ((place.Line - _editor.Buffer.Caret.Line) * _editor.Font.LineHeight), 1, _editor.Font.LineHeight);
        var names = Names.Latest;
        if (excerpt.Tokens[index].Kind is CodeTokenKind.Function && names.Functions.Find(CodeNames.Unquote(excerpt.Tokens[index].In(excerpt.Text))) is { } function)
        {
            _hover.Show(function, null, area);
        }
        else if (CodeMeaning.Find(excerpt, index, names, _schema()) is { } meaning)
        {
            _hover.Show(meaning.Title, meaning.Text, area);
        }
    }
}

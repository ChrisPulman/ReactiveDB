// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Code;
using ReactiveDB.UI.State.Code.Formatting;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Queries;

/// <summary>Arranges the SQL of an editor over lines.</summary>
/// <param name="work">Receives the result.</param>
/// <param name="steps">Knows whether the user has continued with something else.</param>
internal sealed class QueryFormat(WorkTracker work, UserSteps steps)
{
    /// <summary>Longest text that is arranged without leaving the interface thread.</summary>
    private const int DirectLength = 50_000;

    /// <summary>Arranges the selection or the whole script as one step that can be undone. The caret stays at its word.</summary>
    /// <param name="view">Editor.</param>
    /// <returns>Completion of the change.</returns>
    internal async Task RunAsync(QueryView view)
    {
        var (buffer, syntax) = (view.Editor.Buffer, view.Editor.Syntax);
        if (syntax.Language is CodeLanguage.Plain)
        {
            work.Report("This source does not use SQL.");
            return;
        }

        var version = buffer.Text.Version;
        var selection = buffer.Selection;
        var (start, end) = selection.IsEmpty ? (default, buffer.Text.End) : (selection.Start, selection.End);
        var text = buffer.Text.Slice(start, end);
        var arranged = text.Length <= DirectLength ? SqlFormatter.Format(syntax, text) : await Task.Run(() => SqlFormatter.Format(syntax, text));
        if (buffer.Text.Version != version)
        {
            work.Report("The text changed before it was arranged. Select \"Format SQL\" again.");
            return;
        }

        if (arranged == text)
        {
            work.Report("The SQL is arranged already.");
            return;
        }

        var written = selection.IsEmpty ? SqlFormatter.Written(text, buffer.Text.Offset(selection.Caret)) : 0;
        buffer.Replace(start, end, arranged);
        buffer.Selection = selection.IsEmpty ? new(buffer.Text.Position(SqlFormatter.Place(arranged, written))) : new(start, buffer.Caret);
        if (!steps.IsLate)
        {
            view.FocusEditor();
        }
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using Avalonia.Threading;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Sources;
using ReactiveDB.UI.Views.Sources;

namespace ReactiveDB.UI.Features.Sources;

/// <summary>Asks which field identifies a row of a table that a .NET application created, and remembers the answers for the file.</summary>
/// <param name="shell">Application.</param>
/// <param name="memory">Remembered answers.</param>
/// <param name="path">Full path of the database.</param>
/// <param name="asksAgain">Whether earlier answers are only suggestions.</param>
internal sealed class KeyQuestion(AppShell shell, SourceMemory memory, string path, bool asksAgain)
{
    /// <summary>Text between the example values of a field.</summary>
    private const string Separator = "  ·  ";

    /// <summary>Longest example value.</summary>
    private const int ExampleLength = 40;

    /// <summary>Number of keys and clicks before the database was opened, or when the latest question was answered.</summary>
    private long _inputs = shell.Inputs;

    /// <summary>Answers a question while the database opens on a worker thread.</summary>
    /// <param name="table">Table.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The field, or null to keep every distinct row.</returns>
    /// <exception cref="KeyQuestionCanceledException">The user canceled.</exception>
    internal async Task<string?> AskAsync(UnknownTable table, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await Dispatcher.UIThread.InvokeAsync(() => AskAsync(table)).ConfigureAwait(false);
    }

    /// <summary>Shows the first values of a field, which often tell whether it identifies a row.</summary>
    /// <param name="field">Field.</param>
    /// <param name="rows">First rows as JSON text.</param>
    /// <returns>Example values.</returns>
    private static string Examples(string field, IReadOnlyList<string> rows)
    {
        var values = new List<string>(rows.Count);
        foreach (var row in rows)
        {
            using var document = JsonDocument.Parse(row);
            if (!document.RootElement.TryGetProperty(field, out var value))
            {
                continue;
            }

            var text = value.ValueKind is JsonValueKind.Null ? "null" : value.ToString();
            values.Add(text.Length <= ExampleLength ? text : $"{text.AsSpan(0, ExampleLength)}…");
        }

        return string.Join(Separator, values);
    }

    /// <summary>Lists the fields of a table and the choice without a field.</summary>
    /// <param name="table">Table.</param>
    /// <param name="wanted">Field to select, or null for none.</param>
    /// <param name="selected">Receives the position of the selected choice.</param>
    /// <returns>The choices.</returns>
    private static List<ChoiceItem> Choices(UnknownTable table, string? wanted, out int selected)
    {
        var choices = new List<ChoiceItem>(table.Fields.Count + 1);
        selected = table.Fields.Count;
        foreach (var field in table.Fields)
        {
            selected = field == wanted ? choices.Count : selected;
            choices.Add(new(field == table.Suggested ? $"{field} (suggested)" : field, Examples(field, table.Sample), field));
        }

        choices.Add(new("No field identifies a row", "Every distinct row is kept."));
        return choices;
    }

    /// <summary>Uses the remembered answer, or asks.</summary>
    /// <param name="table">Table.</param>
    /// <returns>The field, or null to keep every distinct row.</returns>
    /// <exception cref="KeyQuestionCanceledException">The user canceled.</exception>
    private async Task<string?> AskAsync(UnknownTable table)
    {
        string? earlier = null;
        var isKnown = memory.Find(path).Keys?.TryGetValue(table.Name, out earlier) is true && table.Problem is null;
        if (isKnown && !asksAgain)
        {
            return earlier;
        }

        var choices = Choices(table, isKnown ? earlier : table.Suggested, out var selected);
        var text = $"A .NET application created '{table.Name}' in {Path.GetFileName(path)}. The file does not say which field is different in every row."
            + " Choose it, so that later changes reach the right row. The answer is kept for this file.";
        var answer = await ChoiceDialog.AskAsync(
            shell,
            $"Which field identifies a row of {table.Name}?",
            table.Problem is null ? text : $"{table.Problem} {text}",
            "Use this field",
            choices,
            selected,
            shell.Interrupts(_inputs)) ?? throw new KeyQuestionCanceledException();
        _inputs = shell.Inputs;
        var key = answer.Value as string;
        memory.Update(path, record => record with { Keys = new Dictionary<string, string?>(record.Keys ?? new Dictionary<string, string?>()) { [table.Name] = key } });
        return key;
    }
}

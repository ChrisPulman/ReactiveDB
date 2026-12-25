// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Code;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Queries;

/// <summary>Asks for values and permission before the script of an editor runs.</summary>
/// <param name="shell">Application.</param>
/// <param name="session">Source of the editor.</param>
/// <param name="memory">Earlier values of parameters.</param>
internal sealed class QueryGate(AppShell shell, IDataSession session, ParameterMemory memory)
{
    /// <summary>Longest script that is examined at once. Longer ones use a worker thread.</summary>
    private const int DirectLength = 50_000;

    /// <summary>Dangerous statements that are listed one by one.</summary>
    private const int ListedRisks = 8;

    /// <summary>Longest time to find out how many rows are affected.</summary>
    private static readonly TimeSpan CountPatience = TimeSpan.FromSeconds(1.5);

    /// <summary>Variables that hold a value in the session of the editor.</summary>
    private readonly HashSet<string> _variables = NativeWords.Set();

    /// <summary>Remembers changes of a ReactiveDB database, or null for other sources.</summary>
    private readonly QueryUndo? _undo = session is NativeSession native ? new(native) : null;

    /// <summary>Prepares a script.</summary>
    /// <param name="view">Editor.</param>
    /// <param name="script">Script.</param>
    /// <returns>The script with its values, or null when it must not run.</returns>
    internal async Task<QueryScript?> PrepareAsync(QueryView view, QueryScript script)
    {
        var syntax = view.Editor.Syntax;
        if (syntax.Language is CodeLanguage.Plain)
        {
            return script;
        }

        var isConfirmed = !shell.Settings.State.Value.ConfirmDestructive;
        var (markers, risks) = script.Sql.Length <= DirectLength ? Examine() : await Task.Run(Examine);
        var ready = script with { Markers = markers.Items.Count == 0 ? null : markers, Track = _undo?.Track(view, script.Sql) };
        if (view.IsStopping || (risks.Count > 0 && !await ConfirmAsync(view, risks)))
        {
            return null;
        }

        return markers.Items.Count == 0 ? ready : await AskAsync(ready, markers.Items);

        (CodeParameters Markers, List<CodeRisk> Risks) Examine() => (CodeParameters.Read(syntax, script.Sql, _variables), isConfirmed ? [] : CodeRisks.Find(syntax, script.Sql));
    }

    /// <summary>Names the target of a statement, with its schema when another statement has a target of the same name.</summary>
    /// <param name="risks">Dangerous statements.</param>
    /// <param name="index">Zero-based position.</param>
    /// <returns>The name.</returns>
    private static string Label(List<CodeRisk> risks, int index)
    {
        for (var other = 0; other < risks.Count; other++)
        {
            if (other != index && risks[other].Target == risks[index].Target)
            {
                return string.Join('.', risks[index].Name);
            }
        }

        return risks[index].Target;
    }

    /// <summary>Tells whether dangerous statements can be undone.</summary>
    /// <param name="view">Editor.</param>
    /// <param name="risks">Dangerous statements.</param>
    /// <returns>The text.</returns>
    private static string Note(QueryView view, List<CodeRisk> risks)
    {
        if (!view.InTransaction)
        {
            return "A statement that is finished cannot always be undone.";
        }

        return view.Editor.Syntax.Language is CodeLanguage.MySql && risks.Exists(static risk => risk.ChangesStructure)
            ? "This server also saves the open transaction at once, so that nothing can be undone."
            : "You can still undo it with Roll back until the transaction ends.";
    }

    /// <summary>Asks for the values of parameters.</summary>
    /// <param name="script">Script.</param>
    /// <param name="parameters">Its parameters.</param>
    /// <returns>The script with values, or null when the user canceled.</returns>
    private async Task<QueryScript?> AskAsync(QueryScript script, List<CodeParameter> parameters)
    {
        var form = ParameterForm.Create(parameters.ConvertAll(parameter => (parameter.Label, memory[session, parameter.Label])));
        var values = new Dictionary<string, object?>();
        var done = await shell.Dialogs.ShowAsync(
            parameters.Count == 1 ? $"Value for {parameters[0].Label}" : $"Values for {parameters.Count} parameters",
            form,
            "Run",
            (_, _) =>
            {
                Read(form.Inputs);
                return Task.CompletedTask;
            },
            new() { Start = () => form.Focus(0) });
        return done ? script with { Parameters = values } : null;

        void Read(IReadOnlyList<ParameterInput> inputs)
        {
            for (var index = 0; index < inputs.Count; index++)
            {
                values[parameters[index].Key] = Convert(inputs[index], index);
                memory.Remember(session, parameters[index].Label, inputs[index]);
            }
        }

        object? Convert(ParameterInput input, int index)
        {
            try
            {
                return input.Value();
            }
            catch (InputException)
            {
                form.Focus(index);
                throw;
            }
        }
    }

    /// <summary>Asks before a script removes or changes everything in an object.</summary>
    /// <param name="view">Editor.</param>
    /// <param name="risks">Dangerous statements.</param>
    /// <returns>Whether the script can run.</returns>
    private async Task<bool> ConfirmAsync(QueryView view, List<CodeRisk> risks)
    {
        var counts = await CountAsync(view.Schema, risks);
        if (view.IsStopping)
        {
            // Nobody has to answer for a script that was stopped while its rows were counted.
            return false;
        }

        var note = Note(view, risks);
        if (risks.Count == 1)
        {
            var rows = counts[0] is { } count ? $"{risks[0].Target} has {count}. " : string.Empty;
            return await shell.Dialogs.ConfirmAsync($"{risks[0].Verb} {risks[0].Target}?", $"{rows}{note}", risks[0].Verb.Split(' ')[0], true);
        }

        var lines = new List<string>();
        for (var index = 0; index < Math.Min(risks.Count, ListedRisks); index++)
        {
            lines.Add($"{risks[index].Verb} {Label(risks, index)}{(counts[index] is { } count ? $" ({count})" : string.Empty)}");
        }

        if (risks.Count > ListedRisks)
        {
            lines.Add($"and {risks.Count - ListedRisks:N0} more");
        }

        lines.Add(string.Empty);
        lines.Add(note);
        return await shell.Dialogs.ConfirmAsync($"Run {risks.Count:N0} statements that remove or change everything?", string.Join(Environment.NewLine, lines), "Run", true);
    }

    /// <summary>Reads how many rows are affected when the catalog knows it quickly.</summary>
    /// <param name="schema">Schema of the editor, or null.</param>
    /// <param name="risks">Dangerous statements.</param>
    /// <returns>Texts such as "about 4,000 rows", or null for unknown numbers.</returns>
    private async Task<string?[]> CountAsync(string? schema, List<CodeRisk> risks)
    {
        var counts = new string?[risks.Count];
        using var limit = new CancellationTokenSource(CountPatience);
        try
        {
            await Task.Run(ReadAsync, limit.Token).WaitAsync(limit.Token);
        }
        catch (Exception error)
        {
            // The question is asked without the number, because waiting longer would not make it safer.
            System.Diagnostics.Trace.TraceInformation($"Rows were not counted: {error.Message}");
        }

        return counts;

        async Task ReadAsync()
        {
            var names = await SourceNames.Of(session).ReadAsync().ConfigureAwait(false);
            for (var index = 0; index < Math.Min(risks.Count, ListedRisks); index++)
            {
                if (!risks[index].RemovesRows || names.Find(risks[index].Name, schema) is not { } known)
                {
                    continue;
                }

                var table = await session.DescribeAsync(known.Item, limit.Token).ConfigureAwait(false);
                counts[index] = table.Rows is { } rows ? $"{(table.IsExactCount ? string.Empty : "about ")}{StatusText.Rows(rows)}" : null;
            }
        }
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Asks for the parameters of a function and runs it.</summary>
internal static class RunForm
{
    /// <summary>Shows the dialog and runs the function.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="routine">Function or procedure.</param>
    /// <returns>First rows of every result, or null when the dialog was closed.</returns>
    internal static async Task<IReadOnlyList<ScriptRows>?> ShowAsync(AppShell shell, IDataSession session, RoutineDetails routine)
    {
        IReadOnlyList<ScriptRows>? result = null;
        var inputs = RoutineCall.Inputs(routine);
        var values = await FormDialog.ShowAsync(shell, new($"Run {routine.Item.Name}", "Run", SqlList.Map(inputs, CreateField))
        {
            Text = inputs.Count == 0 ? $"This {DesignText.Kind(routine.Item)} has no parameters." : "Leave a field empty to use the default value, or no value when there is none.",
            Session = session,
            Sql = Write,
            Loss = State.WorkRequest.Repeat,
            Submit = async (values, _, token) => result = await Task.Run(() => ScriptRows.RunAsync(session, Write(values), token), token).ConfigureAwait(false),
        });
        return values is null ? null : result;

        string Write(FormValues current) => RoutineCall.Write(session.Dialect, routine, parameter => current.Text(parameter.Name));
    }

    /// <summary>Creates the question for a parameter.</summary>
    /// <param name="parameter">Parameter.</param>
    /// <returns>The field.</returns>
    private static FormField CreateField(ParameterModel parameter)
    {
        var type = parameter.Type.Length == 0 ? string.Empty : $" ({parameter.Type})";
        return FormField.Text(parameter.Name, $"{parameter.Name}{type}") with { Placeholder = parameter.Default ?? string.Empty };
    }
}

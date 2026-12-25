// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Joins the steps of a schema change into one script.</summary>
/// <param name="Begin">Statement that starts a transaction.</param>
/// <param name="Commit">Statement that ends it.</param>
/// <param name="Terminator">Text after each statement.</param>
internal sealed record DesignScript(string Begin, string Commit, string Terminator = ";")
{
    /// <summary>Gets the script form of sources that accept standard transaction statements.</summary>
    internal static DesignScript Standard { get; } = new("BEGIN TRANSACTION", "COMMIT");

    /// <summary>Joins steps. Steps that cannot take part in a transaction stay before or after it.</summary>
    /// <param name="steps">Ordered steps.</param>
    /// <param name="isTransactional">Whether the source can roll schema changes back.</param>
    /// <returns>A script that can be run as a whole, empty when there are no steps.</returns>
    internal string Join(IReadOnlyList<DesignStep> steps, bool isTransactional)
    {
        var result = new StringBuilder();
        var isOpen = false;
        for (var index = 0; index < steps.Count; index++)
        {
            var step = steps[index];
            var belongs = isTransactional && !step.OutsideTransaction;
            if (belongs != isOpen && (isOpen || HasSeveral(steps, index)))
            {
                Append(result, belongs ? Begin : Commit);
                isOpen = belongs;
            }

            Append(result, step.Sql);
        }

        if (isOpen)
        {
            Append(result, Commit);
        }

        return result.ToString();
    }

    /// <summary>Reports whether another step follows that belongs to the same transaction. One statement needs none.</summary>
    /// <param name="steps">Ordered steps.</param>
    /// <param name="index">Current step.</param>
    /// <returns>Whether a transaction is useful.</returns>
    private static bool HasSeveral(IReadOnlyList<DesignStep> steps, int index) => index + 1 < steps.Count && !steps[index + 1].OutsideTransaction;

    /// <summary>Appends one statement on its own lines.</summary>
    /// <param name="result">Destination.</param>
    /// <param name="sql">Statement.</param>
    private void Append(StringBuilder result, string sql) => _ = result.Append(sql).Append(Terminator).Append('\n');
}

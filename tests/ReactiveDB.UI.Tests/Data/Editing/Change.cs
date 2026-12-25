// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using ReactiveDB.UI.Data.Editing;

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>Creates row changes from compact text and describes their outcome.</summary>
internal static class Change
{
    /// <summary>Creates a new row.</summary>
    /// <param name="values">Names and values such as "id=4;note=NULL;age=DEFAULT".</param>
    /// <returns>The change.</returns>
    internal static RowChange Insert(string values) => new(RowChangeKind.Insert, null, Values(values));

    /// <summary>Creates a change of a stored row.</summary>
    /// <param name="original">Values as they were read.</param>
    /// <param name="values">Names and new values.</param>
    /// <returns>The change.</returns>
    internal static RowChange Update(object?[] original, string values) => new(RowChangeKind.Update, original, Values(values));

    /// <summary>Creates the removal of a stored row.</summary>
    /// <param name="original">Values as they were read.</param>
    /// <returns>The change.</returns>
    internal static RowChange Delete(object?[] original) => new(RowChangeKind.Delete, original, Values(string.Empty));

    /// <summary>Adds a value with an exact type.</summary>
    /// <param name="change">Change.</param>
    /// <param name="name">Column.</param>
    /// <param name="value">Value.</param>
    /// <returns>The complete change.</returns>
    internal static RowChange With(RowChange change, string name, object? value) =>
        change with { Values = new Dictionary<string, object?>(change.Values, StringComparer.Ordinal) { [name] = value } };

    /// <summary>Describes an outcome.</summary>
    /// <param name="outcome">Outcome.</param>
    /// <returns>The number of stored changes, or the conflicts with the current rows.</returns>
    internal static string Text(ApplyOutcome outcome)
    {
        var text = new StringBuilder().Append(CultureInfo.InvariantCulture, $"{outcome.Applied} stored");
        foreach (var conflict in outcome.Conflicts)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $", conflict {conflict.Index} with {TestRows.Text(conflict.Current)}");
        }

        return text.ToString();
    }

    /// <summary>Describes a rejected change.</summary>
    /// <param name="error">Rejection.</param>
    /// <returns>Position, column and message.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Text(RowChangeException? error) => string.Create(CultureInfo.InvariantCulture, $"{error?.Index} {error?.Column}: {error?.Message}");

    /// <summary>Reads names and values.</summary>
    /// <param name="text">Compact text.</param>
    /// <returns>Values by name.</returns>
    private static Dictionary<string, object?> Values(string text)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var part in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var index = part.IndexOf('=', StringComparison.Ordinal);
            var value = part[(index + 1)..];
            values.Add(part[..index], value is "DEFAULT" ? DefaultValue.Instance : SessionReader.Row(value)[0]);
        }

        return values;
    }
}

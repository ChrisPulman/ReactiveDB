// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Explicit session variables exposed as catalog rows.</summary>
internal sealed partial class SqlInformation
{
    /// <summary>Variable name, value, and inferred SQL type.</summary>
    private static readonly SqlMetadata VariablesMetadata = new("name value logical_type");

    /// <summary>Captures variable state at query binding.</summary>
    /// <param name="session">Current session.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Rows over the captured session.</returns>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    private static IEnumerable<object?[]> VariablesRows(SqlSession session, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return ProjectVariables(session.VariableSnapshot(), token);
    }

    /// <summary>Projects the captured variables.</summary>
    /// <param name="entries">Captured names and values.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Variable metadata rows.</returns>
    private static IEnumerable<object?[]> ProjectVariables(KeyValuePair<string, object?>[] entries, CancellationToken token)
    {
        foreach (var entry in entries)
        {
            token.ThrowIfCancellationRequested();
            yield return [entry.Key, entry.Value, VariableType(entry.Value)];
        }
    }

    /// <summary>Infers a SQL declaration from the stored value.</summary>
    /// <param name="value">The stored value.</param>
    /// <returns>The inferred SQL type, or null for an untyped null.</returns>
    private static string? VariableType(object? value)
    {
        if (value is null)
        {
            return null;
        }

        SqlInferredType type = default;
        type.Observe(value, 0);
        return type.Declaration();
    }
}

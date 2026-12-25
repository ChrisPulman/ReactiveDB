// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>Turns failures into messages that say what the user can do.</summary>
internal static class ErrorText
{
    /// <summary>Selects a message for a failure.</summary>
    /// <param name="error">Failure.</param>
    /// <returns>One readable message.</returns>
    internal static string For(Exception error) => error switch
    {
        AggregateException { InnerExceptions: [var single] } => For(single),
        IOException when error.Message.Contains(".lock", StringComparison.Ordinal) =>
            "This database is already open here or in another program. Close it first, then try again.",
        FileNotFoundException when error.Message.Contains("Microsoft.SqlServer.Types", StringComparison.Ordinal) =>
            "The result has a geography, geometry or hierarchyid column, which cannot be read directly. Convert it in the query, for example with column.ToString().",
        UnauthorizedAccessException => $"Access was denied. {error.Message}",
        OperationCanceledException => "Canceled.",
        _ => error.Message.Trim(),
    };
}

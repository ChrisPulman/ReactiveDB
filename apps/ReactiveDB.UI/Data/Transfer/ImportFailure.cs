// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Explains why a source refused imported rows in the words of the import dialog. The advice of a source is about SQL.</summary>
internal static class ImportFailure
{
    /// <summary>Start of a message of the ReactiveDB writer that names a row.</summary>
    private const string RowMark = "Row ";

    /// <summary>Messages of the engine about keys that exist already.</summary>
    private static readonly string[] Duplicates = ["Duplicate primary key", "Duplicate value for UNIQUE"];

    /// <summary>Explains a refused key.</summary>
    /// <param name="error">Failure of the source.</param>
    /// <param name="mode">How the rows are stored.</param>
    /// <returns>The explanation, or null when the failure has another reason.</returns>
    internal static InputException? Explain(Exception error, ImportMode mode)
    {
        if (ServerErrors.Classify(error) is not ServerFault.Duplicate && !Array.Exists(Duplicates, text => error.Message.Contains(text, StringComparison.Ordinal)))
        {
            return null;
        }

        var end = error.Message.StartsWith(RowMark, StringComparison.Ordinal) ? error.Message.IndexOf(':', StringComparison.Ordinal) : -1;
        var row = end < 0 ? "A row" : error.Message[..end];
        return new(
            mode is ImportMode.Add
                ? $"{row} has a key that is stored already. Nothing was imported. Update existing rows, or add only rows with a new key."
                : $"{row} has the same key as another one. Nothing was imported. Choose another key column, or leave out rows with errors.",
            error);
    }
}

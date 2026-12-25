// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>Progress of a running operation.</summary>
/// <param name="Text">What is done, such as a row count, or null to keep the previous text.</param>
/// <param name="Fraction">Completed part from zero to one, or null when the total is unknown.</param>
internal sealed record WorkProgress(string? Text, double? Fraction = null)
{
    /// <summary>Describes a number of rows.</summary>
    /// <param name="rows">Finished rows.</param>
    /// <param name="total">Expected rows, or null when unknown.</param>
    /// <returns>The progress.</returns>
    internal static WorkProgress Rows(long rows, long? total = null)
    {
        var fraction = total is > 0 ? Math.Min(1, (double)rows / total.Value) : (double?)null;
        return new(StatusText.Rows(rows), fraction);
    }
}

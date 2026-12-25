// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Links;

/// <summary>One entry in the activity of a shared database.</summary>
/// <param name="Time">Start.</param>
/// <param name="Client">Name of the client, or how it was recognized.</param>
/// <param name="Address">Network address.</param>
/// <param name="Operation">Requested name, or an empty string for a connection that was refused.</param>
/// <param name="Rows">Returned or changed rows, or null when the operation did not finish.</param>
/// <param name="Duration">Time until the answer was complete.</param>
/// <param name="Result">Outcome in plain words.</param>
/// <param name="IsProblem">Whether the client did not get what it asked for.</param>
internal sealed record LinkCall(
    DateTimeOffset Time,
    string Client,
    string Address,
    string Operation,
    long? Rows,
    TimeSpan Duration,
    string Result,
    bool IsProblem)
{
    /// <summary>Gets the fingerprint of an invited client, which stays the same when its name changes, or null.</summary>
    internal string? Fingerprint { get; init; }
}

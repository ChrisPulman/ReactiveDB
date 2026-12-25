// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>Describes an operation before it starts.</summary>
/// <param name="Text">Present-tense description, such as "Backing up shop.dbrx".</param>
/// <param name="Exclusive">Source that allows only one such operation at a time, or null to run beside everything else.</param>
internal sealed record WorkRequest(string Text, object? Exclusive = null)
{
    /// <summary>Loss of an operation that leaves nothing behind when it stops.</summary>
    internal const string Repeat = "It has to be started again.";

    /// <summary>Gets a sentence that tells what is lost when the operation stops, or null when it only reads for the display. The application asks before it closes during the others.</summary>
    internal string? Loss { get; init; }

    /// <summary>Gets a source that is read until the operation ends, or null. It cannot be closed meanwhile, but everything else can use it.</summary>
    internal object? Uses { get; init; }
}

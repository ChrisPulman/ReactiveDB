// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State.Code;

namespace ReactiveDB.UI.Views;

/// <summary>A part of an editor that runs.</summary>
/// <param name="Sql">Text to run.</param>
/// <param name="Origin">Its start in the editor, or -1 for a command that is not part of the text.</param>
internal sealed record QueryScript(string Sql, int Origin)
{
    /// <summary>Gets the parameters of the text, or null when it has none.</summary>
    internal CodeParameters? Markers { get; init; }

    /// <summary>Gets the values of parameters, or null.</summary>
    internal IReadOnlyDictionary<string, object?>? Parameters { get; init; }

    /// <summary>Gets a function that runs the script and remembers what it changed, or null.</summary>
    internal Func<Func<CancellationToken, ValueTask>, CancellationToken, ValueTask>? Track { get; init; }

    /// <summary>Gets the text that is sent to the source.</summary>
    internal string Sent => Markers?.Sql ?? Sql;

    /// <summary>Converts a place in the sent text to a place in the editor's text.</summary>
    /// <param name="position">Offset in <see cref="Sent"/>.</param>
    /// <returns>Offset in <see cref="Sql"/>.</returns>
    internal int Original(int position) => Markers?.Original(position) ?? position;
}

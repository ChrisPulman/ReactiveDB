// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Guides;

namespace ReactiveDB.UI.State.Guides;

/// <summary>A question that can be opened again.</summary>
/// <param name="Name">Name chosen by the user.</param>
/// <param name="Source">Name of the source.</param>
/// <param name="Location">Location of the source without credentials.</param>
/// <param name="Question">Parts of the question.</param>
internal sealed record SavedQuestion(string Name, string Source, string Location, Question Question)
{
    /// <summary>Reports whether the question was saved for a source.</summary>
    /// <param name="session">Open source.</param>
    /// <returns>Whether both have the same location.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool IsFor(Data.IDataSession session) => session.Location == Location && session.Name == Source;
}

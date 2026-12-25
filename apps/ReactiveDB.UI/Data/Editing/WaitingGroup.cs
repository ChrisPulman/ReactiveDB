// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Changes that a table refused, which can succeed after other changes of the same transaction.</summary>
/// <param name="Writer">Writer of the table.</param>
/// <param name="Changes">Refused changes.</param>
/// <param name="Run">Stores the changes and returns the affected rows.</param>
/// <param name="Error">Why they were refused.</param>
internal sealed record WaitingGroup(
    NativeEditWriter Writer,
    List<PlannedChange> Changes,
    Func<List<PlannedChange>, CancellationToken, ValueTask<long>> Run,
    Exception Error);

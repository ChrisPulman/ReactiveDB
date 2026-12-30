// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.TwoComputers;

/// <summary>Defines the two halves and deadline of one acceptance case.</summary>
/// <param name="Name">Case identifier and summary.</param>
/// <param name="Host">Host-side action.</param>
/// <param name="Check">Checker-side action.</param>
/// <param name="Timeout">Optional case time limit.</param>
internal sealed record AcceptanceCase(
    string Name,
    Func<CaseContext, CancellationToken, Task<string>> Host,
    Func<CaseContext, CancellationToken, Task<string>> Check,
    TimeSpan? Timeout = null);

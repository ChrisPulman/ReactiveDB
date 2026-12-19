// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.PowerLoss;

/// <summary>A disk image that a sudden power loss could leave behind.</summary>
/// <param name="Name">Export and disk serial name.</param>
/// <param name="Window">Index of the flush window.</param>
/// <param name="Durable">Number of leading log entries that are durable.</param>
/// <param name="Persisted">Indices of unflushed in-flight entries that reached the medium.</param>
/// <param name="Cut">Log position of the crash; guest acknowledgements before it must survive.</param>
/// <param name="Kind">How the in-flight subset was chosen.</param>
internal sealed record CrashState(string Name, int Window, int Durable, IReadOnlyList<int> Persisted, int Cut, string Kind);

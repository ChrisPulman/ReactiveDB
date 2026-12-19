// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.PowerLoss;

/// <summary>The verdict for one crash state.</summary>
/// <param name="State">Crash state.</param>
/// <param name="RequiredVersion">Highest acknowledged version that must survive, or -1.</param>
/// <param name="Passed">Whether every check passed.</param>
/// <param name="Report">Guest report.</param>
internal sealed record StateResult(CrashState State, long RequiredVersion, bool Passed, string Report);

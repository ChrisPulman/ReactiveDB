// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Features.Sources;

/// <summary>The outcome of opening a database file.</summary>
/// <param name="Session">Open database, or null.</param>
/// <param name="Problem">Why it could not be opened.</param>
/// <param name="Reason">Explanation of the problem.</param>
internal sealed record OpenAttempt(NativeSession? Session, OpenProblem Problem = OpenProblem.None, string Reason = "");

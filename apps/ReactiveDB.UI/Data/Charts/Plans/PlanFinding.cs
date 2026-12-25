// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts.Plans;

/// <summary>Something about a plan that is worth a look.</summary>
/// <param name="Text">Plain sentence.</param>
/// <param name="IsProblem">Whether the query may be slow because of it.</param>
/// <param name="Advice">Suggested change, or null.</param>
internal sealed record PlanFinding(string Text, bool IsProblem, PlanAdvice? Advice = null);

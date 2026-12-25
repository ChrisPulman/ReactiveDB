// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>A reusable SQL function without a programming language.</summary>
/// <param name="Parameters">Parameters in order.</param>
/// <param name="Body">Expression, or a query when it returns rows.</param>
/// <param name="ReturnsRows">Whether it is used like a table.</param>
internal sealed record RoutineModel(IReadOnlyList<RoutineParameter> Parameters, string Body, bool ReturnsRows = false);

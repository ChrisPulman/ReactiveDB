// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Guides;

/// <summary>A column of one of the tables of a question.</summary>
/// <param name="Table">Name of the table within the question.</param>
/// <param name="Name">Exact column name.</param>
internal sealed record QuestionColumn(string Table, string Name);

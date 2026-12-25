// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Two columns whose values are equal in rows that belong together.</summary>
/// <param name="Left">Column of an earlier table.</param>
/// <param name="Column">Column of the table that owns the link.</param>
internal sealed record QuestionLink(QuestionColumn Left, string Column);

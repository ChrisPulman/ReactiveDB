// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Guides;

/// <summary>A sort key of the answer.</summary>
/// <param name="Label">Name in the answer.</param>
/// <param name="Descending">Whether the largest values come first.</param>
internal sealed record QuestionSort(string Label, bool Descending);

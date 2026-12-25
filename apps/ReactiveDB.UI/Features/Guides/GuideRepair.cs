// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Features.Guides;

/// <summary>Something that a query needs and that the user can create, or create again, with one button.</summary>
/// <param name="Failure">Part of the message with which the query fails when it is missing.</param>
/// <param name="Text">Explanation while it is missing.</param>
/// <param name="Create">Text of the button while it is missing.</param>
/// <param name="Update">Text of the button afterwards.</param>
/// <param name="Sql">Script that creates it.</param>
internal sealed record GuideRepair(string Failure, string Text, string Create, string Update, string Sql);

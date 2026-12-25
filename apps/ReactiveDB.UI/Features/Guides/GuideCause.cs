// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Features.Guides;

/// <summary>A failure of a query that a script of its task ends.</summary>
/// <param name="Failure">Part of the message with which the query fails.</param>
/// <param name="Text">Explanation, shown in place of the failure.</param>
/// <param name="Action">Text of the button that runs the script.</param>
internal sealed record GuideCause(string Failure, string Text, string Action);

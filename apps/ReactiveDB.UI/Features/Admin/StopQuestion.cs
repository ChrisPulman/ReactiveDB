// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Features.Admin;

/// <summary>Texts around stopping a session, in which {0} stands for the session.</summary>
/// <param name="Title">Question.</param>
/// <param name="Text">Consequence.</param>
/// <param name="Action">Button text.</param>
/// <param name="Done">Message of success.</param>
internal sealed record StopQuestion(string Title, string Text, string Action, string Done);

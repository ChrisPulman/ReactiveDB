// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>A message about a finished operation.</summary>
/// <param name="Text">Message, or an empty string for none.</param>
/// <param name="IsError">Whether the user must notice a failure.</param>
internal readonly record struct Notice(string Text, bool IsError);

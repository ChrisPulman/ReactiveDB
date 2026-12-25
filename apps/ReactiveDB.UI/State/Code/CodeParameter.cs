// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>A parameter of a script.</summary>
/// <param name="Key">Name that its value is sent with.</param>
/// <param name="Label">Parameter as it is written, or a number for a question mark.</param>
internal readonly record struct CodeParameter(string Key, string Label);

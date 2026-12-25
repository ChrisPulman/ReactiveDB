// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Stored;

/// <summary>The value of a parameter that is stored with a query.</summary>
/// <param name="Label">Parameter as it is written.</param>
/// <param name="Text">Entered text.</param>
/// <param name="Type">Selected type.</param>
internal sealed record SavedParameter(string Label, string Text, string Type);

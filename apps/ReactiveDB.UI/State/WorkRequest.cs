// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>Describes an operation before it starts.</summary>
/// <param name="Text">Present-tense description, such as "Backing up shop.dbrx".</param>
/// <param name="Exclusive">Source that allows only one such operation at a time, or null to run beside everything else.</param>
internal sealed record WorkRequest(string Text, object? Exclusive = null);

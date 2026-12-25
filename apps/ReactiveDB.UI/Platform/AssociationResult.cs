// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Platform;

/// <summary>Reports the outcome of changing the file association.</summary>
/// <param name="State">The outcome.</param>
/// <param name="Message">A sentence suitable for display.</param>
internal sealed record AssociationResult(AssociationState State, string Message);

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Stores a converted row with a declared or hidden identity.</summary>
/// <param name="Key">Index key.</param>
/// <param name="Values">Values in declaration order.</param>
internal sealed record SqlRecord(object Key, object?[] Values);

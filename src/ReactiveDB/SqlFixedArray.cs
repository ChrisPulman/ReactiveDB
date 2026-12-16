// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;

namespace ReactiveDB;

/// <summary>Marks an owned SQL list as a fixed-length array.</summary>
/// <param name="items">Owned array elements.</param>
internal sealed class SqlFixedArray(object?[] items) : ReadOnlyCollection<object?>(items);

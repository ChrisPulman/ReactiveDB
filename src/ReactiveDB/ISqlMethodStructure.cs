// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes a structure derived from the rows of one table version.</summary>
internal interface ISqlMethodStructure
{
    /// <summary>Gets the number of indexed rows.</summary>
    long Count { get; }

    /// <summary>Gets the estimated retained bytes.</summary>
    long EstimatedBytes { get; }
}

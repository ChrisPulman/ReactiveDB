// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Identifies the selected writer-schema branch of a general Avro union.</summary>
/// <param name="BranchIndex">Zero-based position in the ordered union schema.</param>
/// <param name="Value">Value of the selected type, including null for the null branch.</param>
/// <remarks>Two-branch unions containing null use their unwrapped payload instead.</remarks>
[System.Diagnostics.DebuggerDisplay("Branch {BranchIndex}")]
public readonly record struct AvroUnion(int BranchIndex, object? Value);

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A FlatBuffers vector of structs made only of 64-bit words, such as FieldNode, Buffer and Block.</summary>
/// <param name="Count">Number of structs.</param>
/// <param name="Words">Little-endian words of every struct in order.</param>
internal readonly record struct ArrowFlatStructs(int Count, long[] Words);

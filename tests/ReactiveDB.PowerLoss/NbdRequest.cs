// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.PowerLoss;

/// <summary>One decoded NBD transmission request.</summary>
/// <param name="Type">Command type.</param>
/// <param name="Fua">Whether force unit access was requested.</param>
/// <param name="Cookie">Client cookie echoed in the reply.</param>
/// <param name="Offset">Byte offset.</param>
/// <param name="Length">Byte length.</param>
internal readonly record struct NbdRequest(ushort Type, bool Fua, ulong Cookie, long Offset, int Length);

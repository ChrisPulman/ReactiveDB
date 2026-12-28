// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes the encryption of an open database without exposing key material.</summary>
/// <param name="KeyId">Identifier of the wrapping key of the current envelope.</param>
/// <param name="EnvelopeRevision">Number of envelopes written for this database. Every rotation increases it.</param>
/// <param name="Generation">Checkpoint generation. Every full rewrite increases it.</param>
/// <param name="RotationPending">Whether an interrupted data key rotation left content under the previous data key.</param>
[System.Diagnostics.DebuggerDisplay("KeyId = {KeyId}, Generation = {Generation}")]
public readonly record struct DatabaseEncryptionStatus(string KeyId, long EnvelopeRevision, long Generation, bool RotationPending);

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views.Tables;

/// <summary>Names of the choices and versions in a view of conflicts.</summary>
/// <param name="KeepMine">Choice that stores the values of the user.</param>
/// <param name="KeepCurrent">Choice that keeps the stored values.</param>
/// <param name="Original">Heading of the values before both changes.</param>
/// <param name="Mine">Heading of the values of the user.</param>
/// <param name="Current">Heading of the stored values.</param>
internal sealed record ConflictWords(string KeepMine, string KeepCurrent, string Original, string Mine, string Current);

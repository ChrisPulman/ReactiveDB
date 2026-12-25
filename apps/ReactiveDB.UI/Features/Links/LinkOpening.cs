// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;

namespace ReactiveDB.UI.Features.Links;

/// <summary>A shared database that was just connected.</summary>
/// <param name="Session">Connected database.</param>
/// <param name="Invitation">Used invitation.</param>
/// <param name="IsRemembered">Whether it can be opened again without the invitation.</param>
internal sealed record LinkOpening(LinkSession Session, LinkInvitation Invitation, bool IsRemembered);

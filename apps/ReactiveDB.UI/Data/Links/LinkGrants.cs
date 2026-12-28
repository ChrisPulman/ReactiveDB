// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Links;

/// <summary>Rules and the evaluations that were started under them, so that no client joins an evaluation of other rules.</summary>
/// <param name="Rules">Operations and clients.</param>
/// <param name="Subscriptions">Observations shared only within one database host and these rules.</param>
internal sealed record LinkGrants(LinkRules Rules, DatabaseLinkSubscriptionManager Subscriptions);

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if !NET11_0_OR_GREATER
using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data.Links;

/// <summary>Keeps repeated connections of a database link working on .NET 10.</summary>
internal static class LinkResumption
{
    /// <summary>
    /// Starts every TLS session anew. .NET 10 does not report the client certificate of a resumed session, so ReactiveDB would refuse
    /// every connection after the first one. The runtime reads this setting only once, before its first TLS connection.
    /// </summary>
    [ModuleInitializer]
    internal static void Disable() => AppContext.SetSwitch("System.Net.Security.DisableTlsResume", true);
}
#endif

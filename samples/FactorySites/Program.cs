// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography.X509Certificates;
using FactorySites;

using var shutdown = new CancellationTokenSource();

Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    shutdown.Cancel();
};

try
{
    if (args is ["setup", var output, var central, var first, var second])
    {
        SiteConfig.Setup(output, central, first, second);
        await Console.Out.WriteLineAsync("Created central, a and b directories. Listeners default to loopback.").ConfigureAwait(false);
        return 0;
    }

    if (args is not (["run", _] or ["run", _, "--lab"]))
    {
        await Console.Error.WriteLineAsync("Use setup DIR CENTRAL_DNS A_DNS B_DNS or run SITE_DIR [--lab]").ConfigureAwait(false);
        return 1;
    }

    var directory = args[1];
    var config = SiteConfig.Read(directory);
    var key = $"FACTORY_{config.Role.ToUpperInvariant()}_PASSWORD";
    var password = Environment.GetEnvironmentVariable(key);
    if (string.IsNullOrWhiteSpace(password))
    {
        throw new InvalidOperationException($"Set {key} before starting this site.");
    }

    var mode = args[^1] == "--lab" ? X509RevocationMode.NoCheck : X509RevocationMode.Online;
    using var transport = new SiteTransport(directory, password, mode);
    await Site.RunAsync(directory, config, transport, shutdown.Token).ConfigureAwait(false);
    return 0;
}
catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
{
    return 0;
}
catch (Exception error)
{
    await Console.Error.WriteLineAsync(error.Message).ConfigureAwait(false);
    return 1;
}

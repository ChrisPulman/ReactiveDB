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

    if (args is ["enroll", var created, var role, var host, .. var port] && port.Length <= 1)
    {
        var (path, fingerprint) = Enrollment.Create(created, role, host, port is [var number] ? number : null);
        await Console.Out.WriteLineAsync($"Created the private keys of {role}. They stay in this directory.").ConfigureAwait(false);
        await Console.Out.WriteLineAsync($"Public file for the peers: {path}").ConfigureAwait(false);
        await Console.Out.WriteLineAsync($"SHA-256 of the public file: {fingerprint}").ConfigureAwait(false);
        return 0;
    }

    if (args is ["import", var site, var file, var expected])
    {
        var peer = Enrollment.Import(site, file, expected);
        await Console.Out.WriteLineAsync($"Imported {peer.Role} at {peer.Host}:{peer.Port}. Client certificate SHA-256: {peer.Fingerprint}").ConfigureAwait(false);
        return 0;
    }

    if (args is not (["run", _] or ["run", _, "--lab"]))
    {
        await Console.Error.WriteLineAsync(
            "Use enroll SITE_DIR ROLE DNS_NAME [PORT], import SITE_DIR PUBLIC_FILE SHA256, "
            + "setup DIR CENTRAL_DNS A_DNS B_DNS or run SITE_DIR [--lab]").ConfigureAwait(false);
        return 1;
    }

    var directory = args[1];
    var config = SiteConfig.Read(directory);
    var key = SiteConfig.PasswordVariable(config.Role);
    var password = Environment.GetEnvironmentVariable(key);
    if (string.IsNullOrWhiteSpace(password))
    {
        throw new InvalidOperationException($"Set {key} before starting this site.");
    }

    if (config.Notice is { } notice)
    {
        await Console.Error.WriteLineAsync(notice).ConfigureAwait(false);
    }

    var mode = args[^1] == "--lab" ? X509RevocationMode.NoCheck : X509RevocationMode.Online;
    using var transport = new SiteTransport(directory, password, config.Peers, mode);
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

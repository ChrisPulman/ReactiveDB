// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Net;

namespace ReactiveDB.TwoComputers;

/// <summary>Settings for the host and checker commands.</summary>
/// <param name="IsHost">Whether this is the host command.</param>
/// <param name="Directory">Local identity path.</param>
/// <param name="Peer">Public peer identity line.</param>
/// <param name="BindAddress">Host listener address.</param>
/// <param name="HostName">Checker destination and expected TLS name.</param>
/// <param name="Port">Base port preceding the case data port and the site port of the checker.</param>
/// <param name="Minutes">Maximum host lifetime in minutes.</param>
/// <param name="ReportPath">Report output path.</param>
/// <param name="SameComputer">Whether a same-computer run is allowed.</param>
internal sealed record Settings(
    bool IsHost,
    string Directory,
    string Peer,
    IPAddress BindAddress,
    string HostName,
    int Port,
    int Minutes,
    string ReportPath,
    bool SameComputer)
{
    /// <summary>Longest accepted host lifetime in minutes.</summary>
    private const int MinutesPerDay = 1_440;

    /// <summary>Host options that accept a value.</summary>
    private static readonly string[] HostOptions = ["--peer", "--port", "--bind", "--minutes"];

    /// <summary>Checker options that accept a value.</summary>
    private static readonly string[] CheckOptions = ["--peer", "--port", "--host", "--report"];

    /// <summary>Parses settings for the selected role.</summary>
    /// <param name="args">Command-line arguments.</param>
    /// <returns>The validated command settings.</returns>
    /// <exception cref="ArgumentException">The command or an argument is invalid.</exception>
    internal static Settings Parse(string[] args)
    {
        if (args.Length < 2 || args[0] is not ("host" or "check"))
        {
            throw new ArgumentException(
                "Usage: identity <directory> <dns name> | host <directory> --peer <line> --bind <address> --port <first port> --minutes <n> | "
                + "check <directory> --peer <line> --host <name> --port <first port> [--report <file>] [--same-computer]");
        }

        var isHost = args[0] == "host";
        var (options, sameComputer) = ParseOptions(args, isHost);
        var port = GetInt(options, "--port", 1, IPEndPoint.MaxPort - CaseContext.SitePortOffset);
        var peer = Require(options, "--peer");

        if (isHost)
        {
            var bind = IPAddress.Parse(Require(options, "--bind"));
            var minutes = GetInt(options, "--minutes", 1, MinutesPerDay);
            return new(true, args[1], peer, bind, string.Empty, port, minutes, string.Empty, false);
        }

        var host = Require(options, "--host");
        var report = options.GetValueOrDefault("--report", "two-computer-acceptance.json");
        return new(false, args[1], peer, IPAddress.None, host, port, 0, report, sameComputer);
    }

    /// <summary>Parses and validates options accepted by the selected role.</summary>
    /// <param name="args">Command-line arguments.</param>
    /// <param name="isHost">Whether the host command was selected.</param>
    /// <returns>The option map and development flag.</returns>
    /// <exception cref="ArgumentException">An option is invalid, missing, or repeated.</exception>
    private static (Dictionary<string, string> Options, bool SameComputer) ParseOptions(string[] args, bool isHost)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        var sameComputer = false;
        var allowed = isHost ? HostOptions : CheckOptions;

        for (var index = 2; index < args.Length; index++)
        {
            var key = args[index];
            if (!isHost && key == "--same-computer" && !sameComputer)
            {
                sameComputer = true;
                continue;
            }

            index++;
            if (Array.IndexOf(allowed, key) < 0 || index == args.Length || args[index].StartsWith("--", StringComparison.Ordinal)
                || !options.TryAdd(key, args[index]))
            {
                throw new ArgumentException($"Invalid, missing or repeated option {key}.");
            }
        }

        return (options, sameComputer);
    }

    /// <summary>Reads a mandatory value.</summary>
    /// <param name="options">Parsed options.</param>
    /// <param name="key">Option name.</param>
    /// <returns>The required option value.</returns>
    /// <exception cref="ArgumentException">The required option is absent.</exception>
    private static string Require(Dictionary<string, string> options, string key) =>
        options.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new ArgumentException($"Missing required option {key}.");

    /// <summary>Reads a mandatory integer within the inclusive limits.</summary>
    /// <param name="options">Parsed options.</param>
    /// <param name="key">Option name.</param>
    /// <param name="minimum">Minimum accepted value.</param>
    /// <param name="maximum">Maximum accepted value.</param>
    /// <returns>The parsed value.</returns>
    /// <exception cref="ArgumentException">The option is absent or outside the accepted range.</exception>
    private static int GetInt(Dictionary<string, string> options, string key, int minimum, int maximum) =>
        int.TryParse(Require(options, key), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
        && value >= minimum && value <= maximum
            ? value
            : throw new ArgumentException($"{key} must be an integer between {minimum} and {maximum}.");
}

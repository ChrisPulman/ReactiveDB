// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Verification;

/// <summary>Decides how the macOS bundles are signed. Either all Apple secrets exist or none.</summary>
internal static class UiMacSwitch
{
    /// <summary>The result with all secrets.</summary>
    internal const string DeveloperId = "developer-id";

    /// <summary>The result without secrets.</summary>
    internal const string AdHoc = "ad-hoc";

    /// <summary>Gets the names of the secrets.</summary>
    internal static string[] Secrets { get; } =
        ["APPLE_CERTIFICATE_P12", "APPLE_CERTIFICATE_PASSWORD", "APPLE_API_KEY_P8", "APPLE_API_KEY_ID", "APPLE_API_ISSUER_ID"];

    /// <summary>Chooses the kind of signature.</summary>
    /// <param name="find">Returns <c>true</c> or <c>false</c> for the name of a secret, never its value.</param>
    /// <returns>The kind of signature.</returns>
    /// <exception cref="InvalidOperationException">Only some of the secrets exist, or the workflow did not say whether one exists.</exception>
    internal static string Select(Func<string, string?> find)
    {
        var missing = new List<string>();
        foreach (var name in Secrets)
        {
            switch (find(name))
            {
                case "true":
                {
                    break;
                }

                case "false":
                {
                    missing.Add(name);
                    break;
                }

                // The text is not shown, because it could be the secret.
                default:
                {
                    throw new InvalidOperationException($"The workflow must set {name} to true or false.");
                }
            }
        }

        if (missing.Count == 0)
        {
            return DeveloperId;
        }

        return missing.Count == Secrets.Length
            ? AdHoc
            : throw new InvalidOperationException(
                $"Apple signing is only partly configured. Add {string.Join(", ", missing)} to the environment 'release', or delete the other Apple secrets.");
    }
}

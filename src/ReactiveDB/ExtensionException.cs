// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reports a refused or failed extension operation without the message or payload of the callback.</summary>
[System.Diagnostics.DebuggerDisplay("{Message,nq}")]
public sealed class ExtensionException : InvalidOperationException
{
    /// <summary>Initializes a new instance of the <see cref="ExtensionException"/> class.</summary>
    public ExtensionException()
        : base("An extension operation failed.")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ExtensionException"/> class.</summary>
    /// <param name="message">Description of the failure.</param>
    public ExtensionException(string? message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ExtensionException"/> class.</summary>
    /// <param name="message">Description of the failure.</param>
    /// <param name="innerException">Underlying failure.</param>
    public ExtensionException(string? message, Exception? innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ExtensionException"/> class.</summary>
    /// <param name="code">Stable reason.</param>
    /// <param name="extensionName">Extension identity, or null before it is known.</param>
    /// <param name="phase">Stage of the failure.</param>
    /// <param name="detail">Description without secrets, paths or callback messages.</param>
    internal ExtensionException(ExtensionErrorCode code, string? extensionName, ExtensionPhase phase, string detail)
        : base(extensionName is null ? $"Extension{code}: {detail}" : $"Extension{code}: {detail} Extension '{extensionName}', phase {phase}.")
    {
        Code = code;
        ExtensionName = extensionName;
        Phase = phase;
        Detail = detail;
    }

    /// <summary>Gets the stable reason.</summary>
    public ExtensionErrorCode Code { get; }

    /// <summary>Gets the stable diagnostic text at the start of the message, such as <c>ExtensionCapabilityDenied</c>.</summary>
    public string DiagnosticCode => $"Extension{Code}";

    /// <summary>Gets the extension identity, or null when it was not supplied.</summary>
    public string? ExtensionName { get; }

    /// <summary>Gets the stage of the failure.</summary>
    public ExtensionPhase Phase { get; }

    /// <summary>Gets a value indicating whether the host policy refused the operation.</summary>
    internal bool IsDenied => Code is ExtensionErrorCode.CapabilityDenied or ExtensionErrorCode.ExperimentalDisabled
        or ExtensionErrorCode.PathDenied or ExtensionErrorCode.EndpointDenied or ExtensionErrorCode.SecretDenied;

    /// <summary>Gets the description without the identity.</summary>
    private string Detail { get; } = string.Empty;

    /// <summary>Replaces a callback failure with a report that keeps only its type and the extension identity.</summary>
    /// <param name="error">Original failure.</param>
    /// <param name="extensionName">Extension identity, or null for a function without an owner.</param>
    /// <param name="phase">Stage of the failure.</param>
    /// <returns>Failure without a sensitive message.</returns>
    internal static ExtensionException Sanitize(Exception error, string? extensionName, ExtensionPhase phase)
    {
        if (error is ExtensionException { Code: not ExtensionErrorCode.Unspecified } known)
        {
            return known.ExtensionName is null ? new(known.Code, extensionName, phase, known.Detail) : known;
        }

        var code = phase == ExtensionPhase.Activation ? ExtensionErrorCode.ActivationFailed : ExtensionErrorCode.ExecutionFailed;
        return new(code, extensionName, phase, $"The callback raised {error.GetType().Name}.");
    }
}

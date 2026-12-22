// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks strict CSV dialect option literal and duplicate validation.</summary>
public sealed class FileDialectValidationTests
{
    /// <summary>Rejects duplicate options including delimiter aliases and mixed casing.</summary>
    /// <param name="options">Duplicated option assignments.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("delim=';', sep=','")]
    [Arguments("delimiter=';', delim=','")]
    [Arguments("sep=';', delimiter=','")]
    [Arguments("quote='x', QUOTE='x'")]
    [Arguments("nullstr='NULL', NULLSTR='NULL'")]
    [Arguments("skip=0, SKIP=0")]
    [Arguments("sample_size=1, SAMPLE_SIZE=1")]
    [Arguments("ignore_errors=false, IGNORE_ERRORS=false")]
    [Arguments("null_padding=false, NULL_PADDING=false")]
    [Arguments("rejects_limit=0, REJECTS_LIMIT=0")]
    public async Task DuplicateDialectOptionsAreRejected(string options) =>
        await Assert.That(() => SqlFileOptions.Parse($"'input.csv', {options}")).Throws<FormatException>();

    /// <summary>Rejects nonliteral, out-of-range and incorrectly typed dialect option values.</summary>
    /// <param name="option">Invalid assignment.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("quote=1")]
    [Arguments("quote='ab'")]
    [Arguments("nullstr=1")]
    [Arguments("skip=-1")]
    [Arguments("skip=2147483648")]
    [Arguments("skip='1'")]
    [Arguments("skip=1.0")]
    [Arguments("skip=١")]
    [Arguments("sample_size=0")]
    [Arguments("sample_size=-2")]
    [Arguments("sample_size=2147483648")]
    [Arguments("sample_size='1'")]
    [Arguments("sample_size=1+1")]
    [Arguments("ignore_errors='true'")]
    [Arguments("ignore_errors=1")]
    [Arguments("null_padding=NULL")]
    [Arguments("null_padding=0")]
    [Arguments("rejects_limit=-1")]
    [Arguments("rejects_limit=9223372036854775808")]
    [Arguments("rejects_limit='0'")]
    [Arguments("rejects_limit=0.0")]
    [Arguments("rejects_limit=١")]
    public async Task InvalidDialectLiteralsAreRejected(string option) =>
        await Assert.That(() => SqlFileOptions.Parse($"'input.csv', {option}")).Throws<FormatException>();

    /// <summary>Accepts integral boundary values and the explicit unlimited sampling sentinel.</summary>
    /// <param name="options">Valid boundary assignments.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("skip=0, sample_size=1, rejects_limit=0")]
    [Arguments("skip=2147483647, sample_size=-1, rejects_limit=9223372036854775807")]
    [Arguments("sample_size=2147483647, ignore_errors=true, null_padding=true")]
    public async Task ValidIntegralBoundariesAreAccepted(string options)
    {
        var parsed = SqlFileOptions.Parse($"'input.csv', {options}");
        await Assert.That(parsed.Paths[0]).IsEqualTo("input.csv");
    }
}

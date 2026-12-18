#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
#:include CoverageGate.cs

using ReactiveDB.Verification;

const string valid = """
<coverage><packages><package name="ReactiveDB"><classes><class filename="src/Example.cs"><lines>
<line number="1" hits="1" branch="false" />
<line number="2" hits="1" branch="true" condition-coverage="100% (2/2)">
<conditions><condition coverage="100%" /></conditions></line>
</lines></class></classes></package></packages></coverage>
""";

const string fullCounts = "(2/2)";

var cases = new string?[]
{
    null, string.Empty, "<coverage>", valid.Replace("ReactiveDB", "Other", StringComparison.Ordinal),
    valid.Replace("lines>", "unknown>", StringComparison.Ordinal),
    valid.Replace("hits=\"1\"", "hits=\"0\"", StringComparison.Ordinal),
    valid.Replace("branch=\"true\"", "branch=\"false\"", StringComparison.Ordinal),
    valid.Replace(fullCounts, "(0/0)", StringComparison.Ordinal),
    valid.Replace(fullCounts, "(2/2", StringComparison.Ordinal),
    valid.Replace(fullCounts, "(+2/2)", StringComparison.Ordinal),
    valid.Replace("100%", "99.99999999999999999999999999999999%", StringComparison.Ordinal),
    valid.Replace(fullCounts, "(99999/100000)", StringComparison.Ordinal),
    valid.Replace("coverage=\"100%\"", "coverage=\"50%\"", StringComparison.Ordinal),
    valid.Replace("conditions>", "unknown>", StringComparison.Ordinal),
};

var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

try
{
    foreach (var value in cases)
    {
        File.Delete(path);
        if (value is not null)
        {
            File.WriteAllText(path, value);
        }

        var rejected = false;
        try
        {
            _ = CoverageGate.Verify(path);
        }
        catch (Exception error) when (error is IOException or System.Xml.XmlException or InvalidDataException)
        {
            rejected = true;
            if (error is InvalidDataException && value is not null
                && (error.Message.Contains("Uncovered line", StringComparison.Ordinal) || error.Message.Contains("Incomplete branch", StringComparison.Ordinal))
                && !error.Message.StartsWith(error.Message.Contains("Uncovered line", StringComparison.Ordinal) ? "src/Example.cs:1:" : "src/Example.cs:2:", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Missing source location diagnostic.", error);
            }
        }

        if (!rejected)
        {
            throw new InvalidOperationException("Accepted incomplete coverage.");
        }
    }

    var missingLocation = valid.Replace(" filename=\"src/Example.cs\"", string.Empty, StringComparison.Ordinal)
        .Replace(" number=\"1\"", string.Empty, StringComparison.Ordinal)
        .Replace("hits=\"1\"", "hits=\"0\"", StringComparison.Ordinal);
    File.WriteAllText(path, missingLocation);
    try
    {
        _ = CoverageGate.Verify(path);
        throw new InvalidOperationException("Accepted uncovered line without location metadata.");
    }
    catch (InvalidDataException error) when (error.Message == "<unknown file>:<unknown line>: Uncovered line.")
    {
    }

    File.WriteAllText(path, valid);
    _ = CoverageGate.Verify(path);
}
finally
{
    File.Delete(path);
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Validates skipped scalar values without materializing their payloads.</summary>
public static partial class AvroFile
{
    /// <summary>Consumes one nonlogical scalar selected by the validated schema.</summary>
    /// <param name="source">Bounded decoded block.</param>
    /// <param name="schema">Validated scalar schema.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <exception cref="InvalidDataException">The scalar encoding is invalid.</exception>
    /// <exception cref="EndOfStreamException">The scalar is truncated.</exception>
    private static void SkipScalar(MemoryStream source, Node schema, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        switch (schema.Kind)
        {
            case "null":
            {
                return;
            }

            case "boolean":
            {
                _ = Boolean(source);
                return;
            }

            case "int":
            {
                _ = Integer(source, token);
                return;
            }

            case "long":
            {
                _ = Long(source, token);
                return;
            }

            case "float":
            {
                SkipScalarPayload(source, sizeof(float));
                return;
            }

            case "double":
            {
                SkipScalarPayload(source, sizeof(double));
                return;
            }

            default:
            {
                SkipScalarVariable(source, schema, token);
                return;
            }
        }
    }

    /// <summary>Consumes a variable-width, fixed or enumeration scalar.</summary>
    /// <param name="source">Bounded decoded block.</param>
    /// <param name="schema">Validated scalar schema.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <exception cref="InvalidDataException">The scalar encoding is invalid.</exception>
    /// <exception cref="EndOfStreamException">The scalar is truncated.</exception>
    private static void SkipScalarVariable(MemoryStream source, Node schema, CancellationToken token)
    {
        switch (schema.Kind)
        {
            case "bytes":
            {
                SkipScalarPayload(source, ByteCount(Long(source, token)));
                return;
            }

            case "string":
            {
                SkipUtf8(source, token);
                return;
            }

            case "enum":
            {
                _ = EnumSymbol(source, schema.Symbols, token);
                return;
            }

            default:
            {
                SkipScalarPayload(source, schema.Size);
                return;
            }
        }
    }

    /// <summary>Advances past a bounded scalar payload without copying it.</summary>
    /// <param name="source">Bounded decoded block.</param>
    /// <param name="length">Validated payload length.</param>
    /// <exception cref="EndOfStreamException">The payload is truncated.</exception>
    private static void SkipScalarPayload(MemoryStream source, int length)
    {
        if (length > source.Length - source.Position)
        {
            throw new EndOfStreamException();
        }

        source.Position += length;
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Portable flat Parquet serialization.</summary>
public static partial class Parquet
{
    /// <summary>Compact protocol structure encoder.</summary>
    private sealed class WriteCompact
    {
        /// <summary>Encoded bytes.</summary>
        private readonly List<byte> _bytes = [];

        /// <summary>Previous field identifier.</summary>
        private int _last;

        /// <summary>Writes an integer field.</summary>
        /// <param name="id">The id argument.</param>
        /// <param name="value">The value argument.</param>
        /// <param name="wide">The wide argument.</param>
        internal void Int(int id, long value, bool wide = false)
        {
            Field(id, wide ? WriteValue6 : WriteValue5);
            _bytes.AddRange(WriteNumber(value));
        }

        /// <summary>Writes a binary field.</summary>
        /// <param name="id">The id argument.</param>
        /// <param name="value">The value argument.</param>
        internal void Binary(int id, string value)
        {
            Field(id, WriteValue8);
            _bytes.AddRange(WriteString(value));
        }

        /// <summary>Writes a binary field without interpreting its bytes as text.</summary>
        /// <param name="id">Field identifier.</param>
        /// <param name="value">Binary value.</param>
        internal void Bytes(int id, byte[] value)
        {
            Field(id, WriteValue8);
            var length = (uint)value.Length;
            while (length >= WriteValue128)
            {
                _bytes.Add((byte)((length & WriteValue127) | WriteValue128));
                length >>= WriteValue7;
            }

            _bytes.Add((byte)length);
            _bytes.AddRange(value);
        }

        /// <summary>Writes a Boolean field, whose value is carried by the field type.</summary>
        /// <param name="id">The id argument.</param>
        /// <param name="value">The value argument.</param>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal void Bool(int id, bool value) => Field(id, value ? 1 : WriteValue2);

        /// <summary>Writes a nested structure.</summary>
        /// <param name="id">The id argument.</param>
        /// <param name="value">The value argument.</param>
        internal void Struct(int id, byte[] value)
        {
            Field(id, WriteValue12);
            _bytes.AddRange(value);
        }

        /// <summary>Writes a collection field.</summary>
        /// <param name="id">The id argument.</param>
        /// <param name="type">The type argument.</param>
        /// <param name="values">The values argument.</param>
        internal void List(int id, int type, List<byte[]> values)
        {
            Field(id, WriteValue9);
            if (values.Count < WriteValue15)
            {
                _bytes.Add((byte)((values.Count << WriteValue4) | type));
            }
            else
            {
                _bytes.Add((byte)(WriteValue240 | type));
                var n = (uint)values.Count;
                while (n >= WriteValue128)
                {
                    _bytes.Add((byte)((n & WriteValue127) | WriteValue128));
                    n >>= WriteValue7;
                }

                _bytes.Add((byte)n);
            }

            foreach (var item in values)
            {
                _bytes.AddRange(item);
            }
        }

        /// <summary>Completes the structure.</summary>
        /// <returns>Complete structure bytes.</returns>
        internal byte[] Finish()
        {
            _bytes.Add(0);
            return _bytes.ToArray();
        }

        /// <summary>Writes the next field header.</summary>
        /// <param name="id">The id argument.</param>
        /// <param name="type">The type argument.</param>
        private void Field(int id, int type)
        {
            _bytes.Add((byte)(((id - _last) << WriteValue4) | type));
            _last = id;
        }
    }
}

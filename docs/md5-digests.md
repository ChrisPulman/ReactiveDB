# Legacy SQL digests

MD5 accepts VARCHAR (strict UTF-8) and BLOB and returns lowercase hexadecimal. MD5_NUMBER returns an unsigned 128-bit integer by reading all sixteen digest bytes in little-endian order. MD5_NUMBER_UPPER reads the first eight bytes as an unsigned 64-bit little-endian integer; MD5_NUMBER_LOWER reads the last eight. These segment names follow digest byte order, rather than the numerical halves of MD5_NUMBER.

For 'abc', the results are 900150983cd24fb0d6963f7d28e17f72, 152195979970564155685860391459828531600, 12704604231530709392 (upper), and 8250560606382298838 (lower). Null propagates; wrong types and argument counts are rejected. This pure C# implementation exists for non-security SQL compatibility and must never protect passwords, integrity or authenticity.

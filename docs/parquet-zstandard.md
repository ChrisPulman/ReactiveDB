# Zstandard page decoding

Compression identifier 6 uses ZstdSharp.Port 0.9.1, a managed implementation. Each page is decoded into the exact declared destination buffer, with a 64 MiB allocation limit. Invalid frames and output size mismatches fail decoding. Dictionary pages and compressed V1/V2 value payloads share this decoder; V2 level bytes remain outside the compressed payload.

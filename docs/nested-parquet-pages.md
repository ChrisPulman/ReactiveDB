# Nested column pages

DecodeNested returns one repetition, definition and value entry per encoded pair. Definitions below the schema maximum produce null values. V1 levels use length-prefixed RLE sections; V2 keeps levels uncompressed and decompresses only values. Page sizes, CRC, dictionary ordering, counts and cancellation are checked.

Schema maxima are supplied as the named tuple (MaxRepetition, MaxDefinition). The first entry starts a row. V1 pages may continue a previous row; V2 pages start at row boundaries and validate their null and row counts. The operation is bounded to 16,777,216 pairs, 64 nesting levels and 64 MiB page payloads.

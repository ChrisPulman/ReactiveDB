# Reading nested Parquet rows

`Parquet.ReadAsync(stream, cancellationToken)` reads physical leaf chunks in schema preorder and reconstructs nested structures, repeated fields, LIST and MAP values. Logical annotations are converted before assembly. Struct fields retain their names and absent values retain nulls.

The reader validates exact physical leaf counts, paths, chunk bounds, level counts and logical row totals. Cancellation applies to reading, decoding, assembly and row enumeration. The caller retains stream ownership. Flat files retain the existing decoding and conservative row group pruning path.

Definition and repetition levels follow the [Parquet nested encoding specification](https://parquet.apache.org/docs/file-format/nestedencoding/).

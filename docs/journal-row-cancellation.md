# Journal row cancellation

Journal serialization and recovery use the checkpoint row codec. With generated array metadata, cancellable operations poll between row converter calls and after the final row. Custom array converters and reference-preserving contracts retain their original array behavior.

A cancelled replay never publishes its partially reconstructed table. Cancelled journal writes retain the prior committed database and durable checkpoint. Deterministic converter tests cancel before a later row can run.

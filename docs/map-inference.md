# Map result types

Materialized map results infer key and value types recursively, including nested maps and structures. Empty maps default both children to INTEGER. MAP constructors retain known list child declarations for projections with no rows. Declared casts retain their target types for null results.

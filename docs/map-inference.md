# Map result types

Map values from mapped application columns infer key and value types recursively, including nested maps and structures. Empty maps default both children to INTEGER. MAP constructors retain known list child declarations for projections with no rows. Declared casts retain their target types for null results.

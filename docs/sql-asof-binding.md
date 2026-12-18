# ASOF condition binding

An ASOF ON clause requires exactly one ordering comparison (>=, >, <=, or <). Operands may be reversed. Additional predicates must compare opposite input columns with equality or IS NOT DISTINCT FROM. OR, residual filters, same-side comparisons, and multiple ordering comparisons are rejected.

Each probe produces at most one matching row, including duplicate reference timestamps. NULL ordering values never match. Ordinary equality excludes NULL partitions; IS NOT DISTINCT FROM allows them. ASOF LEFT JOIN preserves unmatched probes.

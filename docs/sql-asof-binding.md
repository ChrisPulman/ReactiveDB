# ASOF condition binding

An ASOF ON clause requires exactly one ordering comparison (>=, >, <=, or <). Operands may be reversed. Additional predicates must compare opposite input columns with equality or IS NOT DISTINCT FROM. OR, residual filters, same-side comparisons, and multiple ordering comparisons are rejected.

Rejections throw `FormatException` with the message `Invalid ASOF condition '<ON text>': <reason>`. Reasons distinguish a missing ordering comparison, a second ordering comparison, an unsupported operator such as `!=`, `LIKE` or `BETWEEN`, an unsupported connective such as `OR`, constant or same-side operands, and operands that combine both inputs. An ASOF join with no ON or USING clause, or `ASOF CROSS JOIN`, is rejected before the condition is bound.

Each probe produces at most one matching row, including duplicate reference timestamps. NULL ordering values never match. Ordinary equality excludes NULL partitions; IS NOT DISTINCT FROM allows them. ASOF LEFT JOIN preserves unmatched probes.

Among eligible right rows with equal partition and ordering values, the first in the right input's encounter order wins for every direction. The index records each row's encounter position and breaks equal ordering values by that position on both its linear and sorted paths. VALUES lists and derived tables with ORDER BY have a defined encounter order. Inputs without ORDER BY, including tables and views, promise no order, so the selected tie is unspecified for them; order the right input with a complete tie breaker or deduplicate it.

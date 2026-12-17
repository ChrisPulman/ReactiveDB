# Column metadata

PRAGMA table_info('stock') returns cid, name, type, notnull, dflt_value and pk in declaration order. cid starts at zero; notnull and pk are Boolean flags. Primary keys are nonnullable. Defaults retain SQL declaration text. Views expose their projected types without source constraints.

SELECT name FROM pragma_table_info('stock') WHERE cid > 0 ORDER BY cid DESC supports ordinary metadata projection, filtering and ordering against the captured catalog.

# Metadata source binding

QuerySchemaAsync and QueryKeyValueMetadataAsync share scoped source validation with stream data queries. Comments and quoted literals never establish a source. Queries must use the dedicated function over 'input'; catalog sources and mixed metadata layouts are rejected. Scoped CTEs retain normal visibility rules. Schema numeric values and binary key/value metadata retain their native types.

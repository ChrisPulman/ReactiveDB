# Explicit coordinate transformation

The internal ST_Transform binder accepts a managed geometry, source and target strings (EPSG:4326 or EPSG:3857), and optional boolean always_xy. Longitude X and latitude Y are the default. Passing false uses authority axis order: latitude then longitude for EPSG:4326 and easting then northing for EPSG:3857. Z and M and nested shape structure are retained. NULL arguments return NULL. Unsupported identifiers and invalid coordinates throw; coordinates are never clamped. This binder is not registered with SQL dispatch.

# Point spheroid measurements

The internal binder supports ST_Distance_Spheroid(point, point [, ellipsoid]) and ST_DWithin_Spheroid(point, point, threshold [, ellipsoid]). Coordinates explicitly use longitude X and latitude Y in degrees. Distances and thresholds use metres. WGS84 is the default; GRS80 is also supported. NULL arguments propagate NULL. Empty point distance is NULL and empty point proximity is false. Thresholds must be finite and nonnegative. This binder has no SQL registration yet.

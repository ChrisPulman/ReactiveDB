// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code.Functions;

/// <summary>Describes the functions for places and shapes, which the catalog of ReactiveDB does not list. The lines have the form of <see cref="NativeFunctions"/>.</summary>
internal static class SpatialFunctions
{
    /// <summary>Descriptions, below a line that names the category.</summary>
    internal const string Text = """
        #Places and shapes
        st_point(x, y) -> GEOMETRY|Creates a point. For a place on earth, x is its longitude and y its latitude.|SELECT st_point(4.90, 52.37) AS a
        st_geomfromtext(text) -> GEOMETRY|Reads a shape from its text form, such as LINESTRING(0 0, 3 4).|SELECT st_geomfromtext('LINESTRING(0 0, 3 4)') AS a
        st_geomfromgeojson(json) -> GEOMETRY|Reads a shape from GeoJSON.|SELECT st_geomfromgeojson('{"type": "Point", "coordinates": [1, 2]}') AS a
        st_geomfromwkb(bytes) -> GEOMETRY|Reads a shape from its binary form.|SELECT st_geomfromwkb(st_aswkb(st_point(1, 2))) AS a
        st_astext(shape) -> VARCHAR|Writes a shape as text.|SELECT st_astext(st_point(1, 2)) AS a
        st_asgeojson(shape) -> VARCHAR|Writes a shape as GeoJSON.|SELECT st_asgeojson(st_point(1, 2)) AS a
        st_aswkb(shape) -> BLOB|Writes a shape in its binary form.|SELECT st_aswkb(st_point(1, 2)) AS a
        st_asbinary(shape) -> BLOB|Writes a shape in its binary form, like st_aswkb.|SELECT st_asbinary(st_point(1, 2)) AS a
        st_distance_spheroid(first, second) -> DOUBLE|Returns the meters between two points with longitude and latitude.|SELECT st_distance_spheroid(st_point(4.9, 52.4), st_point(-0.1, 51.5)) AS a
        st_dwithin_spheroid(first, second, meters) -> BOOLEAN|Tells whether two places on earth are near each other.|SELECT st_dwithin_spheroid(st_point(4.9, 52.4), st_point(4.8, 52.3), 50000) AS a
        st_contains(area, point) -> BOOLEAN|Tells whether a point is inside an area, not on its border.|SELECT st_contains(st_geomfromtext('POLYGON((0 0, 4 0, 4 3, 0 0))'), st_point(2, 1)) AS a
        st_within(point, area) -> BOOLEAN|Tells whether a point is inside an area, not on its border.|SELECT st_within(st_point(2, 1), st_geomfromtext('POLYGON((0 0, 4 0, 4 3, 0 0))')) AS a
        st_intersects(first, second) -> BOOLEAN|Tells whether a point is inside an area or on its border.|SELECT st_intersects(st_point(0, 0), st_geomfromtext('POLYGON((0 0, 4 0, 4 3, 0 0))')) AS a
        st_area(shape) -> DOUBLE|Returns the area, in the square of the unit of the coordinates.|SELECT st_area(st_geomfromtext('POLYGON((0 0, 4 0, 4 3, 0 3, 0 0))')) AS a
        st_perimeter(shape) -> DOUBLE|Returns the length of the border, in the unit of the coordinates.|SELECT st_perimeter(st_geomfromtext('POLYGON((0 0, 4 0, 4 3, 0 3, 0 0))')) AS a
        st_length(line) -> DOUBLE|Returns the length of a line, in the unit of the coordinates.|SELECT st_length(st_geomfromtext('LINESTRING(0 0, 3 4)')) AS a
        st_centroid(shape) -> GEOMETRY|Returns the point in the middle of a shape.|SELECT st_centroid(st_geomfromtext('POLYGON((0 0, 4 0, 4 3, 0 3, 0 0))')) AS a
        st_envelope(shape) -> GEOMETRY|Returns the smallest upright rectangle around a shape.|SELECT st_envelope(st_geomfromtext('LINESTRING(0 0, 3 4)')) AS a
        st_x(point) -> DOUBLE|Returns the x coordinate of a point.|SELECT st_x(st_point(1, 2)) AS a
        st_y(point) -> DOUBLE|Returns the y coordinate of a point.|SELECT st_y(st_point(1, 2)) AS a
        st_xmin(shape) -> DOUBLE|Returns the smallest x coordinate.|SELECT st_xmin(st_geomfromtext('LINESTRING(0 0, 3 4)')) AS a
        st_xmax(shape) -> DOUBLE|Returns the largest x coordinate.|SELECT st_xmax(st_geomfromtext('LINESTRING(0 0, 3 4)')) AS a
        st_ymin(shape) -> DOUBLE|Returns the smallest y coordinate.|SELECT st_ymin(st_geomfromtext('LINESTRING(0 0, 3 4)')) AS a
        st_ymax(shape) -> DOUBLE|Returns the largest y coordinate.|SELECT st_ymax(st_geomfromtext('LINESTRING(0 0, 3 4)')) AS a
        st_npoints(shape) -> UINTEGER|Counts the points of a shape.|SELECT st_npoints(st_geomfromtext('LINESTRING(0 0, 3 4)')) AS a
        st_numpoints(shape) -> UINTEGER|Counts the points of a shape, like st_npoints.|SELECT st_numpoints(st_geomfromtext('LINESTRING(0 0, 3 4)')) AS a
        st_pointn(line, number) -> GEOMETRY|Returns a point of a line. The first one has the number 1.|SELECT st_pointn(st_geomfromtext('LINESTRING(0 0, 3 4)'), 2) AS a
        st_startpoint(line) -> GEOMETRY|Returns the first point of a line.|SELECT st_startpoint(st_geomfromtext('LINESTRING(0 0, 3 4)')) AS a
        st_endpoint(line) -> GEOMETRY|Returns the last point of a line.|SELECT st_endpoint(st_geomfromtext('LINESTRING(0 0, 3 4)')) AS a
        st_lineinterpolatepoint(line, share) -> GEOMETRY|Returns the point at a share of a line, from 0 to 1.|SELECT st_lineinterpolatepoint(st_geomfromtext('LINESTRING(0 0, 10 0)'), 0.5) AS a
        st_linelocatepoint(line, point) -> DOUBLE|Returns the share of a line that is nearest to a point.|SELECT st_linelocatepoint(st_geomfromtext('LINESTRING(0 0, 10 0)'), st_point(3, 1)) AS a
        st_linesubstring(line, start, end) -> GEOMETRY|Returns the part of a line between two shares.|SELECT st_linesubstring(st_geomfromtext('LINESTRING(0 0, 10 0)'), 0.2, 0.5) AS a
        st_reverse(shape) -> GEOMETRY|Returns the points of a shape in the opposite order.|SELECT st_reverse(st_geomfromtext('LINESTRING(0 0, 3 4)')) AS a
        st_flipcoordinates(shape) -> GEOMETRY|Exchanges x and y, for example when latitude and longitude are mixed up.|SELECT st_flipcoordinates(st_point(1, 2)) AS a
        st_transform(shape, source, target, always_xy) -> GEOMETRY|Converts degrees to the meters of web maps, or back.|SELECT st_transform(st_point(4.9, 52.4), 'EPSG:4326', 'EPSG:3857', true) AS a
        st_geometrytype(shape) -> VARCHAR|Returns the kind of a shape, such as POINT.|SELECT st_geometrytype(st_point(1, 2)) AS a
        st_isempty(shape) -> BOOLEAN|Tells whether a shape has no points.|SELECT st_isempty(st_geomfromtext('POINT EMPTY')) AS a
        """;
}

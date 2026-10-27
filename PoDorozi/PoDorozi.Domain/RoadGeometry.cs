namespace PoDorozi.Domain;

public sealed record RouteProjection(double ProgressMeters, double DistanceMeters, int Segment);
public static class RoadGeometry
{
    public static double Distance(GeoPoint a, GeoPoint b)
    {
        const double rad = Math.PI / 180; var lat = (b.Latitude - a.Latitude) * rad; var lon = (b.Longitude - a.Longitude) * rad;
        var h = Math.Pow(Math.Sin(lat / 2), 2) + Math.Cos(a.Latitude * rad) * Math.Cos(b.Latitude * rad) * Math.Pow(Math.Sin(lon / 2), 2);
        return 6371000 * 2 * Math.Asin(Math.Sqrt(Math.Clamp(h, 0, 1)));
    }
    public static RouteProjection Project(IReadOnlyList<GeoPoint> line, GeoPoint point, double minimumProgress = 0)
    {
        var best = new RouteProjection(0, double.PositiveInfinity, 0); double progress = 0;
        for (var i = 0; i < line.Count - 1; i++) {
            var a = line[i]; var b = line[i + 1]; var length = Distance(a, b);
            var scale = Math.Cos(point.Latitude * Math.PI / 180);
            var dx = (b.Longitude - a.Longitude) * scale; var dy = b.Latitude - a.Latitude;
            var fraction = dx * dx + dy * dy == 0 ? 0 : Math.Clamp(((point.Longitude - a.Longitude) * scale * dx + (point.Latitude - a.Latitude) * dy) / (dx * dx + dy * dy), 0, 1);
            var at = progress + length * fraction;
            var distance = Distance(point, new(a.Latitude + (b.Latitude - a.Latitude) * fraction, a.Longitude + (b.Longitude - a.Longitude) * fraction));
            if (at >= minimumProgress && distance < best.DistanceMeters) best = new(at, distance, i);
            progress += length;
        }
        return best;
    }
    public static double Length(IReadOnlyList<GeoPoint> line) => line.Zip(line.Skip(1), Distance).Sum();
}

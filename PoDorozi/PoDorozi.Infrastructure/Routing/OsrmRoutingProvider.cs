using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using PoDorozi.Application;
using PoDorozi.Domain;
namespace PoDorozi.Infrastructure.Routing;

public sealed class OsrmRoutingProvider(HttpClient http, IConfiguration config, RoutingBudget budget) : IRoutingProvider
{
    private Uri? Endpoint => Uri.TryCreate(config["Routing:Osrm:BaseUrl"], UriKind.Absolute, out var uri) &&
        (uri.Scheme == "https" || (uri.Scheme == "http" && (uri.IsLoopback || config.GetValue<bool>("Routing:Osrm:AllowPrivateHttp")))) &&
        uri.Host is not ("router.project-osrm.org" or "routing.openstreetmap.de") && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0 ? uri : null;
    public RoutingCapabilities Capabilities => new(Endpoint != null, "OSRM", false, 10);
    public async Task<RoadResponse> Calculate(IReadOnlyList<GeoPoint> points, bool alternatives, CancellationToken ct)
    {
        var endpoint = Endpoint ?? throw new OperationException(503, "Розрахунок доріг не налаштовано. Доступний пошук за районами.");
        if (points.Count is < 2 or > 80) throw new OperationException(400, "Некоректна кількість точок маршруту.");
        // Base URL is trusted server configuration, never client input. Suppress HTTP
        // loggers: the provider's URL contains private pickup/GPS coordinates.
        var coordinates = string.Join(';', points.Select(p => p.Longitude.ToString("F7", CultureInfo.InvariantCulture) + "," + p.Latitude.ToString("F7", CultureInfo.InvariantCulture)));
        var path = endpoint.AbsoluteUri.TrimEnd('/') + $"/route/v1/driving/{coordinates}?alternatives={(alternatives ? "true" : "false")}&geometries=geojson&overview=full&steps=false&continue_straight=true&radiuses=" + string.Join(';', points.Select(_ => "100"));
        if (!await budget.Slots.WaitAsync(TimeSpan.FromMilliseconds(100),ct)) throw new OperationException(503,"Розрахунок доріг зараз зайнятий. Спробуйте за кілька секунд.");
        try {
            using var response = await http.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > 4_000_000) throw Unavailable();
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            // Bound even chunked responses before parsing.
            using var buffer = new MemoryStream(); var chunk = new byte[16384]; int read;
            while ((read = await stream.ReadAsync(chunk, ct)) > 0) { if (buffer.Length + read > 4_000_000) throw Unavailable(); buffer.Write(chunk, 0, read); }
            buffer.Position = 0; using var body = await JsonDocument.ParseAsync(buffer, cancellationToken: ct); var root = body.RootElement;
            if (root.GetProperty("code").GetString() is "NoRoute" or "NoSegment") throw new OperationException(422, "Не знайдено проїзного маршруту біля обраних точок. Уточніть їх на дорозі.");
            if (root.GetProperty("code").GetString() != "Ok") throw Unavailable();
            var snapped = root.GetProperty("waypoints").EnumerateArray().Select(w => Point(w.GetProperty("location"))).ToArray();
            if (snapped.Length != points.Count || snapped.Where((p,i) => RoadGeometry.Distance(p, points[i]) > 100).Any()) throw new OperationException(422, "Точка надто далеко від проїзної дороги. Оберіть іншу.");
            var routes = root.GetProperty("routes").EnumerateArray().Take(3).Select(r => {
                if (r.GetProperty("geometry").GetProperty("type").GetString() != "LineString") throw Unavailable();
                var geometry = r.GetProperty("geometry").GetProperty("coordinates").EnumerateArray().Select(Point).ToArray();
                var meters = r.GetProperty("distance").GetDouble(); var seconds = r.GetProperty("duration").GetDouble();
                var legs = r.GetProperty("legs").EnumerateArray().Select(l => new RoadLeg(l.GetProperty("duration").GetDouble(), l.GetProperty("distance").GetDouble())).ToArray();
                if (geometry.Length is < 2 or > 60000 || !double.IsFinite(meters) || !double.IsFinite(seconds) || meters is <= 0 or > 300000 || seconds is <= 0 or > 43200 || legs.Length != points.Count - 1 || legs.Any(l => !double.IsFinite(l.Seconds) || l.Seconds < 0 || !double.IsFinite(l.Meters) || l.Meters < 0)) throw Unavailable();
                return new RoadPath(geometry, meters, seconds, legs);
            }).ToArray();
            if (routes.Length == 0) throw new OperationException(422, "Проїзного маршруту не знайдено.");
            return new("OSRM", routes, snapped);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw Unavailable(); }
        catch (Exception e) when (e is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException or IndexOutOfRangeException or ArgumentException or OverflowException) { throw Unavailable(); }
        finally { budget.Slots.Release(); }
    }
    private static GeoPoint Point(JsonElement value)
    {
        var lon = value[0].GetDouble(); var lat = value[1].GetDouble();
        if (!double.IsFinite(lat) || !double.IsFinite(lon) || lat is < -90 or > 90 || lon is < -180 or > 180) throw Unavailable();
        return new(lat, lon);
    }
    private static OperationException Unavailable() => new(503, "Маршрутизатор тимчасово недоступний. Спробуйте пізніше або пошук за районами.");
}

namespace PoDorozi.Infrastructure.Persistence;

// One-time Nominatim/OSM lookup, 2026-10-27. Area/road representative points, not pickup addresses.
// ODbL / © OpenStreetMap contributors. Source IDs are retained for audit and correction.
public static class LocationCoordinates
{
    public static (double Latitude, double Longitude, string Source)? Get(int id) => id switch
    {
        1 => (49.8419316, 24.0323731, "https://www.openstreetmap.org/relation/2166192"),
        2 => (49.7941170, 24.0575850, "https://www.openstreetmap.org/node/1831445863"),
        3 => (49.8104237, 24.0012372, "https://www.openstreetmap.org/relation/2126586"),
        4 => (49.8399112, 23.9938644, "https://www.openstreetmap.org/node/9543603568"),
        5 => (49.8462275, 23.9789142, "https://www.openstreetmap.org/node/1831906069"),
        6 => (49.8744860, 23.9485809, "https://www.openstreetmap.org/node/1831923906"),
        7 => (49.8550295, 24.0334186, "https://www.openstreetmap.org/node/1831917245"),
        8 => (49.8029461, 24.0086554, "https://www.openstreetmap.org/way/147598593"),
        9 => (49.8168013, 24.1381342, "https://www.openstreetmap.org/relation/2108756"),
        10 => (49.9025343, 23.9466945, "https://www.openstreetmap.org/relation/2108755"),
        11 => (49.8359380, 23.8806617, "https://www.openstreetmap.org/relation/2814325"),
        12 => (49.7797678, 23.9791691, "https://www.openstreetmap.org/relation/3382029"),
        13 => (49.8248060, 23.8861920, "https://www.openstreetmap.org/relation/3936489"),
        14 => (49.9026751, 24.0876223, "https://www.openstreetmap.org/relation/4615760"),
        15 => (49.7845960, 23.6465626, "https://www.openstreetmap.org/relation/8014864"),
        16 => (50.0561340, 23.9711967, "https://www.openstreetmap.org/relation/7992879"),
        17 => (49.7189582, 23.9047288, "https://www.openstreetmap.org/relation/4238150"),
        18 => (49.8375740, 24.0476411, "https://www.openstreetmap.org/node/3955320271"),
        _ => null
    };
}

namespace AmbulanceRush.Models;

// Owner: Madiha (Part 4)
// Business logic only: NO Console input/output and NO database code here.
// The controller loads the data and passes the List in.
public class HospitalSearch
{
    private const double EarthRadiusKm = 6371.0;

    // Straight-line distance between two points on the Earth (Haversine formula).
    public double CalculateDistance(double lat1, double lon1, double lat2, double lon2)
    {
        double dLat = ToRadians(lat2 - lat1);
        double dLon = ToRadians(lon2 - lon1);
        double a = Math.Pow(Math.Sin(dLat / 2), 2)
                 + Math.Cos(ToRadians(lat1)) * Math.Cos(ToRadians(lat2)) * Math.Pow(Math.Sin(dLon / 2), 2);
        return 2 * EarthRadiusKm * Math.Asin(Math.Sqrt(Math.Min(1, a)));
    }

    // Keeps only hospitals that can help: at least one free bed and (optionally) within maxKm.
    public List<HospitalNearby> FilterAvailable(List<HospitalNearby> hospitals, double? maxKm = null)
    {
        var result = new List<HospitalNearby>();
        foreach (var h in hospitals)
        {
            if (h.FreeBeds <= 0) continue;
            if (maxKm != null && h.DistanceKm > maxKm) continue;
            result.Add(h);
        }
        return result;
    }

    // The nearest hospital that has a free bed, or null if none.
    public HospitalNearby? FindNearest(List<HospitalNearby> hospitals)
    {
        HospitalNearby? best = null;
        foreach (var h in hospitals)
        {
            if (h.FreeBeds <= 0) continue;
            if (best == null || h.DistanceKm < best.DistanceKm) best = h;
        }
        return best;
    }

    private double ToRadians(double degrees) => degrees * Math.PI / 180.0;
}

using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace AmbulanceRush.Data;

// One real hospital found near the user (name and position come from OpenStreetMap).
public record NearbyHospital(string N, double A, double O);   // N = name, A = latitude, O = longitude

// Saves real hospitals (found near the user) into our Hospitals table the first time we see them.
// Real: name and position.  Demo: beds and ambulance (created here with fictional numbers).
public class RealHospitalImporter
{
    private readonly Db _db;
    public RealHospitalImporter(Db db) => _db = db;

    // json = list of {n, a, o} sent by the Emergency page. Returns the HospitalIds to show.
    public List<int> Import(string? json)
    {
        var ids = new List<int>();
        if (string.IsNullOrWhiteSpace(json)) return ids;

        List<NearbyHospital>? items;
        try
        {
            items = JsonSerializer.Deserialize<List<NearbyHospital>>(json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch { return ids; }
        if (items == null) return ids;

        var areas = _db.Query("SELECT AreaId, Latitude, Longitude FROM Areas",
            r => (Id: r.GetInt32(0), Lat: Convert.ToDouble(r.GetValue(1)), Lng: Convert.ToDouble(r.GetValue(2))));
        if (areas.Count == 0) return ids;

        foreach (var h in items.Take(8))
        {
            var name = (h.N ?? "").Trim();
            // never trust data from the browser: check name and position
            if (name.Length < 3 || name.Length > 150) continue;
            if (h.A < 24 || h.A > 37 || h.O < 60 || h.O > 78) continue;

            var areaId = areas.OrderBy(a => Km(h.A, h.O, a.Lat, a.Lng)).First().Id;
            var beds = 3 + name.Sum(c => c) % 6;                       // 3..8 demo beds (same name = same number)

            var id = _db.Scalar(
                @"IF NOT EXISTS (SELECT 1 FROM Hospitals WHERE Name = @n)
                  BEGIN
                      INSERT INTO Hospitals (Name, AreaId, Address, Latitude, Longitude, HasAmbulance, Specialty)
                      VALUES (@n, @area, 'Real location (OpenStreetMap)', @lat, @lng, 1, @spec);
                      DECLARE @id INT = SCOPE_IDENTITY();
                      DECLARE @i INT = 1;
                      WHILE @i <= @beds
                      BEGIN
                          INSERT INTO Beds (HospitalId, BedNumber, BedType, Status)
                          VALUES (@id, 'B-' + RIGHT('0' + CAST(@i AS VARCHAR(2)), 2),
                                  CASE WHEN @i <= 2 THEN 'Emergency' ELSE 'General' END, 'Available');
                          SET @i = @i + 1;
                      END
                      INSERT INTO Ambulances (HospitalId, PlateNo, Status) VALUES (@id, 'OSM-' + CAST(@id AS VARCHAR(10)), 'Free');
                  END
                  SELECT HospitalId FROM Hospitals WHERE Name = @n",
                new SqlParameter("@n", name),
                new SqlParameter("@area", areaId),
                new SqlParameter("@lat", Math.Round((decimal)h.A, 6)),
                new SqlParameter("@lng", Math.Round((decimal)h.O, 6)),
                new SqlParameter("@spec", GuessSpecialty(name)),
                new SqlParameter("@beds", beds));

            if (id != null && !ids.Contains(Convert.ToInt32(id))) ids.Add(Convert.ToInt32(id));
        }
        return ids;
    }

    // Simple guess from the hospital name, so the "right specialty" bonus still works.
    internal static string GuessSpecialty(string name)
    {
        var n = name.ToLowerInvariant();
        if (n.Contains("cardio") || n.Contains("heart")) return "Cardiac";
        if (n.Contains("burn")) return "Burns";
        if (n.Contains("trauma") || n.Contains("emergency") || n.Contains("jinnah") || n.Contains("mayo")
            || n.Contains("services") || n.Contains("general")) return "Trauma";
        return "General";
    }

    internal static double Km(double lat1, double lon1, double lat2, double lon2)
    {
        double Rad(double d) => d * Math.PI / 180;
        var a = Math.Pow(Math.Sin(Rad(lat2 - lat1) / 2), 2) +
                Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Pow(Math.Sin(Rad(lon2 - lon1) / 2), 2);
        return 2 * 6371 * Math.Asin(Math.Sqrt(a));
    }
}
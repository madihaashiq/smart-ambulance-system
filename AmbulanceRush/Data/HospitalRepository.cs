using Microsoft.Data.SqlClient;

namespace AmbulanceRush.Data;

public record HospitalRow(int Id, string Name, int AreaId, int FreeBeds, string Specialty, double Lat, double Lng);
public record AreaPoint(int Id, double Lat, double Lng);

// The controller only knows this interface, not the SQL behind it.
public interface IHospitalRepository
{
    int FindAreaId(string? name);                       // 0 = not found
    AreaPoint? GetArea(int areaId);
    List<(int From, int To, int Minutes)> GetRoads();
    List<HospitalRow> GetHospitals();
}

// The real implementation: all the SQL for hospitals, areas and roads lives here.
public class HospitalRepository : IHospitalRepository
{
    private readonly Db _db;
    public HospitalRepository(Db db) => _db = db;

    public int FindAreaId(string? name) =>
        _db.Query("SELECT AreaId FROM Areas WHERE AreaName = @n", r => r.GetInt32(0),
            new SqlParameter("@n", name ?? "")).FirstOrDefault();

    public AreaPoint? GetArea(int areaId) =>
        _db.Query("SELECT AreaId, Latitude, Longitude FROM Areas WHERE AreaId = @a",
            r => new AreaPoint(r.GetInt32(0), Convert.ToDouble(r.GetValue(1)), Convert.ToDouble(r.GetValue(2))),
            new SqlParameter("@a", areaId)).FirstOrDefault();

    public List<(int From, int To, int Minutes)> GetRoads() =>
        _db.Query("SELECT FromAreaId, ToAreaId, TravelMinutes FROM Roads",
            r => (From: r.GetInt32(0), To: r.GetInt32(1), Minutes: r.GetInt32(2)));

    public List<HospitalRow> GetHospitals() =>
        _db.Query(
            @"SELECT h.HospitalId, h.Name, h.AreaId,
                (SELECT COUNT(*) FROM Beds b WHERE b.HospitalId = h.HospitalId AND b.Status = 'Available'),
                ISNULL(h.Specialty, 'General'), h.Latitude, h.Longitude
              FROM Hospitals h",
            r => new HospitalRow(r.GetInt32(0), r.GetString(1), r.GetInt32(2), r.GetInt32(3), r.GetString(4),
                                 Convert.ToDouble(r.GetValue(5)), Convert.ToDouble(r.GetValue(6))));
}
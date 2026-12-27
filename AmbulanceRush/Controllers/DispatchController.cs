using System.Security.Claims;
using AmbulanceRush.Data;
using AmbulanceRush.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace AmbulanceRush.Controllers;

[Authorize(Roles = "Patient")]   // only patients can report an emergency and see their requests
public class DispatchController : Controller
{
    private readonly Db _db;
    private readonly IHospitalRepository _hospitals;
    private readonly RealHospitalImporter _real;
    public DispatchController(Db db, IHospitalRepository hospitals, RealHospitalImporter real)
    { _db = db; _hospitals = hospitals; _real = real; }

    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    // Step 1: show the best hospitals for this area
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Find(string Type, string Area, string Phone, string? Landmark, double? Lat, double? Lng, string? Nearby)
    {
        var areaId = AreaId(Area);
        if (areaId == 0) return RedirectToAction("Emergency", "Home");

        var times = new RoadMap(_hospitals.GetRoads()).ShortestTimes(areaId);   // demo minutes (fallback)
        var needed = EmergencyCase.Create(Type).NeededSpecialty;
        var area = _hospitals.GetArea(areaId)!;

        // Real mode: the user shared the location, so we show the REAL hospitals around the user
        var realIds = (Lat != null && Lng != null) ? _real.Import(Nearby) : new List<int>();
        bool realMode = realIds.Count > 0;
        double fromLat = realMode ? Lat!.Value : area.Lat;
        double fromLng = realMode ? Lng!.Value : area.Lng;

        var hospitals = _hospitals.GetHospitals();
        var open = (realMode
                ? hospitals.Where(h => realIds.Contains(h.Id))
                : hospitals.Where(h => times.ContainsKey(h.AreaId)))
            .Where(h => h.FreeBeds > 0).ToList();

        // real road time from the patient to each hospital (OSRM); empty if not reachable
        var real = RealMinutes(fromLat, fromLng, open.Select(h => (h.Id, h.Lat, h.Lng)).ToList());
        ViewBag.EtaSource = real.Count > 0 ? "Travel time by real roads (OpenStreetMap, no traffic)"
                          : realMode ? "Travel time estimated from distance" : "Demo travel times";
        ViewBag.RealMode = realMode;

        int Fallback(HospitalRow h) => realMode
            ? Math.Max(1, (int)Math.Ceiling(RealHospitalImporter.Km(fromLat, fromLng, h.Lat, h.Lng) * 2))
            : times[h.AreaId];

        var page = new ResultsPage
        {
            Type = Type, Area = Area, Phone = Phone, Landmark = Landmark,
            Hospitals = open
                .Select(h => new HospitalOption(h.Id, h.Name,
                    real.TryGetValue(h.Id, out var m) ? m : Fallback(h),
                    h.FreeBeds, h.Specialty, h.Specialty == needed))
                .OrderBy(h => h.Score)
                .Take(6)
                .ToList()
        };
        return View("~/Views/Home/Results.cshtml", page);
    }

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(6) };

    // Asks the free OSRM server for the driving time (minutes) to every hospital.
    // Any problem (no internet, server busy) returns an empty list, so the demo minutes are used instead.
    private static Dictionary<int, int> RealMinutes(double fromLat, double fromLng, List<(int Id, double Lat, double Lng)> hospitals)
    {
        try
        {
            if (hospitals.Count == 0) return new();
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var points = string.Join(";", new[] { string.Format(inv, "{0},{1}", fromLng, fromLat) }
                .Concat(hospitals.Select(h => string.Format(inv, "{0},{1}", h.Lng, h.Lat))));
            var json = Http.GetStringAsync("https://router.project-osrm.org/table/v1/driving/" + points + "?sources=0")
                           .GetAwaiter().GetResult();
            return ParseOsrm(json, hospitals.Select(h => h.Id).ToList());
        }
        catch { return new(); }
    }

    // Reads the OSRM answer: durations[0] = seconds from the patient (index 0) to every hospital.
    internal static Dictionary<int, int> ParseOsrm(string json, List<int> hospitalIds)
    {
        var result = new Dictionary<int, int>();
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var row = doc.RootElement.GetProperty("durations")[0];
        for (int i = 0; i < hospitalIds.Count; i++)
        {
            var cell = row[i + 1];
            if (cell.ValueKind == System.Text.Json.JsonValueKind.Number)
                result[hospitalIds[i]] = Math.Max(1, (int)Math.Ceiling(cell.GetDouble() / 60.0));
        }
        return result;
    }

    // Step 2: hold one bed and save the request, both or nothing
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Reserve(int HospitalId, string Type, string Area, string Phone, string? Landmark)
    {
        using var con = _db.Open();
        using var tx = con.BeginTransaction();

        SqlCommand Command(string sql, params SqlParameter[] parameters)
        {
            var cmd = new SqlCommand(sql, con, tx);
            cmd.Parameters.AddRange(parameters);
            return cmd;
        }

        var bed = Command(
            @"UPDATE TOP (1) Beds SET Status = 'Reserved' OUTPUT INSERTED.BedId
              WHERE HospitalId = @h AND Status = 'Available'",
            new SqlParameter("@h", HospitalId)).ExecuteScalar();

        var typeId = Command("SELECT TypeId FROM EmergencyTypes WHERE TypeName = @t",
            new SqlParameter("@t", Type ?? "")).ExecuteScalar();
        var areaId = AreaId(Area);

        if (bed == null || typeId == null || areaId == 0)
        {
            tx.Rollback();
            TempData["Info"] = "That bed is no longer free. Please search again.";
            return RedirectToAction("Status");
        }

        var requestId = Command(
            @"INSERT INTO EmergencyRequests (UserId, HospitalId, AreaId, TypeId, ContactPhone, Landmark)
              OUTPUT INSERTED.RequestId VALUES (@u, @h, @a, @t, @p, @l)",
            new SqlParameter("@u", UserId), new SqlParameter("@h", HospitalId),
            new SqlParameter("@a", areaId), new SqlParameter("@t", typeId),
            new SqlParameter("@p", Phone ?? ""), new SqlParameter("@l", (object?)Landmark ?? DBNull.Value))
            .ExecuteScalar();

        Command("INSERT INTO BedReservations (RequestId, BedId) VALUES (@r, @b)",
            new SqlParameter("@r", requestId!), new SqlParameter("@b", bed)).ExecuteNonQuery();

        tx.Commit();
        TempData["Info"] = "Bed reserved. Press Track ambulance to see it on the map (demo).";
        return RedirectToAction("Status");
    }

    // My requests (history of the logged-in patient)
    public IActionResult History()
    {
        var rows = _db.Query(
            @"SELECT r.RequestId, t.TypeName, a.AreaName, h.Name,
                     CASE WHEN r.Status = 'Admitted' AND br.Status = 'Released' THEN 'Discharged' ELSE r.Status END,
                     r.RequestedAt
              FROM EmergencyRequests r
              JOIN EmergencyTypes t ON t.TypeId = r.TypeId
              JOIN Areas a ON a.AreaId = r.AreaId
              JOIN Hospitals h ON h.HospitalId = r.HospitalId
              LEFT JOIN BedReservations br ON br.RequestId = r.RequestId
              WHERE r.UserId = @u
              ORDER BY r.RequestedAt DESC",
            r => new MyRequestRow(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3),
                                  r.GetString(4), r.GetDateTime(5)),
            new SqlParameter("@u", UserId));
        // answers to "no ambulance free: wait or come on your own?" for my accepted requests
        ViewBag.Choices = _db.Query(
            "SELECT RequestId, AmbulanceChoice FROM EmergencyRequests WHERE UserId = @u AND Status = 'Accepted' AND AmbulanceChoice IS NOT NULL",
            r => (Id: r.GetInt32(0), Choice: r.GetString(1)),
            new SqlParameter("@u", UserId)).ToDictionary(x => x.Id, x => x.Choice);
        return View("~/Views/Home/History.cshtml", rows);
    }

    // Priority queue: most urgent first, then the earlier request
    public IActionResult Status()
    {
        var me = UserId;
        var items = _db.Query(
            @"SELECT r.RequestId, t.TypeName, a.AreaName, h.Name, r.RequestedAt, r.UserId
              FROM EmergencyRequests r
              JOIN EmergencyTypes t ON t.TypeId = r.TypeId
              JOIN Areas a ON a.AreaId = r.AreaId
              JOIN Hospitals h ON h.HospitalId = r.HospitalId
              WHERE r.Status = 'Pending'",
            r => new QueueItem(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3),
                               r.GetDateTime(4), r.GetInt32(5) == me));

        var page = new ResultsPage
        {
            Queue = items.OrderBy(i => i.Priority).ThenBy(i => i.RequestedAt).ToList()
        };
        return View("~/Views/Home/Results.cshtml", page);
    }

    // Open the tracking map for one of my own requests
    public IActionResult Track(int requestId)
    {
        var row = _db.Query(
            "SELECT HospitalId, AreaId FROM EmergencyRequests WHERE RequestId = @r AND UserId = @u",
            r => (Hospital: r.GetInt32(0), Area: r.GetInt32(1)),
            new SqlParameter("@r", requestId), new SqlParameter("@u", UserId)).FirstOrDefault();
        if (row == default) return RedirectToAction("Status");
        return RedirectToAction("Index", "Map", new { hospitalId = row.Hospital, areaId = row.Area });
    }

    // Cancel your own request and free the bed
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Cancel(int RequestId)
    {
        _db.Execute(
            @"SET XACT_ABORT ON; BEGIN TRANSACTION;
              UPDATE EmergencyRequests SET Status = 'Cancelled'
              WHERE RequestId = @r AND UserId = @u AND Status = 'Pending';
              IF @@ROWCOUNT = 1
              BEGIN
                  UPDATE Beds SET Status = 'Available'
                  WHERE BedId IN (SELECT BedId FROM BedReservations WHERE RequestId = @r);
                  UPDATE BedReservations SET Status = 'Released', ReleasedAt = SYSDATETIME() WHERE RequestId = @r;
              END
              COMMIT;",
            new SqlParameter("@r", RequestId), new SqlParameter("@u", UserId));
        return RedirectToAction("Status");
    }

    private int AreaId(string? name) => _hospitals.FindAreaId(name);
}

public record MyRequestRow(int RequestId, string Type, string Area, string Hospital, string Status, DateTime RequestedAt);
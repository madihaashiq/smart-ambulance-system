using System.Security.Claims;
using AmbulanceRush.Data;
using AmbulanceRush.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace AmbulanceRush.Controllers;

[Authorize]
public class DispatchController : Controller
{
    private readonly Db _db;
    public DispatchController(Db db) => _db = db;

    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    // Step 1: show the best hospitals for this area
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Find(string Type, string Area, string Phone, string? Landmark)
    {
        var areaId = AreaId(Area);
        if (areaId == 0) return RedirectToAction("Emergency", "Home");

        var roads = _db.Query("SELECT FromAreaId, ToAreaId, TravelMinutes FROM Roads",
            r => (From: r.GetInt32(0), To: r.GetInt32(1), Minutes: r.GetInt32(2)));
        var times = new RoadMap(roads).ShortestTimes(areaId);

        var hospitals = _db.Query(
            @"SELECT h.HospitalId, h.Name, h.AreaId,
                (SELECT COUNT(*) FROM Beds b WHERE b.HospitalId = h.HospitalId AND b.Status = 'Available'),
                ISNULL(h.Specialty, 'General')
              FROM Hospitals h",
            r => (Id: r.GetInt32(0), Name: r.GetString(1), AreaId: r.GetInt32(2), Beds: r.GetInt32(3), Specialty: r.GetString(4)));

        var needed = EmergencyCase.Create(Type).NeededSpecialty;

        var page = new ResultsPage
        {
            Type = Type,
            Area = Area,
            Phone = Phone,
            Landmark = Landmark,
            Hospitals = hospitals
                .Where(h => h.Beds > 0 && times.ContainsKey(h.AreaId))
                .Select(h => new HospitalOption(h.Id, h.Name, times[h.AreaId], h.Beds, h.Specialty, h.Specialty == needed))
                .OrderBy(h => h.Score)
                .ToList()
        };

        return View("~/Views/Home/Results.cshtml", page);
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
        TempData["Info"] = "Bed reserved. No real ambulance has been sent (demo).";
        return RedirectToAction("Status");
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

    private int AreaId(string? name) =>
        _db.Query("SELECT AreaId FROM Areas WHERE AreaName = @n", r => r.GetInt32(0),
            new SqlParameter("@n", name ?? "")).FirstOrDefault();
}
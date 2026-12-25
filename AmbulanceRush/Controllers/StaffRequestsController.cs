using System.Security.Claims;
using AmbulanceRush.Data;
using AmbulanceRush.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace AmbulanceRush.Controllers;

// Owner: Minahil (Part 2)  (first version written with Madiha, please review)
// Hospital dashboard: new requests, Accept (reserve a bed) / Reject, send an ambulance, discharge.
// All real work is done by stored procedures (see Database/StaffDriver_procedures.sql).
[Authorize(Roles = "HospitalStaff,Admin")]   // patients can NOT open this page
public class StaffRequestsController : Controller
{
    private readonly Db _db;

    public StaffRequestsController(Db db) => _db = db;

    // Shows ONLY the hospitals that have requests, each with its Accept / Reject / Send ambulance / Discharge buttons.
    public IActionResult Index()
    {
        var blocks = new List<HospitalBlock>();
        try
        {
            // Admin sees every hospital. Hospital staff see ONLY their own hospital (-1 = no hospital assigned = nothing).
            bool isAdmin = User.IsInRole("Admin");
            object ownParam = isAdmin ? DBNull.Value : (object)(ResolveHospitalId(null, out _) ?? -1);

            var rows = _db.Query(
                @"SELECT r.HospitalId, h.Name, r.RequestId, u.FullName, r.ContactPhone, t.TypeName, a.AreaName, r.Landmark,
                         r.Status, r.RequestedAt, b.BedNumber, am.PlateNo, tr.Status
                  FROM EmergencyRequests r
                  JOIN Hospitals h      ON h.HospitalId = r.HospitalId
                  JOIN Users u          ON u.UserId  = r.UserId
                  JOIN EmergencyTypes t ON t.TypeId  = r.TypeId
                  JOIN Areas a          ON a.AreaId  = r.AreaId
                  LEFT JOIN BedReservations br ON br.RequestId = r.RequestId AND br.Status <> 'Released'
                  LEFT JOIN Beds b             ON b.BedId = br.BedId
                  LEFT JOIN Trips tr           ON tr.RequestId = r.RequestId
                  LEFT JOIN Ambulances am      ON am.AmbulanceId = tr.AmbulanceId
                  WHERE r.Status IN ('Pending','Accepted','AmbulanceOnTheWay','Admitted')
                    AND (r.Status <> 'Admitted' OR br.Status = 'Occupied')
                    AND (@own IS NULL OR r.HospitalId = @own)
                  ORDER BY t.Priority, r.RequestedAt",
                rd => (HospitalId: rd.GetInt32(0), HospitalName: rd.GetString(1), Row: new StaffRequestRow
                {
                    RequestId     = rd.GetInt32(2),
                    PatientName   = rd.GetString(3),
                    Phone         = rd.GetString(4),
                    EmergencyType = rd.GetString(5),
                    AreaName      = rd.GetString(6),
                    Landmark      = rd.IsDBNull(7) ? null : rd.GetString(7),
                    Status        = rd.GetString(8),
                    RequestedAt   = rd.GetDateTime(9),
                    BedNumber     = rd.IsDBNull(10) ? null : rd.GetString(10),
                    PlateNo       = rd.IsDBNull(11) ? null : rd.GetString(11),
                    TripStatus    = rd.IsDBNull(12) ? null : rd.GetString(12)
                }),
                new SqlParameter("@own", ownParam));

            foreach (var g in rows.GroupBy(r => (r.HospitalId, r.HospitalName)))
            {
                var block = new HospitalBlock { HospitalId = g.Key.HospitalId, Name = g.Key.HospitalName };
                foreach (var r in g.Select(x => x.Row))
                {
                    if (r.Status == "Pending") block.Pending.Add(r);
                    else if (r.Status == "Admitted") block.Admitted.Add(r);
                    else block.InProgress.Add(r);
                }
                block.FreeBeds = Convert.ToInt32(_db.Scalar(
                    "SELECT COUNT(*) FROM Beds WHERE HospitalId = @h AND Status = 'Available'", new SqlParameter("@h", block.HospitalId)));
                block.FreeAmbulances = Convert.ToInt32(_db.Scalar(
                    @"SELECT COUNT(*) FROM Ambulances a JOIN Drivers d ON d.AmbulanceId = a.AmbulanceId
                      WHERE a.HospitalId = @h AND a.Status = 'Free'", new SqlParameter("@h", block.HospitalId)));
                blocks.Add(block);
            }
            ViewBag.Discharged = Convert.ToInt32(_db.Scalar(
                @"SELECT COUNT(*) FROM EmergencyRequests r
                  JOIN BedReservations br ON br.RequestId = r.RequestId
                  WHERE r.Status = 'Admitted' AND br.Status = 'Released'
                    AND (@own IS NULL OR r.HospitalId = @own)",
                new SqlParameter("@own", ownParam)));
            blocks = blocks.OrderByDescending(b => b.Pending.Count).ThenBy(b => b.Name).ToList();
        }
        catch (SqlException)
        {
            ViewBag.Error = "The database could not be reached. Check the connection string in appsettings.json.";
        }
        return View(blocks);
    }

    // The four buttons. Each one calls a stored procedure, shows its message, and reloads the page.
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Accept(int requestId, int? hospitalId) =>
        Run(hospitalId, hid => "Accepted. Bed " + _db.Scalar("EXEC dbo.sp_ReserveBed @r, @h, @u",
            P("@r", requestId), P("@h", hid), P("@u", GetUserId())) + " is reserved.");

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Reject(int requestId, int? hospitalId) =>
        Run(hospitalId, hid => { _db.Execute("EXEC dbo.sp_RejectRequest @r, @h, @u",
            P("@r", requestId), P("@h", hid), P("@u", GetUserId())); return "Request rejected."; });

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult SendAmbulance(int requestId, int? hospitalId) =>
        Run(hospitalId, hid => "Ambulance " + _db.Scalar("EXEC dbo.sp_AssignAmbulance @r, @h, @u",
            P("@r", requestId), P("@h", hid), P("@u", GetUserId())) + " is on the way.");

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Admit(int requestId, int? hospitalId) =>
        Run(hospitalId, hid => { _db.Execute("EXEC dbo.sp_AdmitPatient @r, @h, @u",
            P("@r", requestId), P("@h", hid), P("@u", GetUserId())); return "Patient admitted. The ambulance is free again."; });

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Discharge(int requestId, int? hospitalId) =>
        Run(hospitalId, hid => { _db.Execute("EXEC dbo.sp_ReleaseBed @r, @h, @u",
            P("@r", requestId), P("@h", hid), P("@u", GetUserId())); return "Patient discharged. The bed is free again."; });

    // ---- helpers ----
    private IActionResult Run(int? hospitalId, Func<int, string> action)
    {
        int? hid = ResolveHospitalId(hospitalId, out _);
        if (hid == null) { TempData["Error"] = "Choose a hospital first."; return RedirectToAction(nameof(Index)); }
        try { TempData["Message"] = action(hid.Value); }
        catch (SqlException ex) when (ex.Number >= 50001 && ex.Number <= 50009) { TempData["Error"] = ex.Message; }   // our own messages
        catch (SqlException) { TempData["Error"] = "Database error. Please try again."; }
        return RedirectToAction(nameof(Index));
    }

    // Hospital staff: the hospital comes ONLY from the HospitalStaff table (a posted hospitalId is ignored).
    // Admin: may work on any hospital.
    private int? ResolveHospitalId(int? requested, out bool demo)
    {
        if (User.IsInRole("Admin")) { demo = true; return requested; }
        demo = false;
        int? userId = GetUserId();
        if (userId == null) return null;
        var v = _db.Scalar("SELECT HospitalId FROM HospitalStaff WHERE UserId = @u", new SqlParameter("@u", userId.Value));
        return v != null ? Convert.ToInt32(v) : null;
    }

    private int? GetUserId() => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private static SqlParameter P(string name, object? value) => new SqlParameter(name, value ?? DBNull.Value);
}

public class HospitalBlock
{
    public int HospitalId { get; set; }
    public string Name { get; set; } = "";
    public int FreeBeds { get; set; }
    public int FreeAmbulances { get; set; }
    public List<StaffRequestRow> Pending { get; set; } = new();
    public List<StaffRequestRow> InProgress { get; set; } = new();
    public List<StaffRequestRow> Admitted { get; set; } = new();
}
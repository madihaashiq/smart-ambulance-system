using System.Security.Claims;
using AmbulanceRush.Data;
using AmbulanceRush.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace AmbulanceRush.Controllers;

// Owner: Minahil (Part 2)  (first version written with Madiha, please review)
// Hospital dashboard: new requests, Accept (reserve a bed) / Reject, send an ambulance, discharge.
// All real work is done by stored procedures (see Database/StaffDriver_procedures.sql).
public class StaffController : Controller
{
    private readonly Db _db;

    public StaffController(Db db) => _db = db;

    // [Authorize(Roles = "HospitalStaff")]   <- enable after Arfa's login works
    // (add: using Microsoft.AspNetCore.Authorization;)
    // Until then the page runs in DEMO MODE: choose the hospital in the dropdown (?hospitalId=2).
    // When a staff member IS logged in, the hospital comes from the HospitalStaff table and the
    // dropdown is ignored, so staff can never act for another hospital.
    public IActionResult Index(int? hospitalId)
    {
        var vm = new StaffDashboardViewModel();
        try
        {
            vm.Hospitals = _db.Query("SELECT HospitalId, Name FROM Hospitals ORDER BY Name",
                r => new StaffHospitalOption { HospitalId = r.GetInt32(0), Name = r.GetString(1) });

            int? hid = ResolveHospitalId(hospitalId, out bool demo);
            vm.DemoMode = demo;
            vm.HospitalId = hid;
            if (hid == null) return View(vm);

            vm.HospitalName = vm.Hospitals.FirstOrDefault(h => h.HospitalId == hid)?.Name ?? "";

            var rows = _db.Query(
                @"SELECT r.RequestId, u.FullName, r.ContactPhone, t.TypeName, a.AreaName, r.Landmark,
                         r.Status, r.RequestedAt, b.BedNumber, am.PlateNo, tr.Status
                  FROM EmergencyRequests r
                  JOIN Users u          ON u.UserId  = r.UserId
                  JOIN EmergencyTypes t ON t.TypeId  = r.TypeId
                  JOIN Areas a          ON a.AreaId  = r.AreaId
                  LEFT JOIN BedReservations br ON br.RequestId = r.RequestId AND br.Status <> 'Released'
                  LEFT JOIN Beds b             ON b.BedId = br.BedId
                  LEFT JOIN Trips tr           ON tr.RequestId = r.RequestId
                  LEFT JOIN Ambulances am      ON am.AmbulanceId = tr.AmbulanceId
                  WHERE r.HospitalId = @h
                    AND r.Status IN ('Pending','Accepted','AmbulanceOnTheWay','Admitted')
                    AND (r.Status <> 'Admitted' OR br.Status = 'Occupied')
                  ORDER BY t.Priority, r.RequestedAt",
                rd => new StaffRequestRow
                {
                    RequestId     = rd.GetInt32(0),
                    PatientName   = rd.GetString(1),
                    Phone         = rd.GetString(2),
                    EmergencyType = rd.GetString(3),
                    AreaName      = rd.GetString(4),
                    Landmark      = rd.IsDBNull(5) ? null : rd.GetString(5),
                    Status        = rd.GetString(6),
                    RequestedAt   = rd.GetDateTime(7),
                    BedNumber     = rd.IsDBNull(8) ? null : rd.GetString(8),
                    PlateNo       = rd.IsDBNull(9) ? null : rd.GetString(9),
                    TripStatus    = rd.IsDBNull(10) ? null : rd.GetString(10)
                },
                new SqlParameter("@h", hid.Value));

            foreach (var r in rows)
            {
                if (r.Status == "Pending") vm.Pending.Add(r);
                else if (r.Status == "Admitted") vm.Admitted.Add(r);
                else vm.InProgress.Add(r);
            }

            vm.FreeBeds = Convert.ToInt32(_db.Scalar(
                "SELECT COUNT(*) FROM Beds WHERE HospitalId = @h AND Status = 'Available'", new SqlParameter("@h", hid.Value)));
            vm.FreeAmbulances = Convert.ToInt32(_db.Scalar(
                @"SELECT COUNT(*) FROM Ambulances a JOIN Drivers d ON d.AmbulanceId = a.AmbulanceId
                  WHERE a.HospitalId = @h AND a.Status = 'Free'", new SqlParameter("@h", hid.Value)));
        }
        catch (SqlException)
        {
            ViewBag.Error = "The database could not be reached. Run Database/Ambulance_Rush_Database.sql " +
                            "and check the connection string in appsettings.json.";
        }
        return View(vm);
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
        return RedirectToAction(nameof(Index), new { hospitalId = hid });
    }

    // Logged-in staff: hospital from the HospitalStaff table. Not logged in: demo mode.
    private int? ResolveHospitalId(int? requested, out bool demo)
    {
        int? userId = GetUserId();
        if (userId != null)
        {
            var v = _db.Scalar("SELECT HospitalId FROM HospitalStaff WHERE UserId = @u", new SqlParameter("@u", userId.Value));
            if (v != null) { demo = false; return Convert.ToInt32(v); }   // real staff member: his own hospital only
        }
        demo = true;                                                       // everybody else: demo, choose from the list
        return requested;
    }

    private int? GetUserId() => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private static SqlParameter P(string name, object? value) => new SqlParameter(name, value ?? DBNull.Value);
}
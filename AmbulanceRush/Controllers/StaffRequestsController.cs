using System.Security.Claims;
using AmbulanceRush.Data;
using AmbulanceRush.Helpers;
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
    private readonly IConfiguration _config;
    private readonly ILogger<StaffRequestsController> _log;

    public StaffRequestsController(Db db, IConfiguration config, ILogger<StaffRequestsController> log)
    { _db = db; _config = config; _log = log; }

    // Admin: sees every hospital that has requests.
    // Hospital staff: see ONLY their own hospital (one hospital can never see another hospital's patients).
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
                  ORDER BY t.Priority, r.PatientCondition, r.RequestedAt",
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

            // patient condition + emergency profile, so the hospital can prepare before the ambulance arrives
            var extra = _db.Query(
                @"SELECT r.RequestId, r.PatientCondition, p.BloodGroup, p.Allergies, p.ContactName, p.ContactPhone, r.AmbulanceChoice
                  FROM EmergencyRequests r
                  LEFT JOIN EmergencyProfiles p ON p.UserId = r.UserId
                  WHERE r.Status IN ('Pending','Accepted','AmbulanceOnTheWay')
                    AND (@own IS NULL OR r.HospitalId = @own)",
                rd => (Id: rd.GetInt32(0), Info: new PatientExtra(Convert.ToInt32(rd.GetValue(1)),
                    rd.IsDBNull(2) ? null : rd.GetString(2), rd.IsDBNull(3) ? null : rd.GetString(3),
                    rd.IsDBNull(4) ? null : rd.GetString(4), rd.IsDBNull(5) ? null : rd.GetString(5),
                    rd.IsDBNull(6) ? null : rd.GetString(6))),
                new SqlParameter("@own", ownParam));
            ViewBag.Extra = extra.ToDictionary(x => x.Id, x => x.Info);
            // Hospital staff always see THEIR hospital, even when it has no requests yet
            if (!isAdmin && ownParam is int ownId && ownId > 0 && !blocks.Any(b => b.HospitalId == ownId))
            {
                var name = _db.Scalar("SELECT Name FROM Hospitals WHERE HospitalId = @h", new SqlParameter("@h", ownId)) as string;
                if (name != null)
                    blocks.Add(new HospitalBlock
                    {
                        HospitalId = ownId,
                        Name = name,
                        FreeBeds = Convert.ToInt32(_db.Scalar(
                            "SELECT COUNT(*) FROM Beds WHERE HospitalId = @h AND Status = 'Available'", new SqlParameter("@h", ownId))),
                        FreeAmbulances = Convert.ToInt32(_db.Scalar(
                            @"SELECT COUNT(*) FROM Ambulances a JOIN Drivers d ON d.AmbulanceId = a.AmbulanceId
                              WHERE a.HospitalId = @h AND a.Status = 'Free'", new SqlParameter("@h", ownId)))
                    });
            }
            blocks = blocks.OrderByDescending(b => b.Pending.Count).ThenBy(b => b.Name).ToList();
        }
        catch (SqlException ex)
        {
            _log.LogError(ex, "Staff dashboard query failed");
            ViewBag.Error = "Database error: " + ex.Message;
        }
        return View(blocks);
    }

    // The buttons. Each one calls a stored procedure, shows its message, emails the patient, and reloads the page.
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Accept(int requestId, int? hospitalId) =>
        Run(hospitalId, requestId, hid => "Accepted. Bed " + _db.Scalar("EXEC dbo.sp_ReserveBed @r, @h, @u",
            P("@r", requestId), P("@h", hid), P("@u", GetUserId())) + " is reserved.", EmailSender.Accepted);

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Reject(int requestId, int? hospitalId) =>
        Run(hospitalId, requestId, hid => { _db.Execute("EXEC dbo.sp_RejectRequest @r, @h, @u",
            P("@r", requestId), P("@h", hid), P("@u", GetUserId())); return "Request rejected."; }, EmailSender.Rejected);

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult SendAmbulance(int requestId, int? hospitalId)
    {
        // no free ambulance (with a driver): do not call the procedure, tell the patient by email instead
        int? hid = ResolveHospitalId(hospitalId, out _);
        if (hid != null)
        {
            int free = Convert.ToInt32(_db.Scalar(
                @"SELECT COUNT(*) FROM Ambulances a JOIN Drivers d ON d.AmbulanceId = a.AmbulanceId
                  WHERE a.HospitalId = @h AND a.Status = 'Free'", P("@h", hid.Value)));
            if (free == 0)
            {
                // no ambulance: ask the patient once (wait for an ambulance, or come on his own)
                int asked = Convert.ToInt32(_db.Scalar(
                    @"UPDATE EmergencyRequests SET AmbulanceChoice = 'Asked'
                      WHERE RequestId = @r AND HospitalId = @h AND Status = 'Accepted' AND AmbulanceChoice IS NULL;
                      SELECT @@ROWCOUNT;", P("@r", requestId), P("@h", hid.Value)));
                if (asked == 1)
                {
                    SendMail(requestId, hid.Value, EmailSender.NoAmbulance, "Accepted");
                    TempData["Error"] = "No ambulance is free right now. The patient was asked: wait for an ambulance or come on his own.";
                }
                else
                {
                    var rows = _db.Query(
                        @"SELECT ISNULL(AmbulanceChoice, '') FROM EmergencyRequests
                          WHERE RequestId = @r AND HospitalId = @h AND Status = 'Accepted'",
                        rd => rd.GetString(0), P("@r", requestId), P("@h", hid.Value));
                    TempData["Error"] = rows.Count == 0 ? "This request cannot get an ambulance now."
                        : rows[0] == "Wait" ? "Still no free ambulance. The patient chose to wait."
                        : rows[0] == "Own" ? "The patient is coming on his own. Press 'Patient arrived' when he reaches the hospital."
                        : "The patient was already asked. Waiting for the answer.";
                }
                return RedirectToAction(nameof(Index));
            }
        }
        return Run(hospitalId, requestId, h => "Ambulance " + _db.Scalar("EXEC dbo.sp_AssignAmbulance @r, @h, @u",
            P("@r", requestId), P("@h", h), P("@u", GetUserId())) + " is on the way.", EmailSender.AmbulanceOnTheWay);
    }

    // The patient said "I will come on my own": admit him when he arrives (no ambulance trip)
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult AdmitOwn(int requestId, int? hospitalId) =>
        Run(hospitalId, requestId, hid => { _db.Execute("EXEC dbo.sp_AdmitOwn @r, @h, @u",
            P("@r", requestId), P("@h", hid), P("@u", GetUserId())); return "Patient admitted (came on his own)."; });

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Admit(int requestId, int? hospitalId) =>
        Run(hospitalId, requestId, hid => { _db.Execute("EXEC dbo.sp_AdmitPatient @r, @h, @u",
            P("@r", requestId), P("@h", hid), P("@u", GetUserId())); return "Patient admitted. The ambulance is free again."; });

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Discharge(int requestId, int? hospitalId) =>
        Run(hospitalId, requestId, hid => { _db.Execute("EXEC dbo.sp_ReleaseBed @r, @h, @u",
            P("@r", requestId), P("@h", hid), P("@u", GetUserId())); return "Patient discharged. The bed is free again."; }, EmailSender.Discharged);

    // ---- helpers ----
    // "mail" is optional: when the action worked, this email goes to the patient of that request
    private IActionResult Run(int? hospitalId, int requestId, Func<int, string> action,
                              Action<IConfiguration, string, string, string>? mail = null)
    {
        int? hid = ResolveHospitalId(hospitalId, out _);
        if (hid == null) { TempData["Error"] = "Choose a hospital first."; return RedirectToAction(nameof(Index)); }
        try
        {
            TempData["Message"] = action(hid.Value);
            if (mail != null) SendMail(requestId, hid.Value, mail);
        }
        catch (SqlException ex) when (ex.Number >= 50001 && ex.Number <= 50009) { TempData["Error"] = ex.Message; }   // our own messages
        catch (SqlException ex) { _log.LogError(ex, "Staff action failed"); TempData["Error"] = "Database error. Please try again."; }
        return RedirectToAction(nameof(Index));
    }

    // Finds the patient of the request (only if it belongs to this hospital) and sends the email.
    // A failed email never breaks the page.
    private void SendMail(int requestId, int hospitalId, Action<IConfiguration, string, string, string> mail, string? onlyStatus = null)
    {
        try
        {
            var rows = _db.Query(
                @"SELECT u.Email, u.FullName, h.Name
                  FROM EmergencyRequests r
                  JOIN Users u     ON u.UserId = r.UserId
                  JOIN Hospitals h ON h.HospitalId = r.HospitalId
                  WHERE r.RequestId = @r AND r.HospitalId = @h AND (@s IS NULL OR r.Status = @s)",
                rd => (Email: rd.GetString(0), Name: rd.GetString(1), Hospital: rd.GetString(2)),
                P("@r", requestId), P("@h", hospitalId), P("@s", onlyStatus));
            if (rows.Count > 0) mail(_config, rows[0].Email, rows[0].Name, rows[0].Hospital);
        }
        catch (Exception ex) { _log.LogWarning(ex, "Could not send notification email"); }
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

// Choice = the patient's answer when no ambulance was free: Asked / Wait / Own (null = never asked)
public record PatientExtra(int Cond, string? Blood, string? Allergies, string? ContactName, string? ContactPhone, string? Choice);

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
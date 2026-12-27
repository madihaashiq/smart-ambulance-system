using AmbulanceRush.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace AmbulanceRush.Controllers;

// Owner: Arfa. Admin dashboard: whole-system numbers, hospitals, staff accounts, add a hospital.
[Authorize(Roles = "Admin")]   // only the Admin can open this page
public class AdminPanelController : Controller
{
    private static readonly string[] Specialties = { "General", "Cardiac", "Trauma", "Burns", "Neuro" };

    private readonly Db _db;
    private readonly ILogger<AdminPanelController> _log;
    public AdminPanelController(Db db, ILogger<AdminPanelController> log) { _db = db; _log = log; }

    public IActionResult Index()
    {
        var page = new AdminPanelPage();
        try
        {
            int Count(string sql) => Convert.ToInt32(_db.Scalar(sql));
            page.Patients = Count("SELECT COUNT(*) FROM Users WHERE Role = 'Patient'");
            page.StaffCount = Count("SELECT COUNT(*) FROM Users WHERE Role = 'HospitalStaff'");
            page.HospitalCount = Count("SELECT COUNT(*) FROM Hospitals");
            page.RequestsToday = Count("SELECT COUNT(*) FROM EmergencyRequests WHERE CAST(RequestedAt AS DATE) = CAST(SYSDATETIME() AS DATE)");
            page.ActiveRequests = Count("SELECT COUNT(*) FROM EmergencyRequests WHERE Status IN ('Pending','Accepted','AmbulanceOnTheWay')");

            page.Hospitals = _db.Query(
                @"SELECT h.HospitalId, h.Name, a.AreaName,
                         (SELECT COUNT(*) FROM Beds b WHERE b.HospitalId = h.HospitalId AND b.Status = 'Available'),
                         (SELECT COUNT(*) FROM Beds b WHERE b.HospitalId = h.HospitalId),
                         (SELECT COUNT(*) FROM Ambulances m WHERE m.HospitalId = h.HospitalId AND m.Status = 'Free'),
                         (SELECT COUNT(*) FROM HospitalStaff s WHERE s.HospitalId = h.HospitalId),
                         (SELECT COUNT(*) FROM EmergencyRequests r WHERE r.HospitalId = h.HospitalId
                              AND r.Status IN ('Pending','Accepted','AmbulanceOnTheWay'))
                  FROM Hospitals h JOIN Areas a ON a.AreaId = h.AreaId
                  ORDER BY h.Name",
                r => new HospitalRowAdmin(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetInt32(3),
                                          r.GetInt32(4), r.GetInt32(5), r.GetInt32(6), r.GetInt32(7)));

            // LEFT JOIN: staff accounts that are not linked to a hospital yet are shown too (HospitalId = null)
            page.Staff = _db.Query(
                @"SELECT u.UserId, u.FullName, u.Email, s.HospitalId
                  FROM Users u LEFT JOIN HospitalStaff s ON s.UserId = u.UserId
                  WHERE u.Role = 'HospitalStaff'
                  ORDER BY (CASE WHEN s.HospitalId IS NULL THEN 0 ELSE 1 END), u.FullName",
                r => new StaffRowAdmin(r.GetInt32(0), r.GetString(1), r.GetString(2),
                                       r.IsDBNull(3) ? null : r.GetInt32(3)));

            page.PatientRows = _db.Query(
                @"SELECT TOP 100 u.UserId, u.FullName, u.Email, u.Phone, u.CreatedAt,
                         (SELECT COUNT(*) FROM EmergencyRequests r WHERE r.UserId = u.UserId)
                  FROM Users u WHERE u.Role = 'Patient'
                  ORDER BY u.CreatedAt DESC",
                r => new PatientRowAdmin(r.GetInt32(0), r.GetString(1), r.GetString(2),
                                         r.IsDBNull(3) ? null : r.GetString(3), r.GetDateTime(4), r.GetInt32(5)));

            page.Requests = _db.Query(
                @"SELECT TOP 50 r.RequestId, u.FullName, h.Name, t.TypeName,
                         CASE WHEN r.Status = 'Admitted'
                                   AND EXISTS (SELECT 1 FROM BedReservations br WHERE br.RequestId = r.RequestId AND br.Status = 'Released')
                              THEN 'Discharged' ELSE r.Status END,
                         r.RequestedAt
                  FROM EmergencyRequests r
                  JOIN Users u           ON u.UserId = r.UserId
                  JOIN Hospitals h       ON h.HospitalId = r.HospitalId
                  JOIN EmergencyTypes t  ON t.TypeId = r.TypeId
                  ORDER BY r.RequestedAt DESC",
                r => new RequestRowAdmin(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3),
                                         r.GetString(4), r.GetDateTime(5)));

            page.Areas = _db.Query("SELECT AreaId, AreaName FROM Areas ORDER BY AreaName",
                r => (r.GetInt32(0), r.GetString(1)));
            page.SpecialtyList = Specialties;
        }
        catch (SqlException ex)
        {
            _log.LogError(ex, "Admin panel query failed");
            ViewBag.Error = "Database error: " + ex.Message;
        }
        return View("~/Views/Home/AdminPanel.cshtml", page);
    }

    // Add a hospital with its beds and one ambulance
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult AddHospital(string Name, int AreaId, string Specialty, int Beds)
    {
        Name = (Name ?? "").Trim();
        if (Name.Length < 3 || Name.Length > 150) { TempData["Error"] = "Hospital name must be 3 to 150 characters."; return RedirectToAction(nameof(Index)); }
        if (Beds < 1 || Beds > 50) { TempData["Error"] = "Beds must be between 1 and 50."; return RedirectToAction(nameof(Index)); }
        if (!Specialties.Contains(Specialty)) Specialty = "General";

        try
        {
            var created = _db.Scalar(
                @"IF EXISTS (SELECT 1 FROM Hospitals WHERE Name = @n) SELECT 0
                  ELSE IF NOT EXISTS (SELECT 1 FROM Areas WHERE AreaId = @a) SELECT -1
                  ELSE
                  BEGIN
                      INSERT INTO Hospitals (Name, AreaId, Address, Latitude, Longitude, HasAmbulance, Specialty)
                      SELECT @n, AreaId, AreaName, Latitude, Longitude, 1, @s FROM Areas WHERE AreaId = @a;
                      DECLARE @id INT = SCOPE_IDENTITY();
                      DECLARE @i INT = 1;
                      WHILE @i <= @beds
                      BEGIN
                          INSERT INTO Beds (HospitalId, BedNumber, BedType, Status)
                          VALUES (@id, 'B-' + RIGHT('0' + CAST(@i AS VARCHAR(2)), 2),
                                  CASE WHEN @i <= 2 THEN 'Emergency' ELSE 'General' END, 'Available');
                          SET @i = @i + 1;
                      END
                      INSERT INTO Ambulances (HospitalId, PlateNo, Status) VALUES (@id, 'ADM-' + CAST(@id AS VARCHAR(10)), 'Free');
                      SELECT @id;
                  END",
                new SqlParameter("@n", Name), new SqlParameter("@a", AreaId),
                new SqlParameter("@s", Specialty), new SqlParameter("@beds", Beds));

            var id = Convert.ToInt32(created);
            if (id == 0) TempData["Error"] = "A hospital with this name already exists.";
            else if (id == -1) TempData["Error"] = "Please choose a valid area.";
            else { TempData["Message"] = $"Hospital added with {Beds} beds and 1 ambulance."; _log.LogInformation("Admin added hospital {HospitalId}", id); }
        }
        catch (SqlException ex)
        {
            _log.LogError(ex, "Add hospital failed");
            TempData["Error"] = "Database error: " + ex.Message;
        }
        return RedirectToAction(nameof(Index));
    }

    // Link a staff account to a hospital (or move it to another one)
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult ChangeStaffHospital(int UserId, int HospitalId)
    {
        var ok = Convert.ToInt32(_db.Scalar(
            @"IF EXISTS (SELECT 1 FROM Hospitals WHERE HospitalId = @h)
                 AND EXISTS (SELECT 1 FROM Users WHERE UserId = @u AND Role = 'HospitalStaff')
              BEGIN
                  IF EXISTS (SELECT 1 FROM HospitalStaff WHERE UserId = @u)
                      UPDATE HospitalStaff SET HospitalId = @h WHERE UserId = @u;
                  ELSE
                      INSERT INTO HospitalStaff (UserId, HospitalId) VALUES (@u, @h);
                  SELECT 1;
              END
              ELSE SELECT 0;",
            new SqlParameter("@u", UserId), new SqlParameter("@h", HospitalId)));
        TempData[ok == 1 ? "Message" : "Error"] = ok == 1
            ? "Staff hospital saved. The staff member must log out and log in again."
            : "Could not save the hospital.";
        return RedirectToAction(nameof(Index));
    }

    // Remove staff access: the account stays, but becomes a normal Patient account
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult RemoveStaff(int UserId)
    {
        _db.Execute(
            @"DELETE FROM HospitalStaff WHERE UserId = @u;
              UPDATE Users SET Role = 'Patient' WHERE UserId = @u AND Role = 'HospitalStaff';",
            new SqlParameter("@u", UserId));
        TempData["Message"] = "Staff access removed. The account is now a Patient account.";
        return RedirectToAction(nameof(Index));
    }
}

public class AdminPanelPage
{
    public int Patients { get; set; }
    public int StaffCount { get; set; }
    public int HospitalCount { get; set; }
    public int RequestsToday { get; set; }
    public int ActiveRequests { get; set; }
    public List<HospitalRowAdmin> Hospitals { get; set; } = new();
    public List<StaffRowAdmin> Staff { get; set; } = new();
    public List<PatientRowAdmin> PatientRows { get; set; } = new();
    public List<RequestRowAdmin> Requests { get; set; } = new();
    public List<(int Id, string Name)> Areas { get; set; } = new();
    public string[] SpecialtyList { get; set; } = Array.Empty<string>();
}

public record HospitalRowAdmin(int Id, string Name, string Area, int FreeBeds, int TotalBeds, int FreeAmbulances, int StaffCount, int ActiveRequests);
public record StaffRowAdmin(int UserId, string Name, string Email, int? HospitalId);
public record PatientRowAdmin(int UserId, string Name, string Email, string? Phone, DateTime Joined, int Requests);
public record RequestRowAdmin(int Id, string Patient, string Hospital, string Type, string Status, DateTime At);
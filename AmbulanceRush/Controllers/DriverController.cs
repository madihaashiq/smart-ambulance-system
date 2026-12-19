using System.Security.Claims;
using AmbulanceRush.Data;
using AmbulanceRush.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace AmbulanceRush.Controllers;

// Owner: Maha (Part 3)  (first version written with Madiha, please review)
// Driver page: the current trip and one button for the next step
// (Dispatched -> AtPatient -> ToHospital -> Completed). Work is done by sp_UpdateTripStatus.
public class DriverController : Controller
{
    private readonly Db _db;

    public DriverController(Db db) => _db = db;

    // [Authorize(Roles = "Driver")]   <- enable after Arfa's login works
    // (add: using Microsoft.AspNetCore.Authorization;)
    // Until then: DEMO MODE, choose the driver in the dropdown (?driverId=2).
    public IActionResult Index(int? driverId)
    {
        var vm = new DriverPageViewModel();
        try
        {
            vm.Drivers = _db.Query(
                @"SELECT d.DriverId, u.FullName, ISNULL(a.PlateNo, '-')
                  FROM Drivers d JOIN Users u ON u.UserId = d.UserId
                  LEFT JOIN Ambulances a ON a.AmbulanceId = d.AmbulanceId ORDER BY u.FullName",
                r => new DriverOption { DriverId = r.GetInt32(0), Name = r.GetString(1), PlateNo = r.GetString(2) });

            int? did = ResolveDriverId(driverId, out bool demo);
            vm.DemoMode = demo;
            vm.DriverId = did;
            if (did == null) return View(vm);

            var me = vm.Drivers.FirstOrDefault(d => d.DriverId == did);
            vm.DriverName = me?.Name ?? "";
            vm.PlateNo = me?.PlateNo ?? "";

            var trips = _db.Query(
                @"SELECT tr.TripId, tr.RequestId, tr.Status, u.FullName, r.ContactPhone, t.TypeName,
                         ar.AreaName, r.Landmark, h.Name, tr.StartTime, tr.EndTime
                  FROM Trips tr
                  JOIN EmergencyRequests r ON r.RequestId = tr.RequestId
                  JOIN Users u             ON u.UserId = r.UserId
                  JOIN EmergencyTypes t    ON t.TypeId = r.TypeId
                  JOIN Areas ar            ON ar.AreaId = r.AreaId
                  JOIN Hospitals h         ON h.HospitalId = r.HospitalId
                  WHERE tr.DriverId = @d
                  ORDER BY tr.StartTime DESC",
                rd => new DriverTripRow
                {
                    TripId        = rd.GetInt32(0),
                    RequestId     = rd.GetInt32(1),
                    Status        = rd.GetString(2),
                    PatientName   = rd.GetString(3),
                    Phone         = rd.GetString(4),
                    EmergencyType = rd.GetString(5),
                    AreaName      = rd.GetString(6),
                    Landmark      = rd.IsDBNull(7) ? null : rd.GetString(7),
                    HospitalName  = rd.GetString(8),
                    StartTime     = rd.GetDateTime(9),
                    EndTime       = rd.IsDBNull(10) ? null : rd.GetDateTime(10)
                },
                new SqlParameter("@d", did.Value));

            foreach (var t in trips)
            {
                if (t.Status == "Completed") { if (vm.History.Count < 5) vm.History.Add(t); }
                else if (t.Status != "Cancelled" && vm.CurrentTrip == null) vm.CurrentTrip = t;
            }
        }
        catch (SqlException)
        {
            ViewBag.Error = "The database could not be reached. Run Database/Ambulance_Rush_Database.sql " +
                            "and check the connection string in appsettings.json.";
        }
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult UpdateStatus(int tripId, string newStatus, int? driverId)
    {
        int? did = ResolveDriverId(driverId, out _);
        if (did == null) { TempData["Error"] = "Choose a driver first."; return RedirectToAction(nameof(Index)); }
        try
        {
            _db.Execute("EXEC dbo.sp_UpdateTripStatus @t, @d, @s",
                new SqlParameter("@t", tripId), new SqlParameter("@d", did.Value), new SqlParameter("@s", newStatus));
            TempData["Message"] = newStatus == "Completed" ? "Trip finished. The patient is admitted." : "Status updated: " + newStatus + ".";
        }
        catch (SqlException ex) when (ex.Number >= 50007 && ex.Number <= 50008) { TempData["Error"] = ex.Message; }
        catch (SqlException) { TempData["Error"] = "Database error. Please try again."; }
        return RedirectToAction(nameof(Index), new { driverId = did });
    }

    // Logged-in driver: from the Drivers table. Not logged in: demo mode.
    private int? ResolveDriverId(int? requested, out bool demo)
    {
        if (int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            var v = _db.Scalar("SELECT DriverId FROM Drivers WHERE UserId = @u", new SqlParameter("@u", userId));
            if (v != null) { demo = false; return Convert.ToInt32(v); }    // real driver: his own trips only
        }
        demo = true;                                                       // everybody else: demo, choose from the list
        return requested;
    }
}
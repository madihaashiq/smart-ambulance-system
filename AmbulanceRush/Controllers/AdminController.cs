using AmbulanceRush.Data;
using AmbulanceRush.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace AmbulanceRush.Controllers;

// Owner: Madiha (Part 4)
// Admin dashboard: users, hospitals and the KPI reports (vw_KPI_* views).
public class AdminController : Controller
{
    private readonly Db _db;
    private readonly Admin _admin = new Admin();

    public AdminController(Db db) => _db = db;
    [Authorize(Roles = "Admin")]
    public IActionResult Index()
    {
        var vm = new AdminDashboardViewModel();
        try
        {
            // PasswordHash is NOT selected on purpose: the dashboard must never show it.
            vm.Users = _db.Query(
                "SELECT UserId, FullName, Email, Role, IsVerified, CreatedAt FROM Users ORDER BY Role, FullName",
                r => new UserRow
                {
                    UserId     = r.GetInt32(0),
                    FullName   = r.GetString(1),
                    Email      = r.GetString(2),
                    Role       = r.GetString(3),
                    IsVerified = r.GetBoolean(4),
                    CreatedAt  = r.GetDateTime(5)
                });

            vm.Hospitals = _db.Query(
                @"SELECT h.HospitalId, h.Name, a.AreaName,
                         o.TotalBeds, o.BusyBeds, ISNULL(o.OccupancyPercent, 0),
                         u.TotalAmbulances, u.AmbulancesInUse, ISNULL(u.UtilizationPercent, 0),
                         t.AvgResponseMinutes
                  FROM Hospitals h
                  JOIN Areas a ON a.AreaId = h.AreaId
                  JOIN vw_KPI_BedOccupancy o ON o.HospitalId = h.HospitalId
                  JOIN vw_KPI_AmbulanceUtilization u ON u.HospitalId = h.HospitalId
                  LEFT JOIN vw_KPI_AvgResponseTime t ON t.HospitalId = h.HospitalId
                  ORDER BY h.Name",
                r => new HospitalKpi
                {
                    HospitalId         = r.GetInt32(0),
                    Name               = r.GetString(1),
                    AreaName           = r.GetString(2),
                    TotalBeds          = r.GetInt32(3),
                    BusyBeds           = r.GetInt32(4),
                    OccupancyPercent   = r.GetDecimal(5),
                    TotalAmbulances    = r.GetInt32(6),
                    AmbulancesInUse    = r.GetInt32(7),
                    UtilizationPercent = r.GetDecimal(8),
                    AvgResponseMinutes = r.IsDBNull(9) ? null : r.GetDecimal(9)
                });

            vm.RequestsPerDay = _db.Query(
                "SELECT RequestDate, Requests FROM vw_KPI_RequestsPerDay ORDER BY RequestDate DESC",
                r => new DailyRequests { RequestDate = r.GetDateTime(0), Requests = r.GetInt32(1) });

            // Totals are calculated by the Admin class
            vm.OverallBedOccupancy = _admin.CalculateOverallOccupancy(vm.Hospitals);
            vm.OverallAvgResponse  = _admin.CalculateAverageResponse(vm.Hospitals);
            vm.TotalRequests       = _admin.CountTotalRequests(vm.RequestsPerDay);
            vm.UsersByRole         = _admin.CountUsersByRole(vm.Users);
        }
        catch (SqlException)
        {
            ViewBag.Error = "The database could not be reached. Run Database/Ambulance_Rush_Database.sql " +
                            "and check the connection string in appsettings.json.";
        }
        return View(vm);
    }
}

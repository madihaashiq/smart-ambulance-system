using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using AmbulanceRush.Models;

namespace AmbulanceRush.Controllers;

public class HomeController : Controller
{
    public IActionResult Index()
    {
        return View();
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
        [Microsoft.AspNetCore.Authorization.Authorize]
    public IActionResult Dashboard([FromServices] AmbulanceRush.Data.Db db)
    {
        var hospitals = db.Query(
            @"SELECT h.Name, a.AreaName,
                (SELECT COUNT(*) FROM Beds b WHERE b.HospitalId = h.HospitalId AND b.Status = 'Available'),
                (SELECT COUNT(*) FROM Ambulances m WHERE m.HospitalId = h.HospitalId AND m.Status = 'Free')
              FROM Hospitals h JOIN Areas a ON a.AreaId = h.AreaId
              ORDER BY h.Name",
            r => (Name: r.GetString(0), Area: r.GetString(1), Beds: r.GetInt32(2), Ambulances: r.GetInt32(3)));

        return View(hospitals);
    }
        [Microsoft.AspNetCore.Authorization.Authorize]
    public IActionResult Emergency([FromServices] AmbulanceRush.Data.Db db,
        string? Type, string? Area)
    {
        ViewBag.Areas = db.Query("SELECT AreaName FROM Areas ORDER BY AreaName", r => r.GetString(0));

        if (HttpContext.Request.Method == "POST")
            ViewBag.Message = $"{Type} in {Area}: details received. No ambulance has been sent (demo).";

        return View();
    }
        [Microsoft.AspNetCore.Authorization.Authorize]
    public IActionResult Map([FromServices] AmbulanceRush.Data.Db db)
    {
        ViewBag.Hospitals = db.Query(
            @"SELECT h.Name, h.Latitude, h.Longitude,
                (SELECT COUNT(*) FROM Beds b WHERE b.HospitalId = h.HospitalId AND b.Status = 'Available')
              FROM Hospitals h",
            r => new { name = r.GetString(0), lat = (double)r.GetDecimal(1),
                       lng = (double)r.GetDecimal(2), beds = r.GetInt32(3) });

        ViewBag.Roads = db.Query(
            @"SELECT a.Latitude, a.Longitude, b.Latitude, b.Longitude, r.TravelMinutes
              FROM Roads r
              JOIN Areas a ON a.AreaId = r.FromAreaId
              JOIN Areas b ON b.AreaId = r.ToAreaId",
            r => new { fromLat = (double)r.GetDecimal(0), fromLng = (double)r.GetDecimal(1),
                       toLat = (double)r.GetDecimal(2), toLng = (double)r.GetDecimal(3),
                       minutes = r.GetInt32(4) });

        return View();
    }
}
    
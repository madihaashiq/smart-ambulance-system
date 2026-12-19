using AmbulanceRush.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AmbulanceRush.Controllers;

public class BedOccupancyRow
{
    public int HospitalId { get; set; }
    public string Hospital { get; set; } = "";
    public int TotalBeds { get; set; }
    public int BusyBeds { get; set; }
    public decimal? OccupancyPercent { get; set; }
}

[Authorize(Roles = "HospitalStaff,Admin")]
public class ReportController : Controller
{
    private readonly Db _db;

    public ReportController(Db db)
    {
        _db = db;
    }

    public IActionResult BedOccupancy()
    {
        var rows = _db.Query(
            "SELECT HospitalId, Hospital, TotalBeds, BusyBeds, OccupancyPercent FROM vw_KPI_BedOccupancy ORDER BY Hospital",
            rd => new BedOccupancyRow
            {
                HospitalId       = rd.GetInt32(0),
                Hospital         = rd.GetString(1),
                TotalBeds        = rd.GetInt32(2),
                BusyBeds         = rd.GetInt32(3),
                OccupancyPercent = rd.IsDBNull(4) ? null : rd.GetDecimal(4)
            });

        return View(rows);
    }
}
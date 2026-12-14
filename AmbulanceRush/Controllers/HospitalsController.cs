using AmbulanceRush.Data;
using AmbulanceRush.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace AmbulanceRush.Controllers;

// Owner: Madiha (Part 4)
// /Hospitals                 -> all hospitals (no area chosen)
// /Hospitals?areaId=1        -> nearby hospitals, nearest first (sp_FindNearbyHospitals)
// /Hospitals?areaId=1&maxKm=5
public class HospitalsController : Controller
{
    private readonly Db _db;
    private readonly HospitalSearch _search = new HospitalSearch();

    public HospitalsController(Db db) => _db = db;

    public IActionResult Index(int? areaId, double? maxKm)
    {
        var vm = new HospitalSearchViewModel { SelectedAreaId = areaId, MaxKm = maxKm };
        try
        {
            vm.Areas = _db.Query("SELECT AreaId, AreaName, Latitude, Longitude FROM Areas ORDER BY AreaName",
                r => new Area
                {
                    AreaId = r.GetInt32(0),
                    AreaName = r.GetString(1),
                    Latitude = (double)r.GetDecimal(2),
                    Longitude = (double)r.GetDecimal(3)
                });

            if (areaId != null)
            {
                // Stored procedure call (parameters are never glued into the text: no SQL injection)
                vm.Hospitals = _db.Query(
                    "EXEC dbo.sp_FindNearbyHospitals @AreaId, @MaxKm",
                    r => new HospitalNearby
                    {
                        HospitalId     = r.GetInt32(0),
                        Name           = r.GetString(1),
                        AreaName       = r.GetString(2),
                        Phone          = r.IsDBNull(3) ? null : r.GetString(3),
                        HasAmbulance   = r.GetBoolean(4),
                        DistanceKm     = r.GetDouble(5),
                        FreeBeds       = r.GetInt32(6),
                        FreeAmbulances = r.GetInt32(7)
                    },
                    new SqlParameter("@AreaId", areaId.Value),
                    new SqlParameter("@MaxKm", (object?)maxKm ?? DBNull.Value));

                vm.Nearest = _search.FindNearest(vm.Hospitals);
            }
        }
        catch (SqlException)
        {
            ViewBag.Error = "The database could not be reached. Run Database/Ambulance_Rush_Database.sql " +
                            "and check the connection string in appsettings.json.";
        }
        return View(vm);
    }
}

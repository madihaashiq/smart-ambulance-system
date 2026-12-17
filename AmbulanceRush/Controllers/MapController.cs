using AmbulanceRush.Data;
using AmbulanceRush.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace AmbulanceRush.Controllers;

// Owner: Madiha (Part 4)
// /Map           -> the tracking map page (Leaflet + OpenStreetMap)
// /Map/Data      -> JSON: areas, hospitals, roads (the page JavaScript reads it)
// /Map/Route?fromAreaId=1&toAreaId=4 -> JSON: shortest route (Dijkstra in CityMap)
public class MapController : Controller
{
    private readonly Db _db;

    public MapController(Db db) => _db = db;

    public IActionResult Index() => View();

    [HttpGet]
    public IActionResult Data()
    {
        try
        {
            var areas = LoadAreas();
            var roads = LoadRoads();
            var hospitals = _db.Query(
                "SELECT HospitalId, Name, AreaId, Latitude, Longitude, HasAmbulance FROM Hospitals ORDER BY Name",
                r => new
                {
                    hospitalId = r.GetInt32(0),
                    name = r.GetString(1),
                    areaId = r.GetInt32(2),
                    latitude = (double)r.GetDecimal(3),
                    longitude = (double)r.GetDecimal(4),
                    hasAmbulance = r.GetBoolean(5)
                });
            return Json(new { areas, roads, hospitals });
        }
        catch (SqlException)
        {
            return StatusCode(503, new { error = "The database could not be reached." });
        }
    }

    [HttpGet]
    public IActionResult Route(int fromAreaId, int toAreaId)
    {
        try
        {
            var map = new CityMap(LoadAreas(), LoadRoads());
            var path = map.FindShortestPath(fromAreaId, toAreaId);
            if (!path.Found) return NotFound(new { error = "No road connects these two areas." });

            var points = new List<object>();
            foreach (var id in path.AreaIds)
            {
                var a = map.Areas.First(x => x.AreaId == id);
                points.Add(new { areaId = a.AreaId, name = a.AreaName, latitude = a.Latitude, longitude = a.Longitude });
            }
            return Json(new { totalMinutes = path.TotalMinutes, points });
        }
        catch (SqlException)
        {
            return StatusCode(503, new { error = "The database could not be reached." });
        }
    }

    private List<Area> LoadAreas() => _db.Query(
        "SELECT AreaId, AreaName, Latitude, Longitude FROM Areas ORDER BY AreaName",
        r => new Area
        {
            AreaId = r.GetInt32(0),
            AreaName = r.GetString(1),
            Latitude = (double)r.GetDecimal(2),
            Longitude = (double)r.GetDecimal(3)
        });

    private List<Road> LoadRoads() => _db.Query(
        "SELECT RoadId, FromAreaId, ToAreaId, TravelMinutes FROM Roads",
        r => new Road
        {
            RoadId = r.GetInt32(0),
            FromAreaId = r.GetInt32(1),
            ToAreaId = r.GetInt32(2),
            TravelMinutes = r.GetInt32(3)
        });
}

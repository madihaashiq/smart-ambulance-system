namespace AmbulanceRush.Models;

// Owner: Madiha (Part 4)
// One row returned by sp_FindNearbyHospitals.
public class HospitalNearby
{
    public int HospitalId { get; set; }
    public string Name { get; set; } = "";
    public string AreaName { get; set; } = "";
    public string? Phone { get; set; }
    public bool HasAmbulance { get; set; }
    public double DistanceKm { get; set; }
    public int FreeBeds { get; set; }
    public int FreeAmbulances { get; set; }
}

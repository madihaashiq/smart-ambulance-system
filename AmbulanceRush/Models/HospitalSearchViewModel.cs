namespace AmbulanceRush.Models;

// Owner: Madiha (Part 4)
// Everything the Hospitals page needs, in one object.
public class HospitalSearchViewModel
{
    public List<Area> Areas { get; set; } = new();
    public int? SelectedAreaId { get; set; }
    public double? MaxKm { get; set; }
    public List<HospitalNearby> Hospitals { get; set; } = new();
    public HospitalNearby? Nearest { get; set; }
}

namespace AmbulanceRush.Models;

// Owner: Madiha (Part 4)
// One road between two areas. The city map treats every road as two-way.
public class Road
{
    public int RoadId { get; set; }
    public int FromAreaId { get; set; }
    public int ToAreaId { get; set; }
    public int TravelMinutes { get; set; }
}

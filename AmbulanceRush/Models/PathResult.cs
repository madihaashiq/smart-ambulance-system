namespace AmbulanceRush.Models;

// Owner: Madiha (Part 4)
// Answer of the shortest-path search: the areas to drive through and the total time.
public class PathResult
{
    public bool Found { get; set; }
    public List<int> AreaIds { get; set; } = new();   // from start area to end area, in order
    public int TotalMinutes { get; set; }
}

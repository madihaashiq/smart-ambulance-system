namespace AmbulanceRush.Models;

// Owner: Madiha (Part 4)
// The map of Lahore: areas are the points, roads are the lines between them.
// Business logic only: NO Console input/output and NO database code.
// The controller loads Areas and Roads from the database and passes the Lists in.
public class CityMap
{
    public List<Area> Areas { get; set; } = new();
    public List<Road> Roads { get; set; } = new();

    public CityMap() { }

    public CityMap(List<Area> areas, List<Road> roads)
    {
        Areas = areas;
        Roads = roads;
    }

    // Dijkstra's algorithm: finds the path with the smallest total travel time.
    public PathResult FindShortestPath(int startAreaId, int endAreaId)
    {
        var result = new PathResult();

        // 1) every area starts with "infinite" distance, except the start (0)
        var minutes = new Dictionary<int, int>();
        var previous = new Dictionary<int, int>();
        var done = new HashSet<int>();
        foreach (var a in Areas) minutes[a.AreaId] = int.MaxValue;

        if (!minutes.ContainsKey(startAreaId) || !minutes.ContainsKey(endAreaId)) return result;
        minutes[startAreaId] = 0;

        while (true)
        {
            // 2) pick the not-finished area with the smallest distance
            int current = -1;
            foreach (var a in Areas)
            {
                if (done.Contains(a.AreaId) || minutes[a.AreaId] == int.MaxValue) continue;
                if (current == -1 || minutes[a.AreaId] < minutes[current]) current = a.AreaId;
            }
            if (current == -1) break;          // nothing reachable is left
            if (current == endAreaId) break;   // reached the target: its distance is final
            done.Add(current);

            // 3) look at every road from this area (roads work in both directions)
            foreach (var road in Roads)
            {
                int neighbour;
                if (road.FromAreaId == current) neighbour = road.ToAreaId;
                else if (road.ToAreaId == current) neighbour = road.FromAreaId;
                else continue;

                if (!minutes.ContainsKey(neighbour) || done.Contains(neighbour)) continue;
                int newMinutes = minutes[current] + road.TravelMinutes;
                if (newMinutes < minutes[neighbour])
                {
                    minutes[neighbour] = newMinutes;   // found a faster way
                    previous[neighbour] = current;
                }
            }
        }

        if (minutes[endAreaId] == int.MaxValue) return result;   // no road connects them

        // 4) walk backwards from the end to the start to build the path
        var path = new List<int>();
        int step = endAreaId;
        path.Add(step);
        while (step != startAreaId)
        {
            step = previous[step];
            path.Add(step);
        }
        path.Reverse();

        result.Found = true;
        result.AreaIds = path;
        result.TotalMinutes = minutes[endAreaId];
        return result;
    }
}

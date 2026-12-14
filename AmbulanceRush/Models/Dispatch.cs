namespace AmbulanceRush.Models;

// Abstraction: every emergency must say how urgent it is
public abstract class EmergencyCase
{
    public abstract int GetPriority();   // 1 = most urgent

    public static EmergencyCase Create(string type) => type switch
    {
        "Heart Attack" => new HeartAttackCase(),
        "Accident" => new AccidentCase(),
        _ => new FireInjuryCase()
    };
}

// Inheritance and polymorphism
public class HeartAttackCase : EmergencyCase { public override int GetPriority() => 1; }
public class AccidentCase : EmergencyCase { public override int GetPriority() => 2; }
public class FireInjuryCase : EmergencyCase { public override int GetPriority() => 3; }

public class RoadMap
{
    private readonly List<(int From, int To, int Minutes)> _roads;
    public RoadMap(List<(int From, int To, int Minutes)> roads) => _roads = roads;

    // Dijkstra: shortest travel time from one area to every other area
    public Dictionary<int, int> ShortestTimes(int start)
    {
        var best = new Dictionary<int, int> { [start] = 0 };
        var queue = new PriorityQueue<int, int>();
        queue.Enqueue(start, 0);

        while (queue.TryDequeue(out var area, out var time))
        {
            if (time > best[area]) continue;

            foreach (var road in _roads)
            {
                if (road.From != area && road.To != area) continue;
                var next = road.From == area ? road.To : road.From;
                var total = time + road.Minutes;

                if (!best.TryGetValue(next, out var old) || total < old)
                {
                    best[next] = total;
                    queue.Enqueue(next, total);
                }
            }
        }
        return best;
    }
}

public record HospitalOption(int Id, string Name, int Minutes, int FreeBeds)
{
    // Lower score is better: short drive and more free beds
    public double Score => Minutes - 0.5 * FreeBeds;
}

public record QueueItem(int RequestId, string Type, string Area, string Hospital, DateTime RequestedAt, bool Mine)
{
    public int Priority => EmergencyCase.Create(Type).GetPriority();
}

public class ResultsPage
{
    public string Type { get; set; } = "";
    public string Area { get; set; } = "";
    public string Phone { get; set; } = "";
    public string? Landmark { get; set; }
    public List<HospitalOption> Hospitals { get; set; } = new();
    public List<QueueItem> Queue { get; set; } = new();
}
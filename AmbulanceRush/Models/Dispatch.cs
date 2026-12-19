namespace AmbulanceRush.Models;

// Abstraction: every emergency must say how urgent it is
public abstract class EmergencyCase
{
    public abstract int GetPriority(); 
        public abstract string NeededSpecialty { get; }  // 1 = most urgent

    public static EmergencyCase Create(string type) => type switch
    {
        "Heart Attack" => new HeartAttackCase(),
                "Stroke" => new StrokeCase(),
        "Accident" => new AccidentCase(),
        _ => new FireInjuryCase()
    };
}

// Inheritance and polymorphism
public class HeartAttackCase : EmergencyCase { public override int GetPriority() => 1; public override string NeededSpecialty => "Cardiac"; }
public class AccidentCase : EmergencyCase { public override int GetPriority() => 2; public override string NeededSpecialty => "Trauma"; }
public class FireInjuryCase : EmergencyCase { public override int GetPriority() => 3; public override string NeededSpecialty => "Burns"; }
public class StrokeCase : EmergencyCase { public override int GetPriority() => 1; public override string NeededSpecialty => "Neuro"; }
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

public record HospitalOption(int Id, string Name, int Minutes, int FreeBeds, string Specialty, bool Match)
{
    // Lower score is better: short drive, more free beds, right specialty
    public double Score => Minutes - 0.5 * FreeBeds - (Match ? 5 : 0);
    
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
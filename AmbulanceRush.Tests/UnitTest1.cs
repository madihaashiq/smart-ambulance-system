using AmbulanceRush.Models;
using Xunit;

public class DispatchTests
{
    [Fact]
    public void Factory_creates_the_right_case()
    {
        Assert.IsType<HeartAttackCase>(EmergencyCase.Create("Heart Attack"));
        Assert.IsType<StrokeCase>(EmergencyCase.Create("Stroke"));
    }

    [Fact]
    public void Heart_attack_is_more_urgent_than_fire()
    {
        Assert.True(EmergencyCase.Create("Heart Attack").GetPriority() < EmergencyCase.Create("Fire Injury").GetPriority());
        Assert.Equal(1, EmergencyCase.Create("Stroke").GetPriority());
        Assert.Equal("Burns", EmergencyCase.Create("Fire Injury").NeededSpecialty);
    }

    [Fact]
    public void Dijkstra_takes_the_shortcut()
    {
        var map = new RoadMap(new List<(int, int, int)> { (1, 2, 5), (2, 3, 5), (1, 3, 20), (3, 4, 2) });
        var times = map.ShortestTimes(1);
        Assert.Equal(0, times[1]);
        Assert.Equal(10, times[3]);   // 5 + 5, not the direct 20
        Assert.Equal(12, times[4]);
    }

    [Fact]
    public void Unreachable_area_is_missing()
    {
        var map = new RoadMap(new List<(int, int, int)> { (1, 2, 5) });
        Assert.False(map.ShortestTimes(1).ContainsKey(9));
    }

    [Fact]
    public void Hospital_score_rewards_the_right_specialty()
    {
        Assert.Equal(3, new HospitalOption(1, "A", 10, 4, "Cardiac", true).Score);
        Assert.Equal(8, new HospitalOption(1, "A", 10, 4, "Cardiac", false).Score);
        Assert.True(new HospitalOption(1, "A", 5, 0, "x", false).Score < new HospitalOption(2, "B", 9, 0, "x", false).Score);
    }

    [Fact]
    public void Queue_is_ordered_by_priority_then_time()
    {
        var items = new[]
        {
            new QueueItem(1, "Fire Injury",  "a", "h", new DateTime(2026, 1, 1, 10, 0, 0), false),
            new QueueItem(2, "Stroke",       "a", "h", new DateTime(2026, 1, 1, 10, 5, 0), false),
            new QueueItem(3, "Heart Attack", "a", "h", new DateTime(2026, 1, 1, 10, 1, 0), false),
        };
        var order = items.OrderBy(i => i.Priority).ThenBy(i => i.RequestedAt).Select(i => i.RequestId).ToArray();
        Assert.Equal(new[] { 3, 2, 1 }, order);
    }
}
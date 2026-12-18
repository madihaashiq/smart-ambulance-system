namespace AmbulanceRush.Models;

// Owner: Madiha (Part 4)
// Admin is a User (inheritance). The methods below only do calculations on Lists
// that the controller passes in: NO Console input/output and NO database code here.
public class Admin : User
{
    // Bed occupancy of the whole city, in percent.
    public double CalculateOverallOccupancy(List<HospitalKpi> hospitals)
    {
        int total = 0, busy = 0;
        foreach (var h in hospitals)
        {
            total += h.TotalBeds;
            busy += h.BusyBeds;
        }
        return total == 0 ? 0 : Math.Round(100.0 * busy / total, 1);
    }

    // Average of the hospitals' average response times (hospitals with no data are skipped).
    public decimal? CalculateAverageResponse(List<HospitalKpi> hospitals)
    {
        decimal sum = 0;
        int count = 0;
        foreach (var h in hospitals)
        {
            if (h.AvgResponseMinutes == null) continue;
            sum += h.AvgResponseMinutes.Value;
            count++;
        }
        return count == 0 ? null : Math.Round(sum / count, 1);
    }

    public int CountTotalRequests(List<DailyRequests> days)
    {
        int total = 0;
        foreach (var d in days) total += d.Requests;
        return total;
    }

    // How many users per role, for example Patient = 5, Admin = 1.
    public Dictionary<string, int> CountUsersByRole(List<UserRow> users)
    {
        var result = new Dictionary<string, int>();
        foreach (var u in users)
        {
            if (!result.ContainsKey(u.Role)) result[u.Role] = 0;
            result[u.Role]++;
        }
        return result;
    }
}

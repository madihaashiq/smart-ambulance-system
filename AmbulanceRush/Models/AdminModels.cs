namespace AmbulanceRush.Models;

// Owner: Madiha (Part 4)
// Small data classes for the Admin dashboard. One row of each report.

public class UserRow
{
    public int UserId { get; set; }
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Role { get; set; } = "";
    public bool IsVerified { get; set; }
    public DateTime CreatedAt { get; set; }
}

// One hospital with its KPI numbers (from the vw_KPI_* views)
public class HospitalKpi
{
    public int HospitalId { get; set; }
    public string Name { get; set; } = "";
    public string AreaName { get; set; } = "";
    public int TotalBeds { get; set; }
    public int BusyBeds { get; set; }
    public decimal OccupancyPercent { get; set; }
    public int TotalAmbulances { get; set; }
    public int AmbulancesInUse { get; set; }
    public decimal UtilizationPercent { get; set; }
    public decimal? AvgResponseMinutes { get; set; }   // null = no accepted requests yet
}

public class DailyRequests
{
    public DateTime RequestDate { get; set; }
    public int Requests { get; set; }
}

public class AdminDashboardViewModel
{
    public List<UserRow> Users { get; set; } = new();
    public List<HospitalKpi> Hospitals { get; set; } = new();
    public List<DailyRequests> RequestsPerDay { get; set; } = new();

    // Filled by the Admin class (logic), not by SQL
    public int TotalRequests { get; set; }
    public double OverallBedOccupancy { get; set; }
    public decimal? OverallAvgResponse { get; set; }
    public Dictionary<string, int> UsersByRole { get; set; } = new();
}

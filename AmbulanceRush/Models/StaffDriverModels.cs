namespace AmbulanceRush.Models;

// Small data classes for the Hospital Staff page (Part 2) and the Driver page (Part 3).

public class StaffRequestRow
{
    public int RequestId { get; set; }
    public string PatientName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string EmergencyType { get; set; } = "";
    public string AreaName { get; set; } = "";
    public string? Landmark { get; set; }
    public string Status { get; set; } = "";          // Pending, Accepted, AmbulanceOnTheWay, Admitted
    public DateTime RequestedAt { get; set; }
    public string? BedNumber { get; set; }
    public string? PlateNo { get; set; }
    public string? TripStatus { get; set; }
}

public class StaffHospitalOption
{
    public int HospitalId { get; set; }
    public string Name { get; set; } = "";
}

public class StaffDashboardViewModel
{
    public int? HospitalId { get; set; }
    public string HospitalName { get; set; } = "";
    public bool DemoMode { get; set; }                  // true = not logged in, hospital chosen from a list
    public List<StaffHospitalOption> Hospitals { get; set; } = new();
    public List<StaffRequestRow> Pending { get; set; } = new();
    public List<StaffRequestRow> InProgress { get; set; } = new();   // Accepted, AmbulanceOnTheWay
    public List<StaffRequestRow> Admitted { get; set; } = new();
    public int FreeBeds { get; set; }
    public int FreeAmbulances { get; set; }
}

public class DriverOption
{
    public int DriverId { get; set; }
    public string Name { get; set; } = "";
    public string PlateNo { get; set; } = "";
}

public class DriverTripRow
{
    public int TripId { get; set; }
    public int RequestId { get; set; }
    public string Status { get; set; } = "";           // Dispatched, AtPatient, ToHospital, Completed
    public string PatientName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string EmergencyType { get; set; } = "";
    public string AreaName { get; set; } = "";
    public string? Landmark { get; set; }
    public string HospitalName { get; set; } = "";
    public DateTime StartTime { get; set; }
    public DateTime? EndTime { get; set; }
}

public class DriverPageViewModel
{
    public int? DriverId { get; set; }
    public string DriverName { get; set; } = "";
    public string PlateNo { get; set; } = "";
    public bool DemoMode { get; set; }
    public List<DriverOption> Drivers { get; set; } = new();
    public DriverTripRow? CurrentTrip { get; set; }
    public List<DriverTripRow> History { get; set; } = new();
}
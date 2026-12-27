namespace AmbulanceRush.Models;

// Owner: Arfa (Part 1)
public abstract class User
{
    public int UserId { get; set; }
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string? Phone { get; set; }
    public string Role { get; set; } = "";        // Patient, HospitalStaff, Driver, Admin
    public bool IsVerified { get; set; }
    public DateTime CreatedAt { get; set; }

    // Which page opens first after login, depending on the role
       public static (string Controller, string Action) HomeFor(string role) =>
        role switch
        {
            "Admin" => ("AdminPanel", "Index"),
            "HospitalStaff" => ("StaffRequests", "Index"),
            _ => ("Home", "Emergency")
        };
}
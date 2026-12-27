using System.Text.RegularExpressions;

namespace AmbulanceRush.Models;

// Owner: Arfa (Part 1)
public class EmergencyRequest
{
    public int RequestId { get; set; }
    public string ContactPhone { get; set; } = "";
    public string? Landmark { get; set; }
    public string Status { get; set; } = "Pending";   // Pending, Accepted, Rejected, AmbulanceOnTheWay, Admitted, Cancelled, NoResponse
    public DateTime RequestedAt { get; set; }
    public int Condition { get; set; } = 3;           // 1 Critical, 2 Serious, 3 Stable
    public bool Waiting { get; set; }                 // true = joins the waiting queue (no bed yet)
    public Patient? Patient { get; set; }             // who made the request

    // Validation lives inside the class: returns an error text, or null when the request is fine
    public string? Validate()
    {
        if (!Regex.IsMatch(ContactPhone ?? "", @"^(03\d{9}|\+923\d{9})$"))
            return "Phone number must look like 03001234567.";
        if (Landmark != null && Landmark.Length > 250)
            return "The landmark text is too long.";
        return null;
    }
}
namespace AmbulanceRush.Models;

// Owner: Arfa (Part 1)
public class Patient : User
{
    // A patient creates an emergency request (the request knows who made it)
    public EmergencyRequest NewRequest(string phone, string? landmark, int condition, bool waiting) =>
        new EmergencyRequest
        {
            Patient = this,
            ContactPhone = phone,
            Landmark = landmark,
            Condition = condition is 1 or 2 ? condition : 3,
            Waiting = waiting
        };
}
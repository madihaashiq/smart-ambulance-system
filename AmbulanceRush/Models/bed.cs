namespace AmbulanceRush.Models
{
    public class Bed
    {
        public int BedId { get; set; }
        public int HospitalId { get; set; }
        public string BedNumber { get; set; } = "";
        public string BedType { get; set; } = "General";   // General, ICU, Emergency
        public string Status { get; set; } = "Available";  // Available, Reserved, Occupied
    }
}
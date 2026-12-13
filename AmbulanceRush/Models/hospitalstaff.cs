namespace AmbulanceRush.Models
{
    public class BedReservation
    {
        public int ReservationId { get; set; }
        public int RequestId { get; set; }   // links to Arfa's EmergencyRequest
        public int BedId { get; set; }       // links to Bed
        public string Status { get; set; } = "Reserved";  // Reserved, Occupied, Released
        public DateTime ReservedAt { get; set; } = DateTime.Now;
        public DateTime? ReleasedAt { get; set; }         // empty until released
    }
}
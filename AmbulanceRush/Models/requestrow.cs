namespace AmbulanceRush.Models
{
    public class RequestRow
    {
        public int RequestId { get; set; }
        public string PatientName { get; set; } = "";
        public string ContactPhone { get; set; } = "";
        public string TypeName { get; set; } = "";
        public int Priority { get; set; }          // 1 = most urgent
        public string? Landmark { get; set; }
        public string AreaName { get; set; } = "";
        public string Status { get; set; } = "";
        public DateTime RequestedAt { get; set; }
    }
}
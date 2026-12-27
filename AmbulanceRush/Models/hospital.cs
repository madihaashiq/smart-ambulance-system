namespace AmbulanceRush.Models
{
    public class Hospital
    {
        public int HospitalId { get; set; }
        public string Name { get; set; } = "";
        public int AreaId { get; set; }
        public string? Address { get; set; }
        public string? Phone { get; set; }
        public decimal Latitude { get; set; }
        public decimal Longitude { get; set; }
        public bool HasAmbulance { get; set; } = true;
    }
}
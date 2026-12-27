namespace AmbulanceRush.Models
{
    public class HospitalStaff
    {
        public int StaffId { get; set; }
        public int UserId { get; set; }      // links to Arfa's User (the login account)
        public int HospitalId { get; set; }  // which hospital this person works at
        public string Name { get; set; } = "";
    }
}
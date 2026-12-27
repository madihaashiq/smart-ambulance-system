using Microsoft.Data.SqlClient;

namespace AmbulanceRush.Services;

public partial class BedService
{
    public ServiceResult MarkContacted(int requestId, int hospitalId)
    {
        var rows = _db.Execute(@"
            UPDATE EmergencyRequests SET ContactedAt = SYSDATETIME()
            WHERE RequestId = @r AND HospitalId = @h AND ContactedAt IS NULL",
            new SqlParameter("@r", requestId),
            new SqlParameter("@h", hospitalId));

        return rows > 0
            ? new ServiceResult(true, "Patient marked as contacted.")
            : new ServiceResult(false, "Already marked as contacted, or request not found.");
    }

    public DateTime? GetContactedAt(int requestId)
    {
        var value = _db.Scalar(
            "SELECT ContactedAt FROM EmergencyRequests WHERE RequestId = @r",
            new SqlParameter("@r", requestId));
        return value == null ? null : (DateTime)value;
    }
}
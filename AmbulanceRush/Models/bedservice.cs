using AmbulanceRush.Data;
using AmbulanceRush.Models;
using Microsoft.Data.SqlClient;

namespace AmbulanceRush.Services;

public record ServiceResult(bool Ok, string Message);

public partial class BedService
{
    private readonly Db _db;

    public BedService(Db db)
    {
        _db = db;
    }

    // Which hospital does this logged-in staff member work at?
    public int? GetHospitalIdForStaff(int userId)
    {
        var result = _db.Scalar(
            "SELECT HospitalId FROM HospitalStaff WHERE UserId = @u",
            new SqlParameter("@u", userId));
        return result == null ? null : (int)result;
    }

    // All requests sent to a hospital: pending first, then most urgent, then oldest
    public List<RequestRow> GetRequests(int hospitalId)
    {
        return _db.Query(@"
            SELECT r.RequestId, u.FullName, r.ContactPhone, t.TypeName, t.Priority,
                   r.Landmark, a.AreaName, r.Status, r.RequestedAt
            FROM EmergencyRequests r
            JOIN Users u          ON u.UserId  = r.UserId
            JOIN EmergencyTypes t ON t.TypeId  = r.TypeId
            JOIN Areas a          ON a.AreaId  = r.AreaId
            WHERE r.HospitalId = @h
            ORDER BY CASE WHEN r.Status = 'Pending' THEN 0 ELSE 1 END,
                     t.Priority, r.RequestedAt",
            rd => new RequestRow
            {
                RequestId    = rd.GetInt32(0),
                PatientName  = rd.GetString(1),
                ContactPhone = rd.GetString(2),
                TypeName     = rd.GetString(3),
                Priority     = rd.GetInt32(4),
                Landmark     = rd.IsDBNull(5) ? null : rd.GetString(5),
                AreaName     = rd.GetString(6),
                Status       = rd.GetString(7),
                RequestedAt  = rd.GetDateTime(8)
            },
            new SqlParameter("@h", hospitalId));
    }

    public RequestRow? GetRequest(int requestId, int hospitalId)
    {
        return GetRequests(hospitalId).FirstOrDefault(r => r.RequestId == requestId);
    }

    public List<Bed> GetBeds(int hospitalId)
    {
        return _db.Query(
            "SELECT BedId, HospitalId, BedNumber, BedType, Status FROM Beds WHERE HospitalId = @h ORDER BY BedNumber",
            rd => new Bed
            {
                BedId      = rd.GetInt32(0),
                HospitalId = rd.GetInt32(1),
                BedNumber  = rd.GetString(2),
                BedType    = rd.GetString(3),
                Status     = rd.GetString(4)
            },
            new SqlParameter("@h", hospitalId));
    }

    // Staff may only act on requests sent to THEIR hospital
    private bool BelongsToHospital(int requestId, int hospitalId)
    {
        var count = (int)_db.Scalar(
            "SELECT COUNT(*) FROM EmergencyRequests WHERE RequestId = @r AND HospitalId = @h",
            new SqlParameter("@r", requestId),
            new SqlParameter("@h", hospitalId))!;
        return count > 0;
    }

    public ServiceResult Accept(int requestId, int staffUserId, int hospitalId, string? bedType)
    {
        if (!BelongsToHospital(requestId, hospitalId))
            return new ServiceResult(false, "This request does not belong to your hospital.");
        try
        {
            _db.Scalar("EXEC sp_ReserveBed @RequestId, @StaffUserId, @BedType",
                new SqlParameter("@RequestId", requestId),
                new SqlParameter("@StaffUserId", staffUserId),
                new SqlParameter("@BedType", (object?)bedType ?? DBNull.Value));
            return new ServiceResult(true, "Request accepted and a bed was reserved.");
        }
        catch (SqlException ex)
        {
            return new ServiceResult(false, FriendlyMessage(ex));
        }
    }

    public ServiceResult Reject(int requestId, int staffUserId, int hospitalId)
    {
        if (!BelongsToHospital(requestId, hospitalId))
            return new ServiceResult(false, "This request does not belong to your hospital.");
        try
        {
            _db.Execute("EXEC sp_RejectRequest @RequestId, @StaffUserId",
                new SqlParameter("@RequestId", requestId),
                new SqlParameter("@StaffUserId", staffUserId));
            return new ServiceResult(true, "Request rejected.");
        }
        catch (SqlException ex)
        {
            return new ServiceResult(false, FriendlyMessage(ex));
        }
    }

    // Used by Part 1 (cancel) and Part 3 (admitted)
    public ServiceResult ReleaseBed(int requestId)
    {
        try
        {
            _db.Execute("EXEC sp_ReleaseBed @RequestId", new SqlParameter("@RequestId", requestId));
            return new ServiceResult(true, "Bed released.");
        }
        catch (SqlException ex)
        {
            return new ServiceResult(false, FriendlyMessage(ex));
        }
    }

    public ServiceResult OccupyBed(int requestId)
    {
        try
        {
            _db.Execute("EXEC sp_OccupyBed @RequestId", new SqlParameter("@RequestId", requestId));
            return new ServiceResult(true, "Bed is now occupied.");
        }
        catch (SqlException ex)
        {
            return new ServiceResult(false, FriendlyMessage(ex));
        }
    }

    // ---- Update beds ----

    private static readonly string[] BedTypes = { "General", "ICU", "Emergency" };

    public ServiceResult AddBed(int hospitalId, string? bedNumber, string? bedType)
    {
        bedNumber = bedNumber?.Trim();
        if (string.IsNullOrEmpty(bedNumber) || bedNumber.Length > 20)
            return new ServiceResult(false, "Enter a bed number (up to 20 characters).");
        if (bedType == null || !BedTypes.Contains(bedType))
            return new ServiceResult(false, "Choose a valid bed type.");

        try
        {
            _db.Execute(
                "INSERT INTO Beds (HospitalId, BedNumber, BedType) VALUES (@h, @n, @t)",
                new SqlParameter("@h", hospitalId),
                new SqlParameter("@n", bedNumber),
                new SqlParameter("@t", bedType));
            return new ServiceResult(true, "Bed " + bedNumber + " added.");
        }
        catch (SqlException ex) when (ex.Number == 2627 || ex.Number == 2601)
        {
            return new ServiceResult(false, "A bed with this number already exists.");
        }
    }

    // Only a free bed that has never been used by a request can be deleted
    public ServiceResult DeleteBed(int hospitalId, int bedId)
    {
        var rows = _db.Execute(@"
            DELETE FROM Beds
            WHERE BedId = @b AND HospitalId = @h AND Status = 'Available'
              AND NOT EXISTS (SELECT 1 FROM BedReservations WHERE BedId = @b)",
            new SqlParameter("@b", bedId),
            new SqlParameter("@h", hospitalId));

        return rows > 0
            ? new ServiceResult(true, "Bed deleted.")
            : new ServiceResult(false, "Only an available bed with no reservation history can be deleted.");
    }

    // Our own errors (50001 to 50005) have readable messages; hide anything else
    private static string FriendlyMessage(SqlException ex)
    {
        return ex.Number >= 50001 && ex.Number <= 50005
            ? ex.Message
            : "Something went wrong. Please try again.";
    }
}
using AmbulanceRush.Data;
using Microsoft.Data.SqlClient;

namespace AmbulanceRush.Helpers;

// Runs quietly in the background. Every minute it looks for Pending requests that the hospital
// did not answer in time, closes them (status NoResponse) and sends the patient an email.
public class RequestTimeoutService : BackgroundService
{
    private readonly Db _db;
    private readonly IConfiguration _config;
    private readonly ILogger<RequestTimeoutService> _log;

    public RequestTimeoutService(Db db, IConfiguration config, ILogger<RequestTimeoutService> log)
    { _db = db; _config = config; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        await Task.Delay(TimeSpan.FromSeconds(20), stop);   // let the app start first
        while (!stop.IsCancellationRequested)
        {
            try { CloseOldRequests(); }
            catch (Exception ex) { _log.LogError(ex, "No-response check failed"); }
            await Task.Delay(TimeSpan.FromMinutes(1), stop);
        }
    }

    private void CloseOldRequests()
    {
        // default 10 minutes; for a quick demo set Requests:NoResponseMinutes to 1 (user-secrets)
        int minutes = Math.Max(1, _config.GetValue("Requests:NoResponseMinutes", 10));

        var old = _db.Query(
            @"SELECT r.RequestId, u.Email, u.FullName, h.Name
              FROM EmergencyRequests r
              JOIN Users u     ON u.UserId = r.UserId
              JOIN Hospitals h ON h.HospitalId = r.HospitalId
              WHERE r.Status = 'Pending' AND r.RequestedAt < DATEADD(MINUTE, -@m, SYSDATETIME())",
            rd => (Id: rd.GetInt32(0), Email: rd.GetString(1), Name: rd.GetString(2), Hospital: rd.GetString(3)),
            new SqlParameter("@m", minutes));

        foreach (var r in old)
        {
            // "AND Status = 'Pending'" makes sure the staff did not accept it a second ago
            var changed = Convert.ToInt32(_db.Scalar(
                @"UPDATE EmergencyRequests SET Status = 'NoResponse' WHERE RequestId = @r AND Status = 'Pending';
                  SELECT @@ROWCOUNT;",
                new SqlParameter("@r", r.Id)));
            if (changed != 1) continue;

            // note it in the log and free a bed if one was held for this request
            _db.Execute(
                @"INSERT INTO StatusLog (RequestId, ChangedBy, Status) VALUES (@r, NULL, 'NoResponse');
                  UPDATE Beds SET Status = 'Available'
                   WHERE BedId IN (SELECT BedId FROM BedReservations WHERE RequestId = @r AND Status = 'Reserved');
                  UPDATE BedReservations SET Status = 'Released' WHERE RequestId = @r AND Status = 'Reserved';",
                new SqlParameter("@r", r.Id));

            _log.LogInformation("Request {RequestId} closed: no response from {Hospital}", r.Id, r.Hospital);
            EmailSender.NoResponse(_config, r.Email, r.Name, r.Hospital, minutes);
        }
    }
}
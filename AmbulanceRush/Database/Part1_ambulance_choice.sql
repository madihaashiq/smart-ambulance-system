/* ---------------------------------------------------------------------
   Part 1: "no ambulance free" -> the patient decides (wait / come on his own)
   + demo ambulances and drivers (most hospitals have ambulances, some have none).
   Safe to run more than once. Run with:  sqlcmd -S localhost -E -C -I -d AmbulanceRushDB -i Database\Part1_ambulance_choice.sql
   --------------------------------------------------------------------- */

-- 1) the patient's answer: NULL = never asked, Asked, Wait, Own
IF COL_LENGTH('dbo.EmergencyRequests', 'AmbulanceChoice') IS NULL
    ALTER TABLE dbo.EmergencyRequests ADD AmbulanceChoice VARCHAR(10) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_Requests_AmbChoice')
    ALTER TABLE dbo.EmergencyRequests
        ADD CONSTRAINT CK_Requests_AmbChoice CHECK (AmbulanceChoice IS NULL OR AmbulanceChoice IN ('Asked','Wait','Own'));
GO

-- 2) staff admits a patient who came to the hospital on his own (no ambulance trip)
CREATE OR ALTER PROCEDURE dbo.sp_AdmitOwn
    @RequestId  INT,
    @HospitalId INT,
    @UserId     INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRANSACTION;

    DECLARE @Status VARCHAR(20), @Choice VARCHAR(10);
    SELECT @Status = Status, @Choice = AmbulanceChoice
    FROM EmergencyRequests WITH (UPDLOCK, HOLDLOCK)
    WHERE RequestId = @RequestId AND HospitalId = @HospitalId;

    IF @Status IS NULL THROW 50001, 'Request not found for this hospital.', 1;
    IF @Status <> 'Accepted' OR ISNULL(@Choice, '') <> 'Own'
        THROW 50004, 'This patient did not say that he is coming on his own.', 1;

    UPDATE EmergencyRequests SET Status = 'Admitted' WHERE RequestId = @RequestId;
    UPDATE BedReservations SET Status = 'Occupied' WHERE RequestId = @RequestId AND Status = 'Reserved';
    UPDATE Beds SET Status = 'Occupied'
    WHERE BedId IN (SELECT BedId FROM BedReservations WHERE RequestId = @RequestId AND Status = 'Occupied');
    INSERT INTO StatusLog (RequestId, ChangedBy, Status) VALUES (@RequestId, @UserId, 'Admitted');

    COMMIT TRANSACTION;
END
GO

-- 3) DEMO DATA: ambulances + drivers
SET NOCOUNT ON;

-- an ambulance that is not on a running trip must be Free
UPDATE a SET Status = 'Free'
FROM Ambulances a
WHERE a.Status <> 'Free'
  AND NOT EXISTS (SELECT 1 FROM Trips t WHERE t.AmbulanceId = a.AmbulanceId
                  AND t.Status IN ('Dispatched','AtPatient','ToHospital'));

-- Every hospital gets 2 ambulances, each with a driver, EXCEPT:
--   * "Demo Hospital D" and
--   * every 5th hospital (HospitalId divisible by 5)
-- Those have no ambulance, so you can show the "no ambulance" flow in the demo.
DECLARE @h INT, @n INT, @i INT, @amb INT, @uid INT, @mail NVARCHAR(150);

DECLARE hosp CURSOR LOCAL FAST_FORWARD FOR
    SELECT HospitalId FROM Hospitals WHERE HospitalId % 5 <> 0 AND Name <> 'Demo Hospital D';
OPEN hosp;
FETCH NEXT FROM hosp INTO @h;
WHILE @@FETCH_STATUS = 0
BEGIN
    SELECT @n = COUNT(*) FROM Ambulances WHERE HospitalId = @h;
    SET @i = @n;
    WHILE @i < 2
    BEGIN
        SET @i = @i + 1;
        INSERT INTO Ambulances (HospitalId, PlateNo, Status)
        VALUES (@h, 'AR-' + CAST(@h AS VARCHAR(10)) + '-' + CAST(@i AS VARCHAR(2)), 'Free');
    END

    -- a demo driver for every ambulance that has none (these accounts cannot log in)
    DECLARE amb CURSOR LOCAL FAST_FORWARD FOR
        SELECT a.AmbulanceId FROM Ambulances a
        WHERE a.HospitalId = @h AND NOT EXISTS (SELECT 1 FROM Drivers d WHERE d.AmbulanceId = a.AmbulanceId);
    OPEN amb;
    FETCH NEXT FROM amb INTO @amb;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @mail = 'driver' + CAST(@amb AS VARCHAR(10)) + '@demo.local';
        IF NOT EXISTS (SELECT 1 FROM Users WHERE Email = @mail)
            INSERT INTO Users (FullName, Email, PasswordHash, Phone, Role, IsVerified)
            VALUES ('Demo Driver ' + CAST(@amb AS VARCHAR(10)), @mail, 'DEMO_NO_LOGIN', NULL, 'Driver', 1);
        SELECT @uid = UserId FROM Users WHERE Email = @mail;
        IF NOT EXISTS (SELECT 1 FROM Drivers WHERE UserId = @uid)
            INSERT INTO Drivers (UserId, HospitalId, AmbulanceId) VALUES (@uid, @h, @amb);
        FETCH NEXT FROM amb INTO @amb;
    END
    CLOSE amb;
    DEALLOCATE amb;

    FETCH NEXT FROM hosp INTO @h;
END
CLOSE hosp;
DEALLOCATE hosp;
GO

-- quick check: hospitals and how many free ambulances (with a driver) each has
SELECT h.Name, COUNT(d.DriverId) AS FreeAmbulancesWithDriver
FROM Hospitals h
LEFT JOIN Ambulances a ON a.HospitalId = h.HospitalId AND a.Status = 'Free'
LEFT JOIN Drivers d    ON d.AmbulanceId = a.AmbulanceId
GROUP BY h.Name
ORDER BY FreeAmbulancesWithDriver, h.Name;
GO
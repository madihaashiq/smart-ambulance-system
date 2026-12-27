/* ---------------------------------------------------------------------
   Stored procedures for the Hospital Staff page and the Driver page
   (Part 2 bed reservation + Part 3 ambulance and trip status)
   Every procedure runs in ONE transaction: all steps happen or none do.
   Errors 50001-50009 are our own messages; the web page shows them to the user.
   --------------------------------------------------------------------- */

-- 1) Hospital ACCEPTS a pending request: reserve one free bed
CREATE OR ALTER PROCEDURE dbo.sp_ReserveBed
    @RequestId  INT,
    @HospitalId INT,
    @UserId     INT = NULL        -- the staff member (for the status log)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;            -- any error rolls the whole transaction back
    BEGIN TRANSACTION;

    DECLARE @Status VARCHAR(20);
    SELECT @Status = Status
    FROM EmergencyRequests WITH (UPDLOCK, HOLDLOCK)     -- lock this request row
    WHERE RequestId = @RequestId AND HospitalId = @HospitalId;

    IF @Status IS NULL      THROW 50001, 'Request not found for this hospital.', 1;
    IF @Status <> 'Pending' THROW 50002, 'This request is not pending any more.', 1;

    -- the patient's Reserve button already holds a bed for this request: reuse it
    DECLARE @BedId INT;
    SELECT @BedId = BedId FROM BedReservations WHERE RequestId = @RequestId AND Status = 'Reserved';

    IF @BedId IS NULL
    BEGIN
        -- no bed yet: take ONE available bed; READPAST skips a bed another staff member is taking now
        SELECT TOP 1 @BedId = BedId
        FROM Beds WITH (UPDLOCK, READPAST)
        WHERE HospitalId = @HospitalId AND Status = 'Available'
        ORDER BY CASE BedType WHEN 'Emergency' THEN 0 WHEN 'General' THEN 1 ELSE 2 END, BedNumber;

        IF @BedId IS NULL THROW 50003, 'No free bed in this hospital. Reject the request instead.', 1;

        UPDATE Beds SET Status = 'Reserved' WHERE BedId = @BedId;
        INSERT INTO BedReservations (RequestId, BedId, Status) VALUES (@RequestId, @BedId, 'Reserved');
    END

    UPDATE EmergencyRequests SET Status = 'Accepted' WHERE RequestId = @RequestId;
    INSERT INTO StatusLog (RequestId, ChangedBy, Status) VALUES (@RequestId, @UserId, 'Accepted');

    COMMIT TRANSACTION;
    SELECT BedNumber FROM Beds WHERE BedId = @BedId;     -- tell the page which bed
END
GO

-- 2) Hospital REJECTS a pending request
CREATE OR ALTER PROCEDURE dbo.sp_RejectRequest
    @RequestId  INT,
    @HospitalId INT,
    @UserId     INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRANSACTION;

    DECLARE @Status VARCHAR(20);
    SELECT @Status = Status FROM EmergencyRequests WITH (UPDLOCK, HOLDLOCK)
    WHERE RequestId = @RequestId AND HospitalId = @HospitalId;

    IF @Status IS NULL      THROW 50001, 'Request not found for this hospital.', 1;
    IF @Status <> 'Pending' THROW 50002, 'This request is not pending any more.', 1;

    UPDATE EmergencyRequests SET Status = 'Rejected' WHERE RequestId = @RequestId;
    INSERT INTO StatusLog (RequestId, ChangedBy, Status) VALUES (@RequestId, @UserId, 'Rejected');
    COMMIT TRANSACTION;
END
GO

-- 3) Hospital SENDS an ambulance for an accepted request
CREATE OR ALTER PROCEDURE dbo.sp_AssignAmbulance
    @RequestId  INT,
    @HospitalId INT,
    @UserId     INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRANSACTION;

    DECLARE @Status VARCHAR(20);
    SELECT @Status = Status FROM EmergencyRequests WITH (UPDLOCK, HOLDLOCK)
    WHERE RequestId = @RequestId AND HospitalId = @HospitalId;

    IF @Status IS NULL       THROW 50001, 'Request not found for this hospital.', 1;
    IF @Status <> 'Accepted' THROW 50004, 'Accept the request (reserve a bed) before sending an ambulance.', 1;
    IF EXISTS (SELECT 1 FROM Trips WHERE RequestId = @RequestId)
        THROW 50005, 'An ambulance was already sent for this request.', 1;

    -- a Free ambulance of this hospital that has a driver
    DECLARE @AmbulanceId INT, @DriverId INT;
    SELECT TOP 1 @AmbulanceId = a.AmbulanceId, @DriverId = d.DriverId
    FROM Ambulances a WITH (UPDLOCK, READPAST)
    JOIN Drivers d ON d.AmbulanceId = a.AmbulanceId
    WHERE a.HospitalId = @HospitalId AND a.Status = 'Free'
    ORDER BY a.AmbulanceId;

    IF @AmbulanceId IS NULL THROW 50006, 'No free ambulance with a driver right now.', 1;

    INSERT INTO Trips (RequestId, AmbulanceId, DriverId, Status) VALUES (@RequestId, @AmbulanceId, @DriverId, 'Dispatched');
    UPDATE Ambulances SET Status = 'Dispatched' WHERE AmbulanceId = @AmbulanceId;
    UPDATE EmergencyRequests SET Status = 'AmbulanceOnTheWay' WHERE RequestId = @RequestId;
    INSERT INTO StatusLog (RequestId, ChangedBy, Status) VALUES (@RequestId, @UserId, 'AmbulanceOnTheWay');

    COMMIT TRANSACTION;
    SELECT PlateNo FROM Ambulances WHERE AmbulanceId = @AmbulanceId;
END
GO

-- 4) DRIVER moves the trip to the next step:
--    Dispatched -> AtPatient -> ToHospital -> Completed (patient admitted)
CREATE OR ALTER PROCEDURE dbo.sp_UpdateTripStatus
    @TripId    INT,
    @DriverId  INT,
    @NewStatus VARCHAR(20)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRANSACTION;

    DECLARE @Current VARCHAR(20), @RequestId INT, @AmbulanceId INT;
    SELECT @Current = Status, @RequestId = RequestId, @AmbulanceId = AmbulanceId
    FROM Trips WITH (UPDLOCK, HOLDLOCK)
    WHERE TripId = @TripId AND DriverId = @DriverId;       -- a driver can only touch his own trip

    IF @Current IS NULL THROW 50007, 'Trip not found for this driver.', 1;

    -- only the next step is allowed
    IF NOT ( (@Current = 'Dispatched' AND @NewStatus = 'AtPatient')
          OR (@Current = 'AtPatient'  AND @NewStatus = 'ToHospital')
          OR (@Current = 'ToHospital' AND @NewStatus = 'Completed') )
        THROW 50008, 'This status change is not allowed.', 1;

    DECLARE @DriverUserId INT = (SELECT UserId FROM Drivers WHERE DriverId = @DriverId);

    UPDATE Trips SET Status = @NewStatus,
                     EndTime = CASE WHEN @NewStatus = 'Completed' THEN SYSDATETIME() ELSE NULL END
    WHERE TripId = @TripId;

    IF @NewStatus = 'Completed'
    BEGIN
        UPDATE Ambulances SET Status = 'Free' WHERE AmbulanceId = @AmbulanceId;
        UPDATE EmergencyRequests SET Status = 'Admitted' WHERE RequestId = @RequestId;
        UPDATE BedReservations SET Status = 'Occupied' WHERE RequestId = @RequestId AND Status = 'Reserved';
        UPDATE Beds SET Status = 'Occupied'
        WHERE BedId IN (SELECT BedId FROM BedReservations WHERE RequestId = @RequestId AND Status = 'Occupied');
        INSERT INTO StatusLog (RequestId, ChangedBy, Status) VALUES (@RequestId, @DriverUserId, 'Admitted');
    END
    ELSE
    BEGIN
        UPDATE Ambulances SET Status = @NewStatus WHERE AmbulanceId = @AmbulanceId;   -- AtPatient / ToHospital
        INSERT INTO StatusLog (RequestId, ChangedBy, Status) VALUES (@RequestId, @DriverUserId, @NewStatus);
    END

    COMMIT TRANSACTION;
END
GO

-- 5) Hospital DISCHARGES an admitted patient: the bed becomes Available again
CREATE OR ALTER PROCEDURE dbo.sp_ReleaseBed
    @RequestId  INT,
    @HospitalId INT,
    @UserId     INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRANSACTION;

    DECLARE @BedId INT;
    SELECT @BedId = br.BedId
    FROM BedReservations br WITH (UPDLOCK, HOLDLOCK)
    JOIN EmergencyRequests r ON r.RequestId = br.RequestId
    WHERE br.RequestId = @RequestId AND r.HospitalId = @HospitalId AND br.Status = 'Occupied';

    IF @BedId IS NULL THROW 50009, 'No admitted patient found for this request.', 1;

    UPDATE BedReservations SET Status = 'Released', ReleasedAt = SYSDATETIME() WHERE RequestId = @RequestId;
    UPDATE Beds SET Status = 'Available' WHERE BedId = @BedId;
    INSERT INTO StatusLog (RequestId, ChangedBy, Status) VALUES (@RequestId, @UserId, 'Discharged');
    COMMIT TRANSACTION;
END
GO

-- 6) Hospital confirms: the patient ARRIVED. Trip completed, ambulance free again, patient admitted.
CREATE OR ALTER PROCEDURE dbo.sp_AdmitPatient
    @RequestId  INT,
    @HospitalId INT,
    @UserId     INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRANSACTION;

    DECLARE @TripId INT, @AmbulanceId INT;
    SELECT @TripId = t.TripId, @AmbulanceId = t.AmbulanceId
    FROM Trips t WITH (UPDLOCK, HOLDLOCK)
    JOIN EmergencyRequests r ON r.RequestId = t.RequestId
    WHERE t.RequestId = @RequestId AND r.HospitalId = @HospitalId
      AND r.Status = 'AmbulanceOnTheWay' AND t.Status <> 'Completed';

    IF @TripId IS NULL THROW 50009, 'No ambulance trip is on the way for this request.', 1;

    UPDATE Trips SET Status = 'Completed', EndTime = SYSDATETIME() WHERE TripId = @TripId;
    UPDATE Ambulances SET Status = 'Free' WHERE AmbulanceId = @AmbulanceId;
    UPDATE EmergencyRequests SET Status = 'Admitted' WHERE RequestId = @RequestId;
    UPDATE BedReservations SET Status = 'Occupied' WHERE RequestId = @RequestId AND Status = 'Reserved';
    UPDATE Beds SET Status = 'Occupied'
    WHERE BedId IN (SELECT BedId FROM BedReservations WHERE RequestId = @RequestId AND Status = 'Occupied');
    INSERT INTO StatusLog (RequestId, ChangedBy, Status) VALUES (@RequestId, @UserId, 'Admitted');

    COMMIT TRANSACTION;
END
GO
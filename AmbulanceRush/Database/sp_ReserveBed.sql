USE AmbulanceRushDB;
GO

CREATE OR ALTER PROCEDURE sp_ReserveBed
    @RequestId   INT,
    @StaffUserId INT,
    @BedType     VARCHAR(20) = NULL   -- optional: 'General', 'ICU', 'Emergency'
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        DECLARE @HospitalId INT, @ReqStatus VARCHAR(20);

        SELECT @HospitalId = HospitalId, @ReqStatus = Status
        FROM EmergencyRequests WITH (UPDLOCK)
        WHERE RequestId = @RequestId;

        IF @HospitalId IS NULL
            THROW 50001, 'Request not found.', 1;
        IF @ReqStatus <> 'Pending'
            THROW 50002, 'Only a pending request can be accepted.', 1;

        DECLARE @BedId INT;

        SELECT TOP (1) @BedId = BedId
        FROM Beds WITH (UPDLOCK, ROWLOCK, READPAST)
        WHERE HospitalId = @HospitalId
          AND Status = 'Available'
          AND (@BedType IS NULL OR BedType = @BedType)
        ORDER BY BedId;

        IF @BedId IS NULL
            THROW 50003, 'No bed available at this hospital.', 1;

        UPDATE Beds SET Status = 'Reserved' WHERE BedId = @BedId;

        INSERT INTO BedReservations (RequestId, BedId, Status)
        VALUES (@RequestId, @BedId, 'Reserved');

        UPDATE EmergencyRequests SET Status = 'Accepted' WHERE RequestId = @RequestId;

        INSERT INTO StatusLog (RequestId, ChangedBy, Status)
        VALUES (@RequestId, @StaffUserId, 'Accepted');

        COMMIT TRANSACTION;

        SELECT @BedId AS ReservedBedId;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
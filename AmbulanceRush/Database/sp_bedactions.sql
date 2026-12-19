USE AmbulanceRushDB;
GO

CREATE OR ALTER PROCEDURE sp_RejectRequest
    @RequestId   INT,
    @StaffUserId INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;

        UPDATE EmergencyRequests SET Status = 'Rejected'
        WHERE RequestId = @RequestId AND Status = 'Pending';

        IF @@ROWCOUNT = 0
            THROW 50004, 'Only a pending request can be rejected.', 1;

        INSERT INTO StatusLog (RequestId, ChangedBy, Status)
        VALUES (@RequestId, @StaffUserId, 'Rejected');

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE sp_ReleaseBed
    @RequestId INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;

        DECLARE @BedId INT;

        SELECT @BedId = BedId
        FROM BedReservations WITH (UPDLOCK)
        WHERE RequestId = @RequestId AND Status <> 'Released';

        -- No active reservation (for example, cancelled before acceptance): nothing to do
        IF @BedId IS NOT NULL
        BEGIN
            UPDATE BedReservations
            SET Status = 'Released', ReleasedAt = SYSDATETIME()
            WHERE RequestId = @RequestId AND Status <> 'Released';

            UPDATE Beds SET Status = 'Available' WHERE BedId = @BedId;
        END

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE sp_OccupyBed
    @RequestId INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;

        DECLARE @BedId INT;

        SELECT @BedId = BedId
        FROM BedReservations WITH (UPDLOCK)
        WHERE RequestId = @RequestId AND Status = 'Reserved';

        IF @BedId IS NULL
            THROW 50005, 'No reserved bed found for this request.', 1;

        UPDATE BedReservations SET Status = 'Occupied' WHERE RequestId = @RequestId;
        UPDATE Beds SET Status = 'Occupied' WHERE BedId = @BedId;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
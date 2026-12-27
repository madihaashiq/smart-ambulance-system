USE AmbulanceRushDB;
GO

IF COL_LENGTH('dbo.EmergencyRequests', 'PatientCondition') IS NULL
    ALTER TABLE dbo.EmergencyRequests ADD PatientCondition TINYINT NOT NULL
        CONSTRAINT DF_Requests_Condition DEFAULT 3;
GO

IF OBJECT_ID('dbo.EmergencyProfiles') IS NULL
CREATE TABLE dbo.EmergencyProfiles (
    UserId       INT NOT NULL CONSTRAINT PK_EmergencyProfiles PRIMARY KEY
                 CONSTRAINT FK_EmergencyProfiles_Users REFERENCES dbo.Users(UserId),
    BloodGroup   VARCHAR(5)     NULL,
    Allergies    NVARCHAR(200)  NULL,
    ContactName  NVARCHAR(100)  NULL,
    ContactPhone VARCHAR(20)    NULL,
    UpdatedAt    DATETIME2      NOT NULL CONSTRAINT DF_EmergencyProfiles_Upd DEFAULT SYSDATETIME()
);
GO

IF OBJECT_ID('dbo.BookingAudit') IS NULL
CREATE TABLE dbo.BookingAudit (
    AuditId   INT IDENTITY(1,1) CONSTRAINT PK_BookingAudit PRIMARY KEY,
    RequestId INT         NOT NULL,
    OldStatus VARCHAR(20) NULL,
    NewStatus VARCHAR(20) NOT NULL,
    ChangedAt DATETIME2   NOT NULL CONSTRAINT DF_BookingAudit_At DEFAULT SYSDATETIME()
);
GO

CREATE OR ALTER TRIGGER dbo.trg_Requests_Audit ON dbo.EmergencyRequests
AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF NOT UPDATE(Status) RETURN;
    INSERT INTO dbo.BookingAudit (RequestId, OldStatus, NewStatus)
    SELECT i.RequestId, d.Status, i.Status
    FROM inserted i JOIN deleted d ON d.RequestId = i.RequestId
    WHERE i.Status <> d.Status;
END
GO

CREATE OR ALTER TRIGGER dbo.trg_Trips_FreeAmbulance ON dbo.Trips
AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF NOT UPDATE(Status) RETURN;
    UPDATE a SET Status = 'Free'
    FROM dbo.Ambulances a
    JOIN inserted i ON i.AmbulanceId = a.AmbulanceId
    WHERE i.Status IN ('Completed', 'Cancelled');
END
GO

CREATE OR ALTER PROCEDURE dbo.sp_BookAmbulance
    @UserId     INT,
    @HospitalId INT,
    @AreaId     INT,
    @TypeName   NVARCHAR(50),
    @Phone      VARCHAR(20),
    @Landmark   NVARCHAR(250) = NULL,
    @Condition  TINYINT = 3,
    @Waiting    BIT = 0
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TypeId INT = (SELECT TypeId FROM dbo.EmergencyTypes WHERE TypeName = @TypeName);
    IF @TypeId IS NULL THROW 50010, 'Unknown emergency type.', 1;
    IF @Condition NOT IN (1,2,3) SET @Condition = 3;

    BEGIN TRANSACTION;

    DECLARE @Bed TABLE (BedId INT);
    IF @Waiting = 0
    BEGIN
        UPDATE TOP (1) dbo.Beds SET Status = 'Reserved'
        OUTPUT INSERTED.BedId INTO @Bed
        WHERE HospitalId = @HospitalId AND Status = 'Available';

        IF NOT EXISTS (SELECT 1 FROM @Bed)
        BEGIN
            ROLLBACK TRANSACTION;
            THROW 50011, 'No free bed in this hospital.', 1;
        END
    END

    INSERT INTO dbo.EmergencyRequests (UserId, HospitalId, AreaId, TypeId, ContactPhone, Landmark, PatientCondition)
    VALUES (@UserId, @HospitalId, @AreaId, @TypeId, @Phone, @Landmark, @Condition);
    DECLARE @RequestId INT = SCOPE_IDENTITY();

    INSERT INTO dbo.BedReservations (RequestId, BedId)
    SELECT @RequestId, BedId FROM @Bed;

    INSERT INTO dbo.StatusLog (RequestId, ChangedBy, Status) VALUES (@RequestId, @UserId, 'Pending');

    COMMIT TRANSACTION;
    SELECT @RequestId AS RequestId;
END

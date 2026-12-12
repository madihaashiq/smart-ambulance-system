/* =====================================================================
   AMBULANCE RUSH (website version) - SQL Server database script
   Demo project for Lahore. ALL hospitals, users and numbers are fictional.
   Area coordinates are approximate and for demo use only.

   Run in SSMS (SQL Server 2016 or newer).
   WARNING: Section 1 drops and recreates all tables, so use it only
   while developing. Do not run it on a database that holds data you need.
   ===================================================================== */

IF DB_ID(N'AmbulanceRushDB') IS NULL
    CREATE DATABASE AmbulanceRushDB;
GO
USE AmbulanceRushDB;
GO

/* ---------------------------------------------------------------------
   1. Drop old tables (children first)
   --------------------------------------------------------------------- */
DROP VIEW  IF EXISTS vw_KPI_BedOccupancy, vw_KPI_AvgResponseTime, vw_KPI_RequestsPerDay, vw_KPI_AmbulanceUtilization;
DROP TABLE IF EXISTS StatusLog;
DROP TABLE IF EXISTS Trips;
DROP TABLE IF EXISTS BedReservations;
DROP TABLE IF EXISTS EmergencyRequests;
DROP TABLE IF EXISTS Drivers;
DROP TABLE IF EXISTS Ambulances;
DROP TABLE IF EXISTS Beds;
DROP TABLE IF EXISTS HospitalStaff;
DROP TABLE IF EXISTS Hospitals;
DROP TABLE IF EXISTS Roads;
DROP TABLE IF EXISTS Areas;
DROP TABLE IF EXISTS EmergencyTypes;
DROP TABLE IF EXISTS OtpCodes;
DROP TABLE IF EXISTS Users;
GO

/* ---------------------------------------------------------------------
   2. Tables
   --------------------------------------------------------------------- */

-- Part 1: Accounts and Emergency Request
CREATE TABLE Users (
    UserId        INT IDENTITY(1,1) CONSTRAINT PK_Users PRIMARY KEY,
    FullName      NVARCHAR(100) NOT NULL,
    Email         NVARCHAR(150) NOT NULL CONSTRAINT UQ_Users_Email UNIQUE,
    PasswordHash  NVARCHAR(255) NOT NULL,          -- store a hash, never the password
    Phone         VARCHAR(20)   NULL,
    Role          VARCHAR(20)   NOT NULL
                  CONSTRAINT CK_Users_Role CHECK (Role IN ('Patient','HospitalStaff','Driver','Admin')),
    IsVerified    BIT           NOT NULL CONSTRAINT DF_Users_IsVerified DEFAULT 0,
    CreatedAt     DATETIME2     NOT NULL CONSTRAINT DF_Users_CreatedAt DEFAULT SYSDATETIME()
);

CREATE TABLE OtpCodes (
    OtpId      INT IDENTITY(1,1) CONSTRAINT PK_OtpCodes PRIMARY KEY,
    UserId     INT        NOT NULL
               CONSTRAINT FK_OtpCodes_Users REFERENCES Users(UserId) ON DELETE CASCADE,
    Code       CHAR(6)    NOT NULL CONSTRAINT CK_OtpCodes_Code CHECK (Code NOT LIKE '%[^0-9]%'),
    ExpiresAt  DATETIME2  NOT NULL,                -- app sets: now + 5 minutes
    IsUsed     BIT        NOT NULL CONSTRAINT DF_OtpCodes_IsUsed DEFAULT 0
);

CREATE TABLE EmergencyTypes (
    TypeId    INT IDENTITY(1,1) CONSTRAINT PK_EmergencyTypes PRIMARY KEY,
    TypeName  NVARCHAR(50) NOT NULL CONSTRAINT UQ_EmergencyTypes_Name UNIQUE,
    Priority  INT NOT NULL,                         -- 1 = most urgent
    CONSTRAINT UQ_EmergencyTypes_Priority UNIQUE (Priority),
    CONSTRAINT CK_EmergencyTypes_Priority CHECK (Priority >= 1)
);

-- Part 4: Hospital Search, Map and Admin
CREATE TABLE Areas (
    AreaId     INT IDENTITY(1,1) CONSTRAINT PK_Areas PRIMARY KEY,
    AreaName   NVARCHAR(100) NOT NULL CONSTRAINT UQ_Areas_Name UNIQUE,
    Latitude   DECIMAL(9,6)  NOT NULL CONSTRAINT CK_Areas_Lat CHECK (Latitude BETWEEN -90 AND 90),
    Longitude  DECIMAL(9,6)  NOT NULL CONSTRAINT CK_Areas_Lon CHECK (Longitude BETWEEN -180 AND 180)
);

-- One row per road between two areas. The app treats a road as two-way.
CREATE TABLE Roads (
    RoadId         INT IDENTITY(1,1) CONSTRAINT PK_Roads PRIMARY KEY,
    FromAreaId     INT NOT NULL CONSTRAINT FK_Roads_From REFERENCES Areas(AreaId),
    ToAreaId       INT NOT NULL CONSTRAINT FK_Roads_To   REFERENCES Areas(AreaId),
    TravelMinutes  INT NOT NULL CONSTRAINT CK_Roads_Minutes CHECK (TravelMinutes > 0),
    CONSTRAINT UQ_Roads_Pair UNIQUE (FromAreaId, ToAreaId),
    CONSTRAINT CK_Roads_Different CHECK (FromAreaId <> ToAreaId)
);

CREATE TABLE Hospitals (
    HospitalId    INT IDENTITY(1,1) CONSTRAINT PK_Hospitals PRIMARY KEY,
    Name          NVARCHAR(150) NOT NULL CONSTRAINT UQ_Hospitals_Name UNIQUE,
    AreaId        INT NOT NULL CONSTRAINT FK_Hospitals_Areas REFERENCES Areas(AreaId),
    Address       NVARCHAR(250) NULL,
    Phone         VARCHAR(20)   NULL,
    Latitude      DECIMAL(9,6)  NOT NULL,
    Longitude     DECIMAL(9,6)  NOT NULL,
    HasAmbulance  BIT NOT NULL CONSTRAINT DF_Hospitals_HasAmb DEFAULT 1
);

-- Part 2: Hospital and Bed Reservation
CREATE TABLE HospitalStaff (
    StaffId      INT IDENTITY(1,1) CONSTRAINT PK_HospitalStaff PRIMARY KEY,
    UserId       INT NOT NULL,
    HospitalId   INT NOT NULL,
    CONSTRAINT UQ_HospitalStaff_User      UNIQUE (UserId),            -- one staff row per user
    CONSTRAINT FK_HospitalStaff_Users     FOREIGN KEY (UserId)     REFERENCES Users(UserId),
    CONSTRAINT FK_HospitalStaff_Hospitals FOREIGN KEY (HospitalId) REFERENCES Hospitals(HospitalId)
);

CREATE TABLE Beds (
    BedId       INT IDENTITY(1,1) CONSTRAINT PK_Beds PRIMARY KEY,
    HospitalId  INT NOT NULL CONSTRAINT FK_Beds_Hospitals REFERENCES Hospitals(HospitalId),
    BedNumber   VARCHAR(20) NOT NULL,
    BedType     VARCHAR(20) NOT NULL CONSTRAINT DF_Beds_Type   DEFAULT 'General',
    Status      VARCHAR(20) NOT NULL CONSTRAINT DF_Beds_Status DEFAULT 'Available',
    CONSTRAINT CK_Beds_Type   CHECK (BedType IN ('General','ICU','Emergency')),
    CONSTRAINT CK_Beds_Status CHECK (Status  IN ('Available','Reserved','Occupied')),
    CONSTRAINT UQ_Beds_Number UNIQUE (HospitalId, BedNumber)
);

-- Part 3: Ambulance, Driver and Live Status
CREATE TABLE Ambulances (
    AmbulanceId  INT IDENTITY(1,1) CONSTRAINT PK_Ambulances PRIMARY KEY,
    HospitalId   INT NOT NULL CONSTRAINT FK_Ambulances_Hospitals REFERENCES Hospitals(HospitalId),
    PlateNo      VARCHAR(20) NOT NULL CONSTRAINT UQ_Ambulances_Plate UNIQUE,
    Status       VARCHAR(20) NOT NULL CONSTRAINT DF_Ambulances_Status DEFAULT 'Free',
    CONSTRAINT CK_Ambulances_Status
        CHECK (Status IN ('Free','Dispatched','AtPatient','ToHospital','Returning'))
);

CREATE TABLE Drivers (
    DriverId     INT IDENTITY(1,1) CONSTRAINT PK_Drivers PRIMARY KEY,
    UserId       INT NOT NULL,
    HospitalId   INT NOT NULL,
    AmbulanceId  INT NULL,
    CONSTRAINT UQ_Drivers_User       UNIQUE (UserId),                 -- one driver row per user
    CONSTRAINT FK_Drivers_Users      FOREIGN KEY (UserId)      REFERENCES Users(UserId),
    CONSTRAINT FK_Drivers_Hospitals  FOREIGN KEY (HospitalId)  REFERENCES Hospitals(HospitalId),
    CONSTRAINT FK_Drivers_Ambulances FOREIGN KEY (AmbulanceId) REFERENCES Ambulances(AmbulanceId)
);

-- The centre of the system
CREATE TABLE EmergencyRequests (
    RequestId     INT IDENTITY(1,1) CONSTRAINT PK_EmergencyRequests PRIMARY KEY,
    UserId        INT NOT NULL CONSTRAINT FK_Requests_Users     REFERENCES Users(UserId),
    HospitalId    INT NOT NULL CONSTRAINT FK_Requests_Hospitals REFERENCES Hospitals(HospitalId),
    AreaId        INT NOT NULL CONSTRAINT FK_Requests_Areas     REFERENCES Areas(AreaId),
    TypeId        INT NOT NULL CONSTRAINT FK_Requests_Types     REFERENCES EmergencyTypes(TypeId),
    ContactPhone  VARCHAR(20)   NOT NULL,
    Landmark      NVARCHAR(250) NULL,
    Status        VARCHAR(20)   NOT NULL CONSTRAINT DF_Requests_Status DEFAULT 'Pending',
    RequestedAt   DATETIME2     NOT NULL CONSTRAINT DF_Requests_At DEFAULT SYSDATETIME(),
    CONSTRAINT CK_Requests_Status CHECK (Status IN
        ('Pending','Accepted','Rejected','AmbulanceOnTheWay','Admitted','Cancelled','NoResponse'))
);

CREATE TABLE BedReservations (
    ReservationId  INT IDENTITY(1,1) CONSTRAINT PK_BedReservations PRIMARY KEY,
    RequestId      INT NOT NULL,
    BedId          INT NOT NULL,
    Status         VARCHAR(20) NOT NULL CONSTRAINT DF_BedRes_Status DEFAULT 'Reserved',
    ReservedAt     DATETIME2 NOT NULL CONSTRAINT DF_BedRes_At DEFAULT SYSDATETIME(),
    ReleasedAt     DATETIME2 NULL,
    CONSTRAINT UQ_BedRes_Request  UNIQUE (RequestId),                  -- max one per request
    CONSTRAINT FK_BedRes_Requests FOREIGN KEY (RequestId) REFERENCES EmergencyRequests(RequestId),
    CONSTRAINT FK_BedRes_Beds     FOREIGN KEY (BedId)     REFERENCES Beds(BedId),
    CONSTRAINT CK_BedRes_Status   CHECK (Status IN ('Reserved','Occupied','Released'))
);

CREATE TABLE Trips (
    TripId       INT IDENTITY(1,1) CONSTRAINT PK_Trips PRIMARY KEY,
    RequestId    INT NOT NULL,
    AmbulanceId  INT NOT NULL,
    DriverId     INT NOT NULL,
    Status       VARCHAR(20) NOT NULL CONSTRAINT DF_Trips_Status DEFAULT 'Dispatched',
    StartTime    DATETIME2 NOT NULL CONSTRAINT DF_Trips_Start DEFAULT SYSDATETIME(),
    EndTime      DATETIME2 NULL,
    CONSTRAINT UQ_Trips_Request    UNIQUE (RequestId),                 -- max one per request
    CONSTRAINT FK_Trips_Requests   FOREIGN KEY (RequestId)   REFERENCES EmergencyRequests(RequestId),
    CONSTRAINT FK_Trips_Ambulances FOREIGN KEY (AmbulanceId) REFERENCES Ambulances(AmbulanceId),
    CONSTRAINT FK_Trips_Drivers    FOREIGN KEY (DriverId)    REFERENCES Drivers(DriverId),
    CONSTRAINT CK_Trips_Status CHECK (Status IN ('Dispatched','AtPatient','ToHospital','Completed','Cancelled')),
    CONSTRAINT CK_Trips_Times CHECK (EndTime IS NULL OR EndTime >= StartTime)
);

CREATE TABLE StatusLog (
    LogId      INT IDENTITY(1,1) CONSTRAINT PK_StatusLog PRIMARY KEY,
    RequestId  INT NOT NULL CONSTRAINT FK_StatusLog_Requests REFERENCES EmergencyRequests(RequestId),
    ChangedBy  INT NULL     CONSTRAINT FK_StatusLog_Users REFERENCES Users(UserId),   -- NULL = system
    Status     VARCHAR(20) NOT NULL,
    ChangedAt  DATETIME2   NOT NULL CONSTRAINT DF_StatusLog_At DEFAULT SYSDATETIME()
);
GO

/* ---------------------------------------------------------------------
   3. Indexes
   --------------------------------------------------------------------- */
-- A bed can have only ONE active (not Released) reservation at a time.
-- This stops two requests from taking the same last bed.
CREATE UNIQUE INDEX UX_BedReservations_ActiveBed
    ON BedReservations(BedId) WHERE Status <> 'Released';

CREATE INDEX IX_Requests_Hospital_Status ON EmergencyRequests(HospitalId, Status);
CREATE INDEX IX_Requests_User            ON EmergencyRequests(UserId);
CREATE INDEX IX_Requests_RequestedAt     ON EmergencyRequests(RequestedAt);
CREATE INDEX IX_StatusLog_Request        ON StatusLog(RequestId);
CREATE INDEX IX_Beds_Hospital_Status     ON Beds(HospitalId, Status);
CREATE INDEX IX_Ambulances_Hosp_Status   ON Ambulances(HospitalId, Status);
CREATE INDEX IX_Hospitals_Area           ON Hospitals(AreaId);
CREATE INDEX IX_OtpCodes_User            ON OtpCodes(UserId);
GO

/* ---------------------------------------------------------------------
   4. Demo data (fictional)
   Passwords: 'DEMO_HASH_REPLACE' is NOT a real hash. Create real logins
   through the website's sign-up, or write the hash your app produces.
   --------------------------------------------------------------------- */
SET NOCOUNT ON;

INSERT INTO EmergencyTypes (TypeName, Priority) VALUES
 ('Heart Attack', 1), ('Accident', 2), ('Fire Injury', 3);

INSERT INTO Areas (AreaName, Latitude, Longitude) VALUES
 ('Johar Town', 31.4697, 74.2728),
 ('Iqbal Town', 31.5090, 74.2880),
 ('Model Town', 31.4825, 74.3298),
 ('Gulberg',    31.5204, 74.3587),
 ('DHA Phase 5',31.4780, 74.4050);

DECLARE @Johar INT = (SELECT AreaId FROM Areas WHERE AreaName = 'Johar Town');
DECLARE @Iqbal INT = (SELECT AreaId FROM Areas WHERE AreaName = 'Iqbal Town');
DECLARE @Model INT = (SELECT AreaId FROM Areas WHERE AreaName = 'Model Town');
DECLARE @Gulb  INT = (SELECT AreaId FROM Areas WHERE AreaName = 'Gulberg');
DECLARE @Dha   INT = (SELECT AreaId FROM Areas WHERE AreaName = 'DHA Phase 5');

INSERT INTO Roads (FromAreaId, ToAreaId, TravelMinutes) VALUES
 (@Johar, @Iqbal,  5), (@Johar, @Model, 10), (@Iqbal, @Gulb, 8),
 (@Model, @Gulb,   6), (@Model, @Dha,    9), (@Gulb,  @Dha, 12);

INSERT INTO Hospitals (Name, AreaId, Address, Phone, Latitude, Longitude, HasAmbulance) VALUES
 ('Demo Hospital A', @Johar, 'Demo address A', '0300-0000001', 31.4710, 74.2750, 1),
 ('Demo Hospital B', @Johar, 'Demo address B', '0300-0000002', 31.4650, 74.2800, 1),
 ('Demo Hospital C', @Iqbal, 'Demo address C', '0300-0000003', 31.5100, 74.2900, 1),
 ('Demo Hospital D', @Gulb,  'Demo address D', '0300-0000004', 31.5220, 74.3600, 0);

DECLARE @HA INT = (SELECT HospitalId FROM Hospitals WHERE Name = 'Demo Hospital A');
DECLARE @HB INT = (SELECT HospitalId FROM Hospitals WHERE Name = 'Demo Hospital B');
DECLARE @HC INT = (SELECT HospitalId FROM Hospitals WHERE Name = 'Demo Hospital C');
DECLARE @HD INT = (SELECT HospitalId FROM Hospitals WHERE Name = 'Demo Hospital D');

INSERT INTO Users (FullName, Email, PasswordHash, Phone, Role, IsVerified) VALUES
 ('Demo Admin',      'admin@example.com',    'DEMO_HASH_REPLACE', '0300-1000000', 'Admin',         1),
 ('Demo Patient 1',  'patient1@example.com', 'DEMO_HASH_REPLACE', '0300-1000001', 'Patient',       1),
 ('Demo Patient 2',  'patient2@example.com', 'DEMO_HASH_REPLACE', '0300-1000002', 'Patient',       1),
 ('Staff Hospital A','staffa@example.com',   'DEMO_HASH_REPLACE', '0300-1000011', 'HospitalStaff', 1),
 ('Staff Hospital B','staffb@example.com',   'DEMO_HASH_REPLACE', '0300-1000012', 'HospitalStaff', 1),
 ('Staff Hospital C','staffc@example.com',   'DEMO_HASH_REPLACE', '0300-1000013', 'HospitalStaff', 1),
 ('Staff Hospital D','staffd@example.com',   'DEMO_HASH_REPLACE', '0300-1000014', 'HospitalStaff', 1),
 ('Driver 1',        'driver1@example.com',  'DEMO_HASH_REPLACE', '0300-1000021', 'Driver',        1),
 ('Driver 2',        'driver2@example.com',  'DEMO_HASH_REPLACE', '0300-1000022', 'Driver',        1),
 ('Driver 3',        'driver3@example.com',  'DEMO_HASH_REPLACE', '0300-1000023', 'Driver',        1),
 ('Driver 4',        'driver4@example.com',  'DEMO_HASH_REPLACE', '0300-1000024', 'Driver',        1);

DECLARE @P1 INT = (SELECT UserId FROM Users WHERE Email = 'patient1@example.com');
DECLARE @SA INT = (SELECT UserId FROM Users WHERE Email = 'staffa@example.com');
DECLARE @SB INT = (SELECT UserId FROM Users WHERE Email = 'staffb@example.com');
DECLARE @SC INT = (SELECT UserId FROM Users WHERE Email = 'staffc@example.com');
DECLARE @SD INT = (SELECT UserId FROM Users WHERE Email = 'staffd@example.com');
DECLARE @D1 INT = (SELECT UserId FROM Users WHERE Email = 'driver1@example.com');
DECLARE @D2 INT = (SELECT UserId FROM Users WHERE Email = 'driver2@example.com');
DECLARE @D3 INT = (SELECT UserId FROM Users WHERE Email = 'driver3@example.com');
DECLARE @D4 INT = (SELECT UserId FROM Users WHERE Email = 'driver4@example.com');

INSERT INTO HospitalStaff (UserId, HospitalId) VALUES (@SA,@HA),(@SB,@HB),(@SC,@HC),(@SD,@HD);

-- Hospital A: full (0 free beds). B: 3 free. C: 5 free. D: 2 free.
INSERT INTO Beds (HospitalId, BedNumber, BedType, Status) VALUES
 (@HA,'A-1','General','Occupied'), (@HA,'A-2','General','Occupied'), (@HA,'A-3','ICU','Occupied'),
 (@HB,'B-1','General','Occupied'), (@HB,'B-2','General','Available'),(@HB,'B-3','General','Available'),(@HB,'B-4','ICU','Available'),
 (@HC,'C-1','General','Available'),(@HC,'C-2','General','Available'),(@HC,'C-3','General','Available'),(@HC,'C-4','Emergency','Available'),(@HC,'C-5','ICU','Available'),
 (@HD,'D-1','General','Available'),(@HD,'D-2','ICU','Available');

-- Hospital D has no ambulance (HasAmbulance = 0)
INSERT INTO Ambulances (HospitalId, PlateNo, Status) VALUES
 (@HA,'DEMO-001','Free'), (@HB,'DEMO-002','Free'), (@HB,'DEMO-003','Free'), (@HC,'DEMO-004','Free');

DECLARE @AmbA  INT = (SELECT AmbulanceId FROM Ambulances WHERE PlateNo = 'DEMO-001');
DECLARE @AmbB1 INT = (SELECT AmbulanceId FROM Ambulances WHERE PlateNo = 'DEMO-002');
DECLARE @AmbB2 INT = (SELECT AmbulanceId FROM Ambulances WHERE PlateNo = 'DEMO-003');
DECLARE @AmbC  INT = (SELECT AmbulanceId FROM Ambulances WHERE PlateNo = 'DEMO-004');

INSERT INTO Drivers (UserId, HospitalId, AmbulanceId) VALUES
 (@D1,@HA,@AmbA), (@D2,@HB,@AmbB1), (@D3,@HB,@AmbB2), (@D4,@HC,@AmbC);

-- One finished sample request (Patient 1 -> Hospital B), so KPI views show data
DECLARE @TAcc INT = (SELECT TypeId FROM EmergencyTypes WHERE TypeName = 'Accident');
DECLARE @T0 DATETIME2 = DATEADD(HOUR, -3, SYSDATETIME());

INSERT INTO EmergencyRequests (UserId, HospitalId, AreaId, TypeId, ContactPhone, Landmark, Status, RequestedAt)
VALUES (@P1, @HB, @Johar, @TAcc, '0300-1000001', 'Near main market (sample)', 'Admitted', @T0);
DECLARE @Req1 INT = SCOPE_IDENTITY();

DECLARE @DrvB1 INT = (SELECT DriverId FROM Drivers WHERE UserId = @D2);
DECLARE @BedB1 INT = (SELECT BedId FROM Beds WHERE HospitalId = @HB AND BedNumber = 'B-1');

INSERT INTO BedReservations (RequestId, BedId, Status, ReservedAt)
VALUES (@Req1, @BedB1, 'Occupied', DATEADD(MINUTE, 2, @T0));

INSERT INTO Trips (RequestId, AmbulanceId, DriverId, Status, StartTime, EndTime)
VALUES (@Req1, @AmbB1, @DrvB1, 'Completed', DATEADD(MINUTE, 3, @T0), DATEADD(MINUTE, 25, @T0));

INSERT INTO StatusLog (RequestId, ChangedBy, Status, ChangedAt) VALUES
 (@Req1, @P1, 'Pending',           @T0),
 (@Req1, @SB, 'Accepted',          DATEADD(MINUTE, 2,  @T0)),
 (@Req1, @D2, 'AmbulanceOnTheWay', DATEADD(MINUTE, 3,  @T0)),
 (@Req1, @SB, 'Admitted',          DATEADD(MINUTE, 20, @T0));
GO

/* ---------------------------------------------------------------------
   5. KPI views (used by the Admin dashboard)
   --------------------------------------------------------------------- */
CREATE VIEW vw_KPI_BedOccupancy AS
SELECT h.HospitalId, h.Name AS Hospital,
       COUNT(b.BedId) AS TotalBeds,
       SUM(CASE WHEN b.Status IN ('Reserved','Occupied') THEN 1 ELSE 0 END) AS BusyBeds,
       CAST(100.0 * SUM(CASE WHEN b.Status IN ('Reserved','Occupied') THEN 1 ELSE 0 END)
            / NULLIF(COUNT(b.BedId), 0) AS DECIMAL(5,1)) AS OccupancyPercent
FROM Hospitals h LEFT JOIN Beds b ON b.HospitalId = h.HospitalId
GROUP BY h.HospitalId, h.Name;
GO

CREATE VIEW vw_KPI_AvgResponseTime AS
SELECT r.HospitalId,
       CAST(AVG(CAST(DATEDIFF(SECOND, r.RequestedAt, l.ChangedAt) AS DECIMAL(10,2))) / 60.0 AS DECIMAL(6,1)) AS AvgResponseMinutes,
       COUNT(*) AS AcceptedRequests
FROM EmergencyRequests r
JOIN StatusLog l ON l.RequestId = r.RequestId AND l.Status = 'Accepted'
GROUP BY r.HospitalId;
GO

CREATE VIEW vw_KPI_RequestsPerDay AS
SELECT CAST(RequestedAt AS DATE) AS RequestDate, COUNT(*) AS Requests
FROM EmergencyRequests
GROUP BY CAST(RequestedAt AS DATE);
GO

CREATE VIEW vw_KPI_AmbulanceUtilization AS
SELECT h.HospitalId, h.Name AS Hospital,
       COUNT(a.AmbulanceId) AS TotalAmbulances,
       SUM(CASE WHEN a.Status <> 'Free' THEN 1 ELSE 0 END) AS AmbulancesInUse,
       CAST(100.0 * SUM(CASE WHEN a.Status <> 'Free' THEN 1 ELSE 0 END)
            / NULLIF(COUNT(a.AmbulanceId), 0) AS DECIMAL(5,1)) AS UtilizationPercent
FROM Hospitals h LEFT JOIN Ambulances a ON a.HospitalId = h.HospitalId
GROUP BY h.HospitalId, h.Name;
GO

/* ---------------------------------------------------------------------
   6. Quick test
   --------------------------------------------------------------------- */
SELECT * FROM vw_KPI_BedOccupancy;
SELECT * FROM vw_KPI_AvgResponseTime;
SELECT * FROM vw_KPI_RequestsPerDay;
SELECT * FROM vw_KPI_AmbulanceUtilization;
GO

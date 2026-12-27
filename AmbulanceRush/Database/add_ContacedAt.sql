USE AmbulanceRushDB;
GO
IF COL_LENGTH('EmergencyRequests', 'ContactedAt') IS NULL
    ALTER TABLE EmergencyRequests ADD ContactedAt DATETIME2 NULL;
GO
-- Run this ONCE if your database already exists.
USE AmbulanceRushDB;
IF COL_LENGTH('EmergencyRequests', 'TransportChoice') IS NULL
    ALTER TABLE EmergencyRequests ADD TransportChoice VARCHAR(20) NULL
        CONSTRAINT CK_Requests_Transport CHECK (TransportChoice IN ('OwnTransport','NeedAmbulance'));
IF COL_LENGTH('EmergencyRequests', 'NoAmbulanceNotifiedAt') IS NULL
    ALTER TABLE EmergencyRequests ADD NoAmbulanceNotifiedAt DATETIME2 NULL;

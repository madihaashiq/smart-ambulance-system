-- Keeps only the 5 newest emergency requests and deletes the older test requests.
-- Beds and ambulances held by the deleted requests are freed first.
SET NOCOUNT ON;
BEGIN TRAN;

SELECT RequestId INTO #old FROM EmergencyRequests
WHERE RequestId NOT IN (SELECT TOP 5 RequestId FROM EmergencyRequests ORDER BY RequestId DESC);

UPDATE Beds SET Status = 'Available'
WHERE BedId IN (SELECT BedId FROM BedReservations WHERE RequestId IN (SELECT RequestId FROM #old));

UPDATE Ambulances SET Status = 'Free'
WHERE AmbulanceId IN (SELECT AmbulanceId FROM Trips WHERE RequestId IN (SELECT RequestId FROM #old));

DELETE FROM StatusLog       WHERE RequestId IN (SELECT RequestId FROM #old);
DELETE FROM Trips           WHERE RequestId IN (SELECT RequestId FROM #old);
DELETE FROM BedReservations WHERE RequestId IN (SELECT RequestId FROM #old);
DELETE FROM EmergencyRequests WHERE RequestId IN (SELECT RequestId FROM #old);

SELECT COUNT(*) AS RequestsLeft FROM EmergencyRequests;
COMMIT;
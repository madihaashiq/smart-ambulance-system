/* ---------------------------------------------------------------------
   Part 4 (Madiha): sp_FindNearbyHospitals
   Input : @AreaId = the area the patient picked
           @MaxKm  = optional. Only hospitals within this distance (NULL = all)
   Output: hospitals sorted by distance (nearest first), with free beds
   Distance = Haversine (straight line on the Earth), in kilometres.
   --------------------------------------------------------------------- */
CREATE OR ALTER PROCEDURE dbo.sp_FindNearbyHospitals
    @AreaId INT,
    @MaxKm  FLOAT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    -- Step 1: coordinates of the chosen area
    DECLARE @Lat FLOAT, @Lon FLOAT;
    SELECT @Lat = CAST(Latitude AS FLOAT), @Lon = CAST(Longitude AS FLOAT)
    FROM Areas WHERE AreaId = @AreaId;

    IF @Lat IS NULL
    BEGIN
        RAISERROR('Area not found.', 16, 1);
        RETURN;
    END

    -- Step 2: "a" is the first part of the Haversine formula, for every hospital.
    -- (CAST to FLOAT: RADIANS on DECIMAL would lose digits.)
    ;WITH H AS (
        SELECT h.HospitalId, h.Name, h.AreaId, h.Phone, h.HasAmbulance,
               CAST(h.Latitude AS FLOAT) AS Lat, CAST(h.Longitude AS FLOAT) AS Lon,
               POWER(SIN(RADIANS(CAST(h.Latitude AS FLOAT) - @Lat) / 2), 2)
             + COS(RADIANS(@Lat)) * COS(RADIANS(CAST(h.Latitude AS FLOAT)))
             * POWER(SIN(RADIANS(CAST(h.Longitude AS FLOAT) - @Lon) / 2), 2) AS a
        FROM Hospitals h
    ),
    D AS (
        -- Step 3: distance = 2 * R * asin(sqrt(a)), R = 6371 km
        SELECT H.*, 2 * 6371 * ASIN(SQRT(CASE WHEN a > 1 THEN 1 ELSE a END)) AS DistanceKm
        FROM H
    )
    SELECT D.HospitalId, D.Name, ar.AreaName, D.Phone, D.HasAmbulance,
           ROUND(D.DistanceKm, 2) AS DistanceKm,
           -- Step 4: free beds and free ambulances
           (SELECT COUNT(*) FROM Beds b       WHERE b.HospitalId = D.HospitalId AND b.Status = 'Available') AS FreeBeds,
           (SELECT COUNT(*) FROM Ambulances m WHERE m.HospitalId = D.HospitalId AND m.Status = 'Free')      AS FreeAmbulances
    FROM D
    JOIN Areas ar ON ar.AreaId = D.AreaId
    WHERE @MaxKm IS NULL OR D.DistanceKm <= @MaxKm
    ORDER BY D.DistanceKm ASC, D.Name ASC;
END
GO

-- Test: search from every area
EXEC dbo.sp_FindNearbyHospitals @AreaId = 1;                 -- Johar Town
EXEC dbo.sp_FindNearbyHospitals @AreaId = 4, @MaxKm = 5;     -- Gulberg, within 5 km
GO

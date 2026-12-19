SET NOCOUNT ON;

INSERT INTO Areas (AreaName, Latitude, Longitude)
SELECT v.Name, v.Lat, v.Lon
FROM (VALUES
 ('Wapda Town',  31.4318, 74.2644),
 ('Township',    31.4508, 74.3064),
 ('Faisal Town', 31.4790, 74.3045),
 ('Garden Town', 31.5010, 74.3210),
 ('Cantt',       31.5165, 74.3920),
 ('Samanabad',   31.5360, 74.3010),
 ('Shadman',     31.5390, 74.3300),
 ('Bahria Town', 31.3670, 74.1830)
) AS v(Name, Lat, Lon)
WHERE NOT EXISTS (SELECT 1 FROM Areas a WHERE a.AreaName = v.Name);

-- Roads join the new areas to the city (without roads, no route)
INSERT INTO Roads (FromAreaId, ToAreaId, TravelMinutes)
SELECT a.AreaId, b.AreaId, v.Minutes
FROM (VALUES
 ('Wapda Town','Johar Town',9),   ('Wapda Town','Township',10),
 ('Township','Faisal Town',8),    ('Faisal Town','Johar Town',8),
 ('Faisal Town','Model Town',7),  ('Garden Town','Model Town',6),
 ('Garden Town','Gulberg',9),     ('Cantt','Gulberg',10),
 ('Cantt','DHA Phase 5',11),      ('Samanabad','Iqbal Town',9),
 ('Shadman','Gulberg',8),         ('Shadman','Samanabad',7),
 ('Bahria Town','Wapda Town',18)
) AS v(FromName, ToName, Minutes)
JOIN Areas a ON a.AreaName = v.FromName
JOIN Areas b ON b.AreaName = v.ToName
WHERE NOT EXISTS (SELECT 1 FROM Roads r
                  WHERE (r.FromAreaId = a.AreaId AND r.ToAreaId = b.AreaId)
                     OR (r.FromAreaId = b.AreaId AND r.ToAreaId = a.AreaId));
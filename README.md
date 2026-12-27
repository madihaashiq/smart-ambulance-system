# Smart Ambulance System

An emergency ambulance and hospital bed booking web application for Lahore.
A patient reports an emergency, the system finds hospitals with a free bed, the hospital accepts the request and reserves a bed, sends an ambulance, and the patient is followed until admission and discharge. The patient gets an e-mail at every important step.

> **Demo project for a university course (OOP and Database, UET Lahore).** All hospitals, people and numbers are fictional. It is not a real emergency service. In a real emergency call **Rescue 1122**.

## Features

- **Accounts:** sign up, login, e-mail OTP verification and password reset. Roles: Patient, Hospital Staff, Driver, Admin.
- **Staff approval:** new hospital staff accounts wait for the admin's approval before they can log in.
- **Emergency request:** type (Heart Attack, Accident, Fire Injury), area and phone. One active request per patient.
- **Hospital search:** hospitals with free beds, ranked by travel time and specialty, with a map (Leaflet).
- **Priority queue:** Heart Attack first, then Accident, then Fire Injury. A patient sees only his own details.
- **Bed reservation:** done with stored procedures, each in one transaction (all steps happen or none).
- **Hospital dashboard:** accept, reject, send ambulance, admit, discharge. Staff see only their own hospital.
- **Transport choice:** after acceptance the patient says "I need an ambulance" or "I will come myself".
- **Ambulance and driver:** the driver updates the trip status. Live status and a tracking map for the patient.
- **E-mail notifications:** bed reserved, ambulance on the way, ambulance busy, discharged (bed free).
- **Admin panel:** hospitals, staff approval, create staff and driver accounts.
- **Reports:** bed occupancy and KPIs (staff see only their own hospital).

## Tech stack

| Part | Technology |
|---|---|
| Backend | C#, ASP.NET Core MVC (.NET 10) |
| Frontend | Razor views, HTML, CSS, Bootstrap, JavaScript |
| Map and live status | Leaflet, OpenStreetMap/OSRM, SignalR |
| Database | Microsoft SQL Server (stored procedures, trigger, views) |
| E-mail | Gmail SMTP (OTP and notifications) |

## OOP concepts used

Encapsulation (private attributes, public methods), inheritance and polymorphism (the emergency types share an abstract base class and give their own priority), abstraction, and composition (a Hospital has Beds and Ambulances). Shortest route with Dijkstra (`CityMap`), nearby hospitals with the Haversine distance.

## How to run

**You need:** Windows, [.NET 10 SDK](https://dotnet.microsoft.com/download), SQL Server (Express or LocalDB) and SQL Server Management Studio (SSMS).

1. **Clone the project**
   ```bash
   git clone https://github.com/madihaashiq/smart-ambulance-system.git
   cd smart-ambulance-system/AmbulanceRush
   ```
2. **Create the database.** Open SSMS and run the scripts in the `Database` folder in this order:
   1. `Ambulance_Rush_Database.sql` (tables and demo data)
   2. `sp_ReserveBed.sql`, `sp_bedactions.sql`, `StaffDriver_procedures.sql`, `sp_FindNearbyHospitals.sql` (stored procedures)
   3. `more_areas.sql` (more areas)
   4. `set_demo_passwords.sql` (gives every demo account the password `Demo@1234`)

   The scripts `add_IsApproved.sql` and `add_TransportChoice.sql` are only for an **old** database that was created before these features. A new database from step 1 does not need them.
3. **Check the connection string** in `appsettings.json` (default: `Server=localhost;Database=AmbulanceRushDB;Trusted_Connection=True;TrustServerCertificate=True;`). Change `Server=` if you use SQL Express (for example `.\SQLEXPRESS`) or LocalDB.
4. **E-mail settings (optional).** Without them the site works, but no e-mail is sent. Use a Gmail address with an [app password](https://myaccount.google.com/apppasswords) and keep it in user secrets, never in the code:
   ```bash
   dotnet user-secrets set "Email:Address" "your.gmail@gmail.com"
   dotnet user-secrets set "Email:AppPassword" "xxxx xxxx xxxx xxxx"
   ```
5. **Run**
   ```bash
   dotnet run
   ```
   Open <http://localhost:5064> (or double-click `start.bat`).

## Demo logins

Password for all accounts: `Demo@1234`

| Role | E-mail |
|---|---|
| Admin | admin@example.com |
| Patient | patient1@example.com |
| Hospital Staff | staffa@example.com ... staffd@example.com |
| Driver | driver1@example.com ... driver4@example.com |

Demo e-mail addresses are not real, so they receive no e-mail. To test the notifications, sign up a patient with a real e-mail address.

## Request flow

```
Patient reports emergency -> chooses hospital with free bed -> request = Pending
   -> Staff accepts (bed reserved, e-mail) -> Patient chooses ambulance or own transport
   -> Staff sends ambulance (e-mail) -> Patient admitted -> Discharge (bed free, e-mail)
```

## Security notes

- Passwords are stored as PBKDF2 hashes. Cookies are HttpOnly.
- Every page is protected by role, and data queries also check ownership (a patient opens only his own requests, hospital staff work only on their own hospital).
- E-mail credentials are kept in user secrets, not in `appsettings.json`.

## Team

| Member | Roll number | Part |
|---|---|---|
| Arfa Jutt | 2026(S)-SE-33 | Accounts, login, OTP, emergency request |
| Minahil Sageer | 2026(S)-SE-8 | Hospital dashboard and bed reservation |
| Maha Shakeel | 2026(S)-SE-21 | Ambulance, driver, live status |
| Madiha Ashiq | 2026(S)-SE-27 | Hospital search, map, admin |

Submitted to: Sir Muhammad Osama Moazam and Miss Naseeb. Institute of Data Science, University of Engineering and Technology, Lahore. Fall 2026.

# Selihom General Hospital — Hospital Management System (HMS)

A full-stack C# (.NET 10) and SQLite web application designed as an educational prototype for managing hospital operations: **staff authentication, patients, doctors, departments, appointments, inpatient admissions, billing & payments, and summary reports**.

> **Educational Prototype Notice:** All sample records in this repository are 100% fictional. This prototype is strictly for academic demonstration and must not be used for real clinical decisions or actual patient care.

---

## Key Features & Modules

1. **User Login & Session Security**
   - Salted PBKDF2-SHA256 (`100,000` iterations) password verification.
   - `HttpOnly` cookie session management (`POST /api/auth/login`, `POST /api/auth/logout`).
   - Clear validation and error messaging on empty/invalid credentials.
2. **Dashboard Overview**
   - Live KPI cards for registered patients, active doctors, hospital departments, scheduled appointments, active inpatient admissions, and billing totals (paid vs. outstanding balance).
   - Quick-action shortcuts and upcoming schedules.
3. **Patient Management**
   - Register, view full profile (with linked appointments, admissions, and bills), search by name/code/phone/blood group, filter by gender, edit, and delete with referential integrity protection.
4. **Doctor Management**
   - Add, search, filter by department/status, edit, and delete physicians with specialization, schedule, email, and phone validation.
5. **Department Management**
   - Manage departments (pre-seeded with *Pediatrics*, *Surgery*, *Laboratory*, *Cardiology*, *Emergency Medicine*, and *Radiology*), locations, extensions, and live doctor counts.
6. **Appointment Management**
   - Schedule, search, filter by status/date, edit, complete, cancel, and delete appointments with doctor double-booking conflict prevention.
7. **Admission Management**
   - Record inpatient admissions, ward/room assignments, attending doctors, diagnoses, and structured patient discharge (validating `discharge_date >= admission_date`).
8. **Billing & Payment Management**
   - Create itemized service invoices, compute outstanding balances automatically, record incremental partial or full payments (`Cash`, `Card`, `Bank Transfer`, `Insurance`), and inspect per-invoice payment transaction history.
9. **Reports & Export**
   - Tabbed reports for Patients, Appointments, Admissions, and Billing/Payments with visual breakdowns, print-ready layout (`Print Report`), and CSV download (`Export CSV`).

---

## Demo Staff Accounts

| Username | Password | Role | Display Name |
|---|---|---|---|
| `admin` | `Admin@123` | Administrator | Dr. Selamawit Tesfaye |
| `reception` | `Staff@123` | Receptionist | Dawit Gebremariam |
| `billing` | `Pay@123` | Billing Clerk | Mekdes Alemu |

---

## Project Structure

```
HospitalManagementSystem/
├── HospitalManagementSystem.csproj   # .NET 10 project (zero external NuGet dependencies)
├── Program.cs                        # Application entry point (--port, --no-browser, --db, --test)
├── Models/
│   └── HospitalModels.cs             # Domain records, DTOs, InputValidator, PasswordHasher
├── Data/
│   ├── SqliteDb.cs                   # Cross-platform parameterized SQLite P/Invoke wrapper
│   └── HospitalRepository.cs         # Repository CRUD, search, validation, reporting & integrity guards
├── Web/
│   └── HospitalWebServer.cs          # Embedded HttpListener REST API + static file server
├── wwwroot/
│   ├── index.html                    # Login screen & authenticated workspace shell
│   ├── styles.css                    # Responsive & print-friendly UI styles
│   └── app.js                        # Frontend logic, validation, search, modals & CSV export
├── database/
│   ├── hospital.db                   # Pre-seeded SQLite database (fictional sample data)
│   ├── schema_sqlite.sql             # SQLite DDL schema + seed data script
│   └── schema_sqlserver.sql          # Equivalent SQL Server (T-SQL) schema + seed script
├── tests/
│   └── HospitalSystemTests.cs        # 36 automated repository & HTTP API integration tests
└── docs/
    ├── Project_Report.md             # Academic project report (design, testing, Q&A)
    ├── Diagrams.md                   # Use-Case diagram, System Flowchart, and Database ERD
    └── screenshots/                  # Captured screenshots of every application screen
```

---

## Running in Visual Studio Code / Terminal

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- SQLite native library (`libsqlite3.so.0` on Linux, included on macOS, or `sqlite3.dll` on Windows)
- Any modern web browser (Firefox, Chrome, Edge)

### 1. Run the Application
```bash
cd HospitalManagementSystem
dotnet run
```
Or from the parent workspace:
```bash
dotnet run --project HospitalManagementSystem
```
The server listens at `http://127.0.0.1:5080/` and launches your default browser automatically.

Optional flags:
- `--no-browser` — start server without opening a browser tab
- `--port 5090` — specify a custom HTTP port
- `--db /path/to/custom.db` — specify a custom SQLite database file

### 2. Run Automated Tests
```bash
dotnet run --project HospitalManagementSystem -- --test
```

### 3. Re-create the Sample Database from Scratch (Optional)
```bash
rm -f HospitalManagementSystem/database/hospital.db
sqlite3 HospitalManagementSystem/database/hospital.db < HospitalManagementSystem/database/schema_sqlite.sql
```

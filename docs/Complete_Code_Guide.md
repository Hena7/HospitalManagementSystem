# Selihom Hospital Management System (HMS) — Complete Code & Presentation Study Guide

This guide explains **every file, class, method, database table, API endpoint, and design decision** in the project so you can confidently answer any question from your teacher.

---

## 1. How to Run the Project

### Run the Web Application (Normal Mode)
```bash
cd /home/hena/Downloads/c#/HospitalManagementSystem
dotnet run
```
- Starts the embedded HTTP server at `http://127.0.0.1:5080/` (automatically picks the next free port if 5080 is busy).
- Opens your default browser automatically.
- **Demo Staff Accounts:**
  - `admin` / `Admin@123` (Administrator — Dr. Selamawit Tesfaye)
  - `reception` / `Staff@123` (Receptionist — Dawit Gebremariam)
  - `billing` / `Pay@123` (Billing Clerk — Mekdes Alemu)

### Optional Command-Line Flags
- `dotnet run -- --no-browser` — Starts the server without opening a browser tab.
- `dotnet run -- --port 5090` — Runs on a custom port.
- `dotnet run -- --db /path/to/custom.db` — Uses a custom SQLite database file.
- `dotnet run -- --test` — Runs the 36 automated unit & HTTP integration tests.

---

## 2. High-Level Architecture (How Everything Connects)

The application follows a **3-Layer Architecture**:

1. **Presentation Layer (`wwwroot/index.html`, `styles.css`, `app.js`)**:
   - Runs in the web browser.
   - Sends `fetch()` HTTP/JSON requests to the C# server and renders tables, forms, modals, and reports.
2. **Web Server & API Layer (`Web/HospitalWebServer.cs`)**:
   - Built-in C# `HttpListener` that serves static files (`index.html`, `styles.css`, `app.js`) and handles `/api/*` REST endpoints.
   - Checks `HttpOnly` session cookies (`hms_session`) before allowing access to any protected `/api/*` route.
3. **Business Logic & Data Layer (`Models/HospitalModels.cs`, `Data/HospitalRepository.cs`, `Data/SqliteDb.cs`)**:
   - Validates all inputs (`InputValidator`), hashes/verifies passwords (`PasswordHasher`), enforces business rules (e.g., no doctor double-booking, no overpayment), and executes parameterized SQL queries against `database/hospital.db`.

---

## 3. File-by-File & Code-by-Code Breakdown

### A. `HospitalManagementSystem.csproj`
- `<OutputType>Exe</OutputType>`: Compiles as an executable console/server application.
- `<TargetFramework>net10.0</TargetFramework>`: Uses .NET 10.
- `<ImplicitUsings>enable</ImplicitUsings>` & `<Nullable>enable</Nullable>`: Automatically imports common namespaces and enables strict null-safety checks.
- `<NuGetAudit>false</NuGetAudit>`: Disables online NuGet vulnerability checks so the project builds offline with zero external packages.
- `<None Update="wwwroot\**\*">` and `<None Update="database\schema_sqlite.sql">`: Copies frontend files and the SQL schema into `bin/Debug/net10.0/` when building.

---

### B. `Program.cs` (Application Entry Point)
- **`Main(string[] args)`**:
  1. Checks if `--test` was passed; if so, runs `HospitalSystemTests.RunAllAsync()` and exits.
  2. Parses `--port`, `--no-browser`, and `--db` arguments.
  3. Creates `new HospitalRepository(customDb)` (which initializes/opens `hospital.db`).
  4. Creates `new HospitalWebServer(repository)` and calls `server.Start(port)`.
  5. Prints the URL, database path, and demo credentials to the console.
  6. Calls `TryOpenBrowser(url)` (using `xdg-open` on Linux, `open` on macOS, or shell execute on Windows).
  7. Waits until the user presses `Ctrl+C` or `Enter`, then cleanly stops the server.

---

### C. `Models/HospitalModels.cs` (Data Models, Validation & Security)
1. **Read-Only `record` Types (Output Models)**:
   - `UserSessionInfo`, `LoginResult`
   - `DepartmentRecord`, `DoctorRecord`, `PatientRecord` (includes auto-calculated `Age`)
   - `AppointmentRecord`, `AdmissionRecord`, `BillingRecord` (includes `OutstandingBalance`), `PaymentTransactionRecord`
   - `DashboardSummary`, `PatientDetailBundle`, `NameCountItem`, `ReportsBundle`
2. **Input DTO Classes** (`LoginRequest`, `DepartmentInput`, `DoctorInput`, `PatientInput`, `AppointmentInput`, `AdmissionInput`, `DischargeInput`, `BillingInput`, `PaymentInput`):
   - Used to deserialize JSON payloads sent from the browser.
3. **Custom Exceptions** (mapped to HTTP status codes in `HospitalWebServer`):
   - `ValidationException` → HTTP `400 Bad Request` (with per-field `FieldErrors` dictionary)
   - `ConflictException` → HTTP `409 Conflict` (e.g., double-booking, deleting a record with child rows)
   - `NotFoundException` → HTTP `404 Not Found`
4. **`InputValidator` (Static Helper)**:
   - `RequireText`: Rejects empty/whitespace strings and enforces min/max length.
   - `RequirePhone`: Requires 7–30 characters, at least 7 digits, and valid phone characters.
   - `ValidateEmail`: Uses compiled regex (`EmailPattern()`) to validate email format.
   - `RequireIsoDate` / `OptionalIsoDate`: Enforces `YYYY-MM-DD` date format.
   - `RequireTime24`: Enforces `HH:MM` 24-hour time format.
   - `RequireAllowed`: Ensures status/gender/blood group/payment method is in the allowed list.
   - `CalculateAge`: Computes exact age from `date_of_birth`.
5. **`PasswordHasher` (PBKDF2-SHA256)**:
   - `Hash(password)`: Generates a 16-byte random salt and derives a 32-byte key using `100,000` iterations of `Rfc2898DeriveBytes.Pbkdf2` with SHA-256. Stored as `PBKDF2$100000$<salt>$<hash>`.
   - `Verify(password, storedHash)`: Re-computes the hash with the stored salt and compares using `CryptographicOperations.FixedTimeEquals` (prevents timing attacks).

---

### D. `Data/SqliteDb.cs` (Cross-Platform SQLite Wrapper)
Because this project has **zero external NuGet packages**, `SqliteDb.cs` talks directly to the OS's native SQLite C library (`libsqlite3.so.0` on Linux, `libsqlite3.dylib` on macOS, `sqlite3.dll` on Windows) via `[DllImport("sqlite3")]` and `NativeLibrary.SetDllImportResolver`.
- **`SqliteDb`**: High-level helper with `ExecuteScript`, `ExecuteNonQuery`, `ExecuteInsert`, `ExecuteScalar<T>`, `Query<T>`, `QuerySingle<T>`, and `RunInTransaction` (`BEGIN IMMEDIATE` / `COMMIT` / `ROLLBACK`).
- **`SqliteConnection`**: Opens the `.db` file, runs `PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 5000;`, prepares statements (`sqlite3_prepare_v2`), and binds parameters (`?1`, `?2`, ...) safely by type (`int`, `long`, `double`, `decimal`, `string`, `null`) to **prevent SQL injection**.
- **`SqliteRow`**: Typed column reader (`GetInt32`, `GetString`, `GetDecimal`, `GetNullableString`, etc.).

---

### E. `Data/HospitalRepository.cs` (Business Logic & Database Operations)
1. **Initialization (`EnsureInitialized`)**:
   - Enables WAL mode (`PRAGMA journal_mode = WAL;`) and foreign keys.
   - Checks if the `users` table exists; if not, executes `database/schema_sqlite.sql` to create all 8 tables and seed sample data.
2. **Authentication (`Authenticate`)**:
   - Looks up user by `username`, checks `is_active == 1`, and verifies password with `PasswordHasher.Verify`.
3. **Departments (`ListDepartments`, `GetDepartment`, `CreateDepartment`, `UpdateDepartment`, `DeleteDepartment`)**:
   - Auto-generates codes like `DEPT-PED` if omitted.
   - `DeleteDepartment` blocks deletion (`ConflictException`) if any doctors, appointments, or admissions reference it.
4. **Doctors (`ListDoctors`, `GetDoctor`, `CreateDoctor`, `UpdateDoctor`, `DeleteDoctor`)**:
   - Supports search + filtering by `departmentId` and `status`.
   - `DeleteDoctor` blocks deletion if linked to appointments or admissions.
5. **Patients (`ListPatients`, `GetPatient`, `GetPatientDetails`, `CreatePatient`, `UpdatePatient`, `DeletePatient`)**:
   - `GetPatientDetails` returns the patient plus all their linked appointments, admissions, and bills.
   - `ValidatePatient` rejects future dates of birth or ages > 130 years.
   - `DeletePatient` blocks deletion if the patient has any appointments, admissions, or bills.
6. **Appointments (`ListAppointments`, `CreateAppointment`, `UpdateAppointment`, `UpdateAppointmentStatus`, `DeleteAppointment`)**:
   - Prevents **doctor double-booking**: checks if the same `doctor_id` already has a `Scheduled` appointment on the same `appointment_date` and `appointment_time`.
7. **Admissions (`ListAdmissions`, `CreateAdmission`, `UpdateAdmission`, `DischargeAdmission`, `DeleteAdmission`)**:
   - Prevents a patient from having two simultaneous `Admitted` records.
   - `DischargeAdmission` validates that `discharge_date >= admission_date` and sets status to `Discharged`.
8. **Billing & Payments (`ListBills`, `CreateBill`, `UpdateBill`, `RecordPayment`, `DeleteBill`, `ListPaymentTransactions`)**:
   - Automatically computes `outstanding_balance = MAX(0, service_charges - amount_paid)` and `status` (`Unpaid`, `Partial`, `Paid`).
   - `RecordPayment` runs inside a SQLite transaction: inserts a row into `payment_transactions` and updates `billing.amount_paid`, `payment_date`, `payment_method`, and `status`. Rejects payments `<= 0` or `> outstanding_balance`.
9. **Dashboard & Reports (`GetDashboardSummary`, `GetReportsBundle`)**:
   - Aggregates counts, sums, upcoming appointments, current admissions, pending bills, and group-by breakdowns (gender, blood group, appointments by department, admissions by department).

---

### F. `Web/HospitalWebServer.cs` (Embedded HTTP Server & REST API)
- **`Start(int preferredPort = 5080)`**: Binds `HttpListener` to `http://127.0.0.1:<port>/` and `http://localhost:<port>/` and starts an async request loop (`ListenLoopAsync`).
- **Session Management**:
  - `CreateSession`: Generates a 32-byte random hex token stored in a `ConcurrentDictionary` with an 8-hour expiration.
  - `SetSessionCookie` / `ClearSessionCookie`: Sets `hms_session=<token>; Path=/; HttpOnly; SameSite=Lax`.
- **API Routes**:
  - `GET /api/health` — Public health check.
  - `POST /api/auth/login` & `POST /api/auth/logout` & `GET /api/auth/me`
  - `GET /api/dashboard` & `GET /api/reports`
  - `GET/POST /api/departments`, `PUT/DELETE /api/departments/{id}`
  - `GET/POST /api/doctors`, `PUT/DELETE /api/doctors/{id}`
  - `GET/POST /api/patients`, `GET/PUT/DELETE /api/patients/{id}`
  - `GET/POST /api/appointments`, `PUT/DELETE /api/appointments/{id}`, `POST /api/appointments/{id}/status`
  - `GET/POST /api/admissions`, `PUT/DELETE /api/admissions/{id}`, `POST /api/admissions/{id}/discharge`
  - `GET/POST /api/billing`, `PUT/DELETE /api/billing/{id}`, `GET/POST /api/billing/{id}/payments`
- **Static File Serving (`ServeStaticFileAsync`)**: Serves `index.html`, `styles.css`, `app.js` from `wwwroot/` with path-traversal protection.

---

### G. `wwwroot/` (Frontend: `index.html`, `styles.css`, `app.js`)
- **`index.html`**: Contains the Login view (`#loginView`), the authenticated App Shell (`#appView`) with sidebar navigation, top bar, `#mainContent`, and a shared modal dialog (`#modalBackdrop`).
- **`styles.css`**: Defines CSS variables, responsive grid layouts, status badges, table styles, toast notifications, and `@media print` rules (hides sidebar/buttons when printing reports).
- **`app.js`**:
  - `api(path, options)`: Wrapper around `fetch()` that handles `401` redirects to login and surfaces `fieldErrors`.
  - `navigateTo(view)`: Switches between `dashboard`, `patients`, `doctors`, `departments`, `appointments`, `admissions`, `billing`, and `reports`.
  - `debounce()`: Delays live search API calls by 220ms while typing.
  - `exportCurrentReportCsv(r)`: Generates and downloads a `.csv` file for the active report tab.

---

### H. `database/` (`schema_sqlite.sql`, `schema_sqlserver.sql`, `hospital.db`)
- 8 relational tables: `users`, `departments`, `doctors`, `patients`, `appointments`, `admissions`, `billing`, `payment_transactions`.
- Pre-seeded with fictional Ethiopian (Tigrayan & Amhara) staff, doctors, and patients for academic demonstration.

---

### I. `tests/HospitalSystemTests.cs`
- Runs **36 automated tests** against a temporary SQLite database and live `HospitalWebServer`:
  - Seed counts, valid/invalid login, empty/invalid field rejections, doctor double-booking conflict, duplicate active admission conflict, discharge date validation, billing partial/full payment math, FK delete protection, and end-to-end HTTP `GET`/`POST`/`PUT`/`DELETE` with session cookies.

---

## 4. Common Teacher Questions & How to Answer Them

1. **How do you prevent SQL Injection?**
   - Every query in `HospitalRepository.cs` uses parameterized placeholders (`?1`, `?2`, ...) bound via `sqlite3_bind_*` in `SqliteDb.cs`—never string concatenation.
2. **How are passwords stored?**
   - Passwords are never stored in plain text. They are hashed with **PBKDF2-SHA256** (`100,000` iterations + 16-byte random salt) in `PasswordHasher` and verified in constant time.
3. **What happens if someone tries to delete a department or patient that has appointments?**
   - Both SQLite (`ON DELETE RESTRICT`) and `HospitalRepository` (`DeleteDepartment`, `DeleteDoctor`, `DeletePatient`) check child references and throw a `ConflictException` (HTTP `409`), showing a clear error message instead of crashing or leaving orphan records.
4. **How does the system prevent incomplete or invalid data?**
   - **Two layers**: `app.js` validates required fields in the browser before submitting, and `InputValidator` + `HospitalRepository` re-validate everything on the server (returning HTTP `400` with `fieldErrors`).
5. **How does billing calculate outstanding balance?**
   - `outstanding_balance = MAX(0, service_charges - amount_paid)`. When `amount_paid == 0` status is `Unpaid`; when `0 < amount_paid < service_charges` status is `Partial`; when `amount_paid >= service_charges` status is `Paid`.

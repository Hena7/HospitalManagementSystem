# Hospital Management System — Project Report

**Project Title:** Oakridge General Hospital — Hospital Management System (HMS)  
**Technology Stack:** C# (.NET 10), HTML5 / CSS3 / JavaScript, Embedded HTTP REST Server (`HttpListener`), SQLite (`hospital.db`), SQL Server T-SQL Migration Script  
**Development Environment:** Visual Studio Code  

> **Educational Prototype Disclaimer:** All patient, staff, appointment, admission, and billing records included in this project are 100% fictional sample data created for academic demonstration only. This software is an educational prototype and must not be used for real clinical decisions or actual patient care.

---

## 1. Project Background & Problem Statement

Hospitals coordinate high volumes of interdependent daily records across reception desks, clinical departments, physicians, inpatient wards, and billing offices. Paper-based registers and disconnected spreadsheets introduce duplicate entries, slow patient lookup, scheduling conflicts (double-booked doctors), lost discharge notes, and manual billing balance errors.

The **Oakridge General Hospital Management System (HMS)** replaces manual paper record-keeping with a centralized, easy-to-navigate computerized application backed by a normalized relational database.

---

## 2. Project Objectives

1. Provide a secure, staff-authenticated interface (`User Login`) to prevent unauthorized access to hospital records.
2. Centralize CRUD operations (Create, View, Search, Update, Delete) across **Patients**, **Doctors**, **Departments**, **Appointments**, **Admissions**, and **Billing & Payments**.
3. Enforce strict input validation and referential integrity so incomplete, invalid, or conflicting data is rejected with clear messages.
4. Automatically compute billing payment totals, payment history, and outstanding balances.
5. Generate structured operational and financial **Reports** with print and CSV export support.

---

## 3. System Analysis & Intended Users

Four hospital staff roles interact with the system:

| Role | Seeded Sample Account | Primary Responsibilities |
|---|---|---|
| **Administrator** | `admin` / `Admin@123` | Manages departments, medical staff, all patient/clinical workflows, and reviews reports. |
| **Receptionist** | `reception` / `Staff@123` | Registers and searches patients, schedules/updates/cancels appointments, processes ward admissions. |
| **Doctor** | *(Clinical Staff)* | Reviews upcoming schedules, patient profiles, diagnoses, and admitted ward status. |
| **Billing Clerk** | `billing` / `Pay@123` | Creates service invoices, records cash/card/bank/insurance payments, tracks outstanding balances. |

System diagrams (Use-Case Diagram, System Flowchart, and Database ERD) are documented in [Diagrams.md](Diagrams.md).

---

## 4. Database Design & Table Relationships

The relational database is defined in [`database/schema_sqlite.sql`](../database/schema_sqlite.sql) (with an equivalent SQL Server script in [`database/schema_sqlserver.sql`](../database/schema_sqlserver.sql)) and pre-populated in [`database/hospital.db`](../database/hospital.db). Foreign key constraints are enforced (`PRAGMA foreign_keys = ON;`).

| Table | Primary Key | Foreign Keys | Purpose |
|---|---|---|---|
| `users` | `user_id` | — | Authorized staff accounts with salted PBKDF2-SHA256 password hashes (`100,000` iterations) and roles. |
| `departments` | `department_id` | — | Hospital units such as Pediatrics, Surgery, Laboratory, Cardiology, Emergency Medicine, and Radiology. |
| `doctors` | `doctor_id` | `department_id -> departments` | Physician profiles, specialization, schedule, contact info, and active status. |
| `patients` | `patient_id` | — | Patient demographics, DOB, gender, blood group, contact details, address, and emergency contact. |
| `appointments` | `appointment_id` | `patient_id`, `doctor_id`, `department_id` | Outpatient appointment date, time, visit reason, notes, and status (`Scheduled`, `Completed`, `Cancelled`). |
| `admissions` | `admission_id` | `patient_id`, `doctor_id`, `department_id` | Inpatient ward/room assignment, admission date, discharge date, diagnosis summary, and status (`Admitted`, `Discharged`). |
| `billing` | `bill_id` | `patient_id`, `appointment_id` (nullable), `admission_id` (nullable) | Service description, total charges, amount paid, payment date, method, and status (`Unpaid`, `Partial`, `Paid`). Outstanding balance is computed as `MAX(0, service_charges - amount_paid)`. |
| `payment_transactions` | `payment_id` | `bill_id -> billing` (`ON DELETE CASCADE`) | Audit log of every partial or full payment made against an invoice. |

---

## 5. System Architecture & Implementation

The C# codebase follows a layered, modular architecture:

1. **Models & Validation ([`Models/HospitalModels.cs`](../Models/HospitalModels.cs))**
   - Defines strongly-typed records for all entities (`PatientRecord`, `DoctorRecord`, `DepartmentRecord`, `AppointmentRecord`, `AdmissionRecord`, `BillingRecord`, `PaymentTransactionRecord`) and request DTOs.
   - Implements `InputValidator` (required text checks, phone digit rules, email regex, ISO date parsing, 24-hour time checks, allowed enum checks, and age calculation) and `PasswordHasher` (PBKDF2-SHA256 with constant-time comparison).
2. **Database & Repository Layer ([`Data/SqliteDb.cs`](../Data/SqliteDb.cs), [`Data/HospitalRepository.cs`](../Data/HospitalRepository.cs))**
   - Uses parameterized SQL statements exclusively (`?1`, `?2`, ...) to prevent SQL injection.
   - Enforces domain rules:
     - Prevents future or >130-year dates of birth.
     - Prevents double-booking the same doctor at the same date and time while `Scheduled`.
     - Prevents discharging a patient on a date earlier than their admission date, and prevents duplicate active admissions for the same patient.
     - Prevents payment amounts exceeding service charges or remaining outstanding balance.
     - Provides human-readable conflict messages when deleting a department, doctor, or patient referenced by child records.
3. **Web API & Static Host ([`Web/HospitalWebServer.cs`](../Web/HospitalWebServer.cs))**
   - Hosts the REST JSON API (`/api/auth/*`, `/api/dashboard`, `/api/patients`, `/api/doctors`, `/api/departments`, `/api/appointments`, `/api/admissions`, `/api/billing`, `/api/reports`) and static UI files from `wwwroot/`.
   - Protects all `/api/*` endpoints (except `/api/health` and `/api/auth/login`) using `HttpOnly` session cookies (`hms_session`).
4. **User Interface ([`wwwroot/index.html`](../wwwroot/index.html), [`wwwroot/styles.css`](../wwwroot/styles.css), [`wwwroot/app.js`](../wwwroot/app.js))**
   - Responsive clinical dashboard, live debounced search bars, status/gender/department filters, modal Add/Edit/Discharge/Payment dialogs, field-level inline validation errors, toast success/error feedback, print-friendly reports, and one-click CSV export.

---

## 6. Application Screens (Screenshots)

All screenshots below were captured from the live running application in Firefox:

| Screen | Screenshot |
|---|---|
| **1. Staff Login Screen** | ![Login Screen](screenshots/01-login.png) |
| **2. Operations Dashboard** | ![Dashboard Screen](screenshots/02-dashboard.png) |
| **3. Patient Management** | ![Patients Screen](screenshots/03-patients.png) |
| **4. Register Patient Modal** | ![Patient Modal](screenshots/10-patient-modal.png) |
| **5. Doctor Management** | ![Doctors Screen](screenshots/04-doctors.png) |
| **6. Department Management** | ![Departments Screen](screenshots/05-departments.png) |
| **7. Appointment Management** | ![Appointments Screen](screenshots/06-appointments.png) |
| **8. Admission Management** | ![Admissions Screen](screenshots/07-admissions.png) |
| **9. Billing & Payments** | ![Billing Screen](screenshots/08-billing.png) |
| **10. Reports & Analytics** | ![Reports Screen](screenshots/09-reports.png) |

---

## 7. Testing & Verification

Automated tests live in [`tests/HospitalSystemTests.cs`](../tests/HospitalSystemTests.cs) and run against an isolated temporary SQLite database via:

```bash
dotnet run --project HospitalManagementSystem -- --test
```

### Verified Test Coverage (**36 passed, 0 failed**)

| Test Area | Scenarios Verified | Outcome |
|---|---|---|
| **Database Seeding** | 6 departments, 8 doctors, 10 patients, 8 appointments, 6 admissions, 7 billing records initialized cleanly | Pass |
| **User Login** | Valid PBKDF2 login succeeds; wrong password and empty credentials rejected (`401` over HTTP) | Pass |
| **Validation Rules** | Rejects empty patient/department names, future DOB, invalid doctor email, discharge date before admission date, and overpayment beyond charges/balance | Pass |
| **Conflict & Integrity Guards** | Rejects doctor appointment double-booking, duplicate active admissions, and deletion of departments/patients with active child records | Pass |
| **Full CRUD & Calculations** | Create, search, update, cancel/discharge, partial-to-paid payment transitions (`$500` charge -> `$200` paid -> `$300` settled -> `$0.00` balance), and ordered deletion | Pass |
| **HTTP REST API & Auth** | Serves HTML UI, enforces `401` before login and after logout, returns `400` `fieldErrors`, executes `POST`/`GET`/`DELETE` with session cookies | Pass |

---

## 8. Presentation Questions & Model Answers (Items 14–19)

### 14. What problem does your Hospital Management System solve?
It replaces scattered paper-based hospital logs with one structured C# + SQLite database application. Staff can instantly search patient records, prevent doctor appointment double-bookings, track inpatient ward/room admissions and discharges, automatically calculate outstanding billing balances, and generate summary reports without manual calculation errors.

### 15. Who are the intended users of the system?
Authorized hospital staff: **Administrators** (department, doctor, and system oversight), **Receptionists** (patient registration, appointments, admissions), **Doctors** (reviewing patient visits and inpatient diagnoses), and **Billing Clerks** (generating invoices, recording payments, and monitoring unpaid balances).

### 16. How do you register and search for a patient?
- **Register:** Click **+ Register Patient**, fill in required fields (Full Name, Date of Birth, Gender, Phone, Address, Emergency Contact) plus optional Patient ID, Blood Group, and Email, then submit. Both the UI and C# backend validate all fields before inserting a parameterized row into the `patients` table.
- **Search:** Type any keyword (name, `PAT-` ID, phone number, email, blood group, or address) into the search bar or pick a gender filter; the frontend queries `GET /api/patients?search=...&gender=...`, which filters using parameterized SQL `LIKE` queries.

### 17. How does the system prevent incomplete or invalid information?
Validation runs in **two layers**:
1. **Frontend (`wwwroot/app.js`):** Checks required inputs immediately on form submission and highlights missing fields inline before calling the server.
2. **Backend (`Models/HospitalModels.cs` & `Data/HospitalRepository.cs`):** Re-validates every request server-side (`InputValidator`), rejecting empty strings, future dates of birth, malformed emails/phones, discharge dates earlier than admission dates, double-booked appointments, and payments exceeding the balance—returning HTTP `400`/`409` with clear `fieldErrors` and message alerts.

### 18. Which database tables did you create, and how are they related?
Eight tables were created: `users`, `departments`, `doctors`, `patients`, `appointments`, `admissions`, `billing`, and `payment_transactions`:
- `departments` **1-to-many** `doctors`, `appointments`, and `admissions`.
- `patients` **1-to-many** `appointments`, `admissions`, and `billing`.
- `doctors` **1-to-many** `appointments` and `admissions`.
- `billing` optionally links to `appointments`/`admissions` and has a **1-to-many** relationship with `payment_transactions` (`ON DELETE CASCADE`).

### 19. Demonstrate how to add, update, and delete a record.
- **Add:** Click **+ Register Patient**, enter fictional sample patient details, and submit; the system auto-assigns `PAT-1011`, saves to SQLite, and displays a green confirmation toast.
- **Update:** Click **Edit** next to a record, modify fields (e.g., phone number or address), and click **Save Changes**; the record updates via `PUT /api/patients/{id}`.
- **Delete:** Click **Delete**, confirm in the confirmation modal, and the record is removed via `DELETE /api/patients/{id}`—unless it is linked to existing appointments, admissions, or invoices, in which case the system blocks deletion and displays an informative error explaining why.

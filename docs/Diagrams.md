# System Analysis, Diagrams & Database Design

This document fulfills Tasks **7**, **8**, and **9** of the Hospital Management System specification:
- Identifying system users and hospital needs
- Drawing the System Flowchart and Use-Case Diagram
- Designing the relational database tables and entity relationships

---

## 1. Intended System Users & Roles

| User Role | Responsibilities in the Hospital | Primary Modules Used |
|---|---|---|
| **Administrator** | Oversees hospital departments, manages doctor profiles, reviews operational and financial reports, audits all records | Login, Departments, Doctors, Patients, Appointments, Admissions, Billing, Reports |
| **Receptionist / Front-Desk Staff** | Registers new patients, searches existing patient records, schedules/updates/cancels appointments, coordinates ward admissions & discharges | Login, Patients, Appointments, Admissions, Reports |
| **Doctor / Clinical Staff** | Reviews upcoming appointments, checks patient profiles and diagnosis summaries, tracks admitted ward patients | Login, Dashboard, Patients, Appointments, Admissions |
| **Billing Clerk / Cashier** | Generates service invoices, records cash/card/insurance payments, tracks outstanding balances, prints payment summaries | Login, Billing & Payments, Patients, Reports |

---

## 2. Use-Case Diagram

```mermaid
flowchart LR
    Admin([Administrator])
    Recep([Receptionist])
    Clerk([Billing Clerk])

    subgraph HMS["Hospital Management System (Oakridge HMS)"]
        UC1["UC1: Authenticate / Sign In & Sign Out"]
        UC2["UC2: Register, Search, Update & Delete Patients"]
        UC3["UC3: Manage Doctors & Schedules"]
        UC4["UC4: Manage Hospital Departments"]
        UC5["UC5: Schedule, Update, Complete & Cancel Appointments"]
        UC6["UC6: Admit & Discharge Ward Patients"]
        UC7["UC7: Create Invoices, Record Payments & Track Balances"]
        UC8["UC8: View & Export Summary Reports (CSV / Print)"]
    end

    Admin --> UC1
    Admin --> UC2
    Admin --> UC3
    Admin --> UC4
    Admin --> UC5
    Admin --> UC6
    Admin --> UC7
    Admin --> UC8

    Recep --> UC1
    Recep --> UC2
    Recep --> UC5
    Recep --> UC6

    Clerk --> UC1
    Clerk --> UC7
    Clerk --> UC8
```

---

## 3. System Flowchart (End-to-End Staff Workflow)

```mermaid
flowchart TD
    Start([Launch Application]) --> InitDB["Initialize SQLite Database & Seed Sample Data"]
    InitDB --> StartServer["Start Embedded C# HTTP Server & Open Browser"]
    StartServer --> LoginScreen["Display Staff Login Screen"]
    LoginScreen --> ValidateCreds{"Valid Username & Password?"}
    ValidateCreds -- "No (Empty or Mismatch)" --> ShowLoginErr["Show Clear Validation / Auth Error"] --> LoginScreen
    ValidateCreds -- "Yes (PBKDF2 Verified)" --> CreateSession["Create Authenticated Session Cookie"]
    CreateSession --> Dashboard["Load Dashboard KPIs & Module Navigation"]

    Dashboard --> SelectMod{"Select Module"}
    SelectMod --> ModPatients["Patients: Add / Search / View / Edit / Delete"]
    SelectMod --> ModDoctors["Doctors & Departments: Manage Staff & Units"]
    SelectMod --> ModAppt["Appointments: Schedule / Update / Cancel"]
    SelectMod --> ModAdm["Admissions: Assign Ward / Discharge"]
    SelectMod --> ModBill["Billing: Charges / Payments / Balance"]
    SelectMod --> ModRep["Reports: Summaries / Print / Export CSV"]
    SelectMod --> Logout["Sign Out"]

    ModPatients --> ValidateInput{"Required Fields Valid?"}
    ModDoctors --> ValidateInput
    ModAppt --> ValidateInput
    ModAdm --> ValidateInput
    ModBill --> ValidateInput

    ValidateInput -- "No" --> FieldErr["Display Field-Level Error Messages"] --> Dashboard
    ValidateInput -- "Yes" --> SaveDB["Execute Parameterized SQLite Query"]
    SaveDB --> SuccessMsg["Show Confirmation Toast & Refresh Table"] --> Dashboard

    ModRep --> Dashboard
    Logout --> LoginScreen
```

---

## 4. Relational Database Entity-Relationship Diagram (ERD)

```mermaid
erDiagram
    USERS {
        INTEGER user_id PK
        TEXT username UK
        TEXT password_hash
        TEXT full_name
        TEXT role
        INTEGER is_active
        TEXT created_at
    }

    DEPARTMENTS {
        INTEGER department_id PK
        TEXT department_code UK
        TEXT name UK
        TEXT location
        TEXT phone
        TEXT head_doctor_name
        TEXT description
        TEXT created_at
    }

    DOCTORS {
        INTEGER doctor_id PK
        TEXT doctor_code UK
        TEXT full_name
        TEXT specialization
        INTEGER department_id FK
        TEXT phone
        TEXT email
        TEXT schedule_days
        TEXT status
        TEXT created_at
    }

    PATIENTS {
        INTEGER patient_id PK
        TEXT patient_code UK
        TEXT full_name
        TEXT date_of_birth
        TEXT gender
        TEXT blood_group
        TEXT phone
        TEXT email
        TEXT address
        TEXT emergency_contact
        TEXT registered_at
    }

    APPOINTMENTS {
        INTEGER appointment_id PK
        TEXT appointment_code UK
        INTEGER patient_id FK
        INTEGER doctor_id FK
        INTEGER department_id FK
        TEXT appointment_date
        TEXT appointment_time
        TEXT reason
        TEXT status
        TEXT notes
        TEXT created_at
    }

    ADMISSIONS {
        INTEGER admission_id PK
        TEXT admission_code UK
        INTEGER patient_id FK
        INTEGER doctor_id FK
        INTEGER department_id FK
        TEXT ward_room
        TEXT admission_date
        TEXT discharge_date
        TEXT diagnosis_summary
        TEXT status
        TEXT created_at
    }

    BILLING {
        INTEGER bill_id PK
        TEXT invoice_number UK
        INTEGER patient_id FK
        INTEGER appointment_id FK
        INTEGER admission_id FK
        TEXT service_description
        REAL service_charges
        REAL amount_paid
        TEXT payment_date
        TEXT payment_method
        TEXT status
        TEXT notes
        TEXT created_at
    }

    PAYMENT_TRANSACTIONS {
        INTEGER payment_id PK
        INTEGER bill_id FK
        REAL amount
        TEXT payment_date
        TEXT payment_method
        TEXT reference_note
        TEXT recorded_by
        TEXT created_at
    }

    DEPARTMENTS ||--o{ DOCTORS : "employs"
    DEPARTMENTS ||--o{ APPOINTMENTS : "hosts"
    DEPARTMENTS ||--o{ ADMISSIONS : "manages"
    PATIENTS ||--o{ APPOINTMENTS : "books"
    DOCTORS ||--o{ APPOINTMENTS : "conducts"
    PATIENTS ||--o{ ADMISSIONS : "admitted in"
    DOCTORS ||--o{ ADMISSIONS : "attends"
    PATIENTS ||--o{ BILLING : "billed via"
    APPOINTMENTS |o--o{ BILLING : "optional link"
    ADMISSIONS |o--o{ BILLING : "optional link"
    BILLING ||--o{ PAYMENT_TRANSACTIONS : "settled by"
```

### Table Relationship Summary

1. **`departments` -> `doctors` (One-to-Many)**: Each department (e.g., Pediatrics, Surgery, Laboratory) can have many doctors; each doctor belongs to one department (`ON DELETE RESTRICT`).
2. **`patients` -> `appointments` <- `doctors` (Many-to-One from both)**: Each appointment links one patient, one doctor, and one department.
3. **`patients` -> `admissions` <- `doctors` (Many-to-One from both)**: Each inpatient admission links a patient, attending doctor, and department with ward/room, admission date, and nullable discharge date.
4. **`patients` -> `billing` -> `payment_transactions` (One-to-Many -> One-to-Many)**: Each invoice belongs to a patient (and optionally links to an appointment or admission). Incremental payments are stored in `payment_transactions` (`ON DELETE CASCADE`), updating `amount_paid`, `payment_date`, and `status` (`Unpaid`, `Partial`, `Paid`).

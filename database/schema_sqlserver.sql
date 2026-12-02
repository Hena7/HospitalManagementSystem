-- ============================================================================
-- Hospital Management System (Educational Prototype) - SQL Server (T-SQL) Script
-- Equivalent relational schema & sample seed data for SQL Server deployments.
-- NOTE: All records below are 100% fictional sample data for academic use.
-- ============================================================================

IF DB_ID('HospitalManagementDB') IS NULL
BEGIN
    CREATE DATABASE HospitalManagementDB;
END
GO

USE HospitalManagementDB;
GO

IF OBJECT_ID('dbo.payment_transactions', 'U') IS NOT NULL DROP TABLE dbo.payment_transactions;
IF OBJECT_ID('dbo.billing', 'U') IS NOT NULL DROP TABLE dbo.billing;
IF OBJECT_ID('dbo.admissions', 'U') IS NOT NULL DROP TABLE dbo.admissions;
IF OBJECT_ID('dbo.appointments', 'U') IS NOT NULL DROP TABLE dbo.appointments;
IF OBJECT_ID('dbo.patients', 'U') IS NOT NULL DROP TABLE dbo.patients;
IF OBJECT_ID('dbo.doctors', 'U') IS NOT NULL DROP TABLE dbo.doctors;
IF OBJECT_ID('dbo.departments', 'U') IS NOT NULL DROP TABLE dbo.departments;
IF OBJECT_ID('dbo.users', 'U') IS NOT NULL DROP TABLE dbo.users;
GO

CREATE TABLE dbo.users (
    user_id       INT IDENTITY(1,1) PRIMARY KEY,
    username      NVARCHAR(60)  NOT NULL UNIQUE,
    password_hash NVARCHAR(256) NOT NULL,
    full_name     NVARCHAR(120) NOT NULL,
    role          NVARCHAR(40)  NOT NULL CHECK (role IN ('Administrator', 'Receptionist', 'Doctor', 'Billing Clerk')),
    is_active     BIT           NOT NULL DEFAULT 1,
    created_at    DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME()
);

CREATE TABLE dbo.departments (
    department_id    INT IDENTITY(1,1) PRIMARY KEY,
    department_code  NVARCHAR(30)  NOT NULL UNIQUE,
    name             NVARCHAR(100) NOT NULL UNIQUE,
    location         NVARCHAR(120) NOT NULL,
    phone            NVARCHAR(30)  NOT NULL,
    head_doctor_name NVARCHAR(120) NOT NULL DEFAULT '',
    description      NVARCHAR(400) NOT NULL DEFAULT '',
    created_at       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME()
);

CREATE TABLE dbo.doctors (
    doctor_id      INT IDENTITY(1,1) PRIMARY KEY,
    doctor_code    NVARCHAR(30)  NOT NULL UNIQUE,
    full_name      NVARCHAR(120) NOT NULL,
    specialization NVARCHAR(120) NOT NULL,
    department_id  INT           NOT NULL REFERENCES dbo.departments(department_id),
    phone          NVARCHAR(30)  NOT NULL,
    email          NVARCHAR(120) NOT NULL,
    schedule_days  NVARCHAR(120) NOT NULL,
    status         NVARCHAR(20)  NOT NULL DEFAULT 'Active' CHECK (status IN ('Active', 'On Leave', 'Inactive')),
    created_at     DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME()
);

CREATE TABLE dbo.patients (
    patient_id        INT IDENTITY(1,1) PRIMARY KEY,
    patient_code      NVARCHAR(30)  NOT NULL UNIQUE,
    full_name         NVARCHAR(120) NOT NULL,
    date_of_birth     DATE          NOT NULL,
    gender            NVARCHAR(15)  NOT NULL CHECK (gender IN ('Male', 'Female', 'Other')),
    blood_group       NVARCHAR(10)  NOT NULL DEFAULT 'Unknown' CHECK (blood_group IN ('A+','A-','B+','B-','AB+','AB-','O+','O-','Unknown')),
    phone             NVARCHAR(30)  NOT NULL,
    email             NVARCHAR(120) NOT NULL DEFAULT '',
    address           NVARCHAR(240) NOT NULL,
    emergency_contact NVARCHAR(150) NOT NULL,
    registered_at     DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME()
);

CREATE TABLE dbo.appointments (
    appointment_id   INT IDENTITY(1,1) PRIMARY KEY,
    appointment_code NVARCHAR(30)  NOT NULL UNIQUE,
    patient_id       INT           NOT NULL REFERENCES dbo.patients(patient_id),
    doctor_id        INT           NOT NULL REFERENCES dbo.doctors(doctor_id),
    department_id    INT           NOT NULL REFERENCES dbo.departments(department_id),
    appointment_date DATE          NOT NULL,
    appointment_time NVARCHAR(10)  NOT NULL,
    reason           NVARCHAR(250) NOT NULL,
    status           NVARCHAR(20)  NOT NULL DEFAULT 'Scheduled' CHECK (status IN ('Scheduled', 'Completed', 'Cancelled')),
    notes            NVARCHAR(400) NOT NULL DEFAULT '',
    created_at       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME()
);

CREATE TABLE dbo.admissions (
    admission_id      INT IDENTITY(1,1) PRIMARY KEY,
    admission_code    NVARCHAR(30)  NOT NULL UNIQUE,
    patient_id        INT           NOT NULL REFERENCES dbo.patients(patient_id),
    doctor_id         INT           NOT NULL REFERENCES dbo.doctors(doctor_id),
    department_id     INT           NOT NULL REFERENCES dbo.departments(department_id),
    ward_room         NVARCHAR(100) NOT NULL,
    admission_date    DATE          NOT NULL,
    discharge_date    DATE          NULL,
    diagnosis_summary NVARCHAR(300) NOT NULL,
    status            NVARCHAR(20)  NOT NULL DEFAULT 'Admitted' CHECK (status IN ('Admitted', 'Discharged')),
    created_at        DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME()
);

CREATE TABLE dbo.billing (
    bill_id             INT IDENTITY(1,1) PRIMARY KEY,
    invoice_number      NVARCHAR(30)   NOT NULL UNIQUE,
    patient_id          INT            NOT NULL REFERENCES dbo.patients(patient_id),
    appointment_id      INT            NULL REFERENCES dbo.appointments(appointment_id),
    admission_id        INT            NULL REFERENCES dbo.admissions(admission_id),
    service_description NVARCHAR(250)  NOT NULL,
    service_charges     DECIMAL(12, 2) NOT NULL CHECK (service_charges > 0),
    amount_paid         DECIMAL(12, 2) NOT NULL DEFAULT 0 CHECK (amount_paid >= 0),
    outstanding_balance AS (CASE WHEN service_charges - amount_paid < 0 THEN 0 ELSE service_charges - amount_paid END),
    payment_date        DATE           NULL,
    payment_method      NVARCHAR(30)   NOT NULL DEFAULT 'Pending' CHECK (payment_method IN ('Pending', 'Cash', 'Card', 'Bank Transfer', 'Insurance')),
    status              NVARCHAR(20)   NOT NULL DEFAULT 'Unpaid' CHECK (status IN ('Unpaid', 'Partial', 'Paid')),
    notes               NVARCHAR(400)  NOT NULL DEFAULT '',
    created_at          DATETIME2      NOT NULL DEFAULT SYSUTCDATETIME()
);

CREATE TABLE dbo.payment_transactions (
    payment_id     INT IDENTITY(1,1) PRIMARY KEY,
    bill_id        INT            NOT NULL REFERENCES dbo.billing(bill_id) ON DELETE CASCADE,
    amount         DECIMAL(12, 2) NOT NULL CHECK (amount > 0),
    payment_date   DATE           NOT NULL,
    payment_method NVARCHAR(30)   NOT NULL CHECK (payment_method IN ('Cash', 'Card', 'Bank Transfer', 'Insurance')),
    reference_note NVARCHAR(200)  NOT NULL DEFAULT '',
    recorded_by    NVARCHAR(120)  NOT NULL DEFAULT 'System',
    created_at     DATETIME2      NOT NULL DEFAULT SYSUTCDATETIME()
);
GO

INSERT INTO dbo.users (username, password_hash, full_name, role, is_active) VALUES
('admin',     'PBKDF2$100000$yWraiRk/FspvGkQ4kBkJ/A==$K7+azT6YSHaD3/hQSwTyri4rfVqB550EaeUTWcQ3cm8=', 'Dr. Selamawit Tesfaye', 'Administrator', 1),
('reception', 'PBKDF2$100000$Mm4jz0Z9Y1AJuB/ncluEqQ==$Q+plJkWzerIKTdR4tIrvs4BUvAqwgS58r2JW2deJ+bo=', 'Dawit Gebremariam',     'Receptionist',  1),
('billing',   'PBKDF2$100000$XvHFVjSD0EGvX1xxY9szPQ==$+rINLsSOSfmlFxLbnjoM7+NZSZ+CrKtOtmaoVIwfH5w=', 'Mekdes Alemu',          'Billing Clerk', 1);

INSERT INTO dbo.departments (department_code, name, location, phone, head_doctor_name, description) VALUES
('DEPT-PED', 'Pediatrics',         'Building A - Floor 2',      '555-0101', 'Dr. Tigist Hailu',       'Comprehensive medical care for infants, children, and adolescents.'),
('DEPT-SUR', 'Surgery',            'Building B - Floor 3',      '555-0102', 'Dr. Tewodros Assefa',    'General, minimally invasive, and inpatient surgical procedures.'),
('DEPT-LAB', 'Laboratory',         'Building C - Ground Floor', '555-0103', 'Dr. Rahel Girmay',       'Clinical pathology, hematology, microbiology, and diagnostic lab testing.'),
('DEPT-CAR', 'Cardiology',         'Building A - Floor 4',      '555-0104', 'Dr. Yohannes Tadesse',   'Diagnosis and treatment of cardiovascular conditions and ECG monitoring.'),
('DEPT-EMR', 'Emergency Medicine', 'Building B - Ground Floor', '555-0105', 'Dr. Kidist Mekonnen',    '24/7 acute care, trauma stabilization, and urgent triage services.'),
('DEPT-RAD', 'Radiology',          'Building C - Floor 1',      '555-0106', 'Dr. Abrham Gebremedhin', 'Digital X-ray, ultrasound, CT, and MRI diagnostic imaging.');
GO

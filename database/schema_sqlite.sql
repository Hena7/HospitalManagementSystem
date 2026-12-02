-- ============================================================================
-- Hospital Management System (Educational Prototype) - SQLite Schema & Seed
-- NOTE: All records below are 100% fictional sample data for academic use.
-- ============================================================================

PRAGMA foreign_keys = ON;

CREATE TABLE IF NOT EXISTS users (
    user_id       INTEGER PRIMARY KEY AUTOINCREMENT,
    username      TEXT NOT NULL UNIQUE COLLATE NOCASE,
    password_hash TEXT NOT NULL,
    full_name     TEXT NOT NULL,
    role          TEXT NOT NULL CHECK (role IN ('Administrator', 'Receptionist', 'Doctor', 'Billing Clerk')),
    is_active     INTEGER NOT NULL DEFAULT 1 CHECK (is_active IN (0, 1)),
    created_at    TEXT NOT NULL DEFAULT (datetime('now'))
);

CREATE TABLE IF NOT EXISTS departments (
    department_id    INTEGER PRIMARY KEY AUTOINCREMENT,
    department_code  TEXT NOT NULL UNIQUE COLLATE NOCASE,
    name             TEXT NOT NULL UNIQUE COLLATE NOCASE,
    location         TEXT NOT NULL,
    phone            TEXT NOT NULL,
    head_doctor_name TEXT NOT NULL DEFAULT '',
    description      TEXT NOT NULL DEFAULT '',
    created_at       TEXT NOT NULL DEFAULT (datetime('now'))
);

CREATE TABLE IF NOT EXISTS doctors (
    doctor_id      INTEGER PRIMARY KEY AUTOINCREMENT,
    doctor_code    TEXT NOT NULL UNIQUE COLLATE NOCASE,
    full_name      TEXT NOT NULL,
    specialization TEXT NOT NULL,
    department_id  INTEGER NOT NULL,
    phone          TEXT NOT NULL,
    email          TEXT NOT NULL,
    schedule_days  TEXT NOT NULL,
    status         TEXT NOT NULL DEFAULT 'Active' CHECK (status IN ('Active', 'On Leave', 'Inactive')),
    created_at     TEXT NOT NULL DEFAULT (datetime('now')),
    FOREIGN KEY (department_id) REFERENCES departments(department_id) ON DELETE RESTRICT
);

CREATE TABLE IF NOT EXISTS patients (
    patient_id        INTEGER PRIMARY KEY AUTOINCREMENT,
    patient_code      TEXT NOT NULL UNIQUE COLLATE NOCASE,
    full_name         TEXT NOT NULL,
    date_of_birth     TEXT NOT NULL,
    gender            TEXT NOT NULL CHECK (gender IN ('Male', 'Female', 'Other')),
    blood_group       TEXT NOT NULL DEFAULT 'Unknown' CHECK (blood_group IN ('A+','A-','B+','B-','AB+','AB-','O+','O-','Unknown')),
    phone             TEXT NOT NULL,
    email             TEXT NOT NULL DEFAULT '',
    address           TEXT NOT NULL,
    emergency_contact TEXT NOT NULL,
    registered_at     TEXT NOT NULL DEFAULT (datetime('now'))
);

CREATE TABLE IF NOT EXISTS appointments (
    appointment_id   INTEGER PRIMARY KEY AUTOINCREMENT,
    appointment_code TEXT NOT NULL UNIQUE COLLATE NOCASE,
    patient_id       INTEGER NOT NULL,
    doctor_id        INTEGER NOT NULL,
    department_id    INTEGER NOT NULL,
    appointment_date TEXT NOT NULL,
    appointment_time TEXT NOT NULL,
    reason           TEXT NOT NULL,
    status           TEXT NOT NULL DEFAULT 'Scheduled' CHECK (status IN ('Scheduled', 'Completed', 'Cancelled')),
    notes            TEXT NOT NULL DEFAULT '',
    created_at       TEXT NOT NULL DEFAULT (datetime('now')),
    FOREIGN KEY (patient_id) REFERENCES patients(patient_id) ON DELETE RESTRICT,
    FOREIGN KEY (doctor_id) REFERENCES doctors(doctor_id) ON DELETE RESTRICT,
    FOREIGN KEY (department_id) REFERENCES departments(department_id) ON DELETE RESTRICT
);

CREATE TABLE IF NOT EXISTS admissions (
    admission_id      INTEGER PRIMARY KEY AUTOINCREMENT,
    admission_code    TEXT NOT NULL UNIQUE COLLATE NOCASE,
    patient_id        INTEGER NOT NULL,
    doctor_id         INTEGER NOT NULL,
    department_id     INTEGER NOT NULL,
    ward_room         TEXT NOT NULL,
    admission_date    TEXT NOT NULL,
    discharge_date    TEXT,
    diagnosis_summary TEXT NOT NULL,
    status            TEXT NOT NULL DEFAULT 'Admitted' CHECK (status IN ('Admitted', 'Discharged')),
    created_at        TEXT NOT NULL DEFAULT (datetime('now')),
    FOREIGN KEY (patient_id) REFERENCES patients(patient_id) ON DELETE RESTRICT,
    FOREIGN KEY (doctor_id) REFERENCES doctors(doctor_id) ON DELETE RESTRICT,
    FOREIGN KEY (department_id) REFERENCES departments(department_id) ON DELETE RESTRICT
);

CREATE TABLE IF NOT EXISTS billing (
    bill_id             INTEGER PRIMARY KEY AUTOINCREMENT,
    invoice_number      TEXT NOT NULL UNIQUE COLLATE NOCASE,
    patient_id          INTEGER NOT NULL,
    appointment_id      INTEGER,
    admission_id        INTEGER,
    service_description TEXT NOT NULL,
    service_charges     REAL NOT NULL CHECK (service_charges > 0),
    amount_paid         REAL NOT NULL DEFAULT 0 CHECK (amount_paid >= 0),
    payment_date        TEXT,
    payment_method      TEXT NOT NULL DEFAULT 'Pending' CHECK (payment_method IN ('Pending', 'Cash', 'Card', 'Bank Transfer', 'Insurance')),
    status              TEXT NOT NULL DEFAULT 'Unpaid' CHECK (status IN ('Unpaid', 'Partial', 'Paid')),
    notes               TEXT NOT NULL DEFAULT '',
    created_at          TEXT NOT NULL DEFAULT (datetime('now')),
    FOREIGN KEY (patient_id) REFERENCES patients(patient_id) ON DELETE RESTRICT,
    FOREIGN KEY (appointment_id) REFERENCES appointments(appointment_id) ON DELETE SET NULL,
    FOREIGN KEY (admission_id) REFERENCES admissions(admission_id) ON DELETE SET NULL
);

CREATE TABLE IF NOT EXISTS payment_transactions (
    payment_id     INTEGER PRIMARY KEY AUTOINCREMENT,
    bill_id        INTEGER NOT NULL,
    amount         REAL NOT NULL CHECK (amount > 0),
    payment_date   TEXT NOT NULL,
    payment_method TEXT NOT NULL CHECK (payment_method IN ('Cash', 'Card', 'Bank Transfer', 'Insurance')),
    reference_note TEXT NOT NULL DEFAULT '',
    recorded_by    TEXT NOT NULL DEFAULT 'System',
    created_at     TEXT NOT NULL DEFAULT (datetime('now')),
    FOREIGN KEY (bill_id) REFERENCES billing(bill_id) ON DELETE CASCADE
);

-- Indexes for fast searching and lookups
CREATE INDEX IF NOT EXISTS idx_patients_name ON patients(full_name);
CREATE INDEX IF NOT EXISTS idx_doctors_dept ON doctors(department_id);
CREATE INDEX IF NOT EXISTS idx_appointments_date ON appointments(appointment_date, status);
CREATE INDEX IF NOT EXISTS idx_admissions_status ON admissions(status);
CREATE INDEX IF NOT EXISTS idx_billing_patient ON billing(patient_id, status);

-- ============================================================================
-- Seed Users (Passwords: admin=Admin@123, reception=Staff@123, billing=Pay@123)
-- ============================================================================
INSERT OR IGNORE INTO users (user_id, username, password_hash, full_name, role, is_active) VALUES
(1, 'admin',     'PBKDF2$100000$yWraiRk/FspvGkQ4kBkJ/A==$K7+azT6YSHaD3/hQSwTyri4rfVqB550EaeUTWcQ3cm8=', 'Dr. Selamawit Tesfaye', 'Administrator', 1),
(2, 'reception', 'PBKDF2$100000$Mm4jz0Z9Y1AJuB/ncluEqQ==$Q+plJkWzerIKTdR4tIrvs4BUvAqwgS58r2JW2deJ+bo=', 'Dawit Gebremariam',     'Receptionist',  1),
(3, 'billing',   'PBKDF2$100000$XvHFVjSD0EGvX1xxY9szPQ==$+rINLsSOSfmlFxLbnjoM7+NZSZ+CrKtOtmaoVIwfH5w=', 'Mekdes Alemu',          'Billing Clerk', 1);

-- ============================================================================
-- Seed Departments
-- ============================================================================
INSERT OR IGNORE INTO departments (department_id, department_code, name, location, phone, head_doctor_name, description) VALUES
(1, 'DEPT-PED', 'Pediatrics',         'Building A - Floor 2',      '555-0101', 'Dr. Tigist Hailu',        'Comprehensive medical care for infants, children, and adolescents.'),
(2, 'DEPT-SUR', 'Surgery',            'Building B - Floor 3',      '555-0102', 'Dr. Tewodros Assefa',     'General, minimally invasive, and inpatient surgical procedures.'),
(3, 'DEPT-LAB', 'Laboratory',         'Building C - Ground Floor', '555-0103', 'Dr. Rahel Girmay',        'Clinical pathology, hematology, microbiology, and diagnostic lab testing.'),
(4, 'DEPT-CAR', 'Cardiology',         'Building A - Floor 4',      '555-0104', 'Dr. Yohannes Tadesse',    'Diagnosis and treatment of cardiovascular conditions and ECG monitoring.'),
(5, 'DEPT-EMR', 'Emergency Medicine', 'Building B - Ground Floor', '555-0105', 'Dr. Kidist Mekonnen',     '24/7 acute care, trauma stabilization, and urgent triage services.'),
(6, 'DEPT-RAD', 'Radiology',          'Building C - Floor 1',      '555-0106', 'Dr. Abrham Gebremedhin',  'Digital X-ray, ultrasound, CT, and MRI diagnostic imaging.');

-- ============================================================================
-- Seed Doctors
-- ============================================================================
INSERT OR IGNORE INTO doctors (doctor_id, doctor_code, full_name, specialization, department_id, phone, email, schedule_days, status) VALUES
(1, 'DOC-1001', 'Dr. Tigist Hailu',       'Pediatrician',            1, '555-0201', 't.hailu@selihom-demo.org',       'Mon-Fri 08:30-16:30', 'Active'),
(2, 'DOC-1002', 'Dr. Berhane Kahsay',     'Pediatric Pulmonologist', 1, '555-0202', 'b.kahsay@selihom-demo.org',      'Tue-Sat 09:00-17:00', 'Active'),
(3, 'DOC-1003', 'Dr. Tewodros Assefa',    'General Surgeon',         2, '555-0203', 't.assefa@selihom-demo.org',      'Mon-Fri 07:30-15:30', 'Active'),
(4, 'DOC-1004', 'Dr. Rahel Girmay',       'Clinical Pathologist',    3, '555-0204', 'r.girmay@selihom-demo.org',      'Mon-Fri 08:00-16:00', 'Active'),
(5, 'DOC-1005', 'Dr. Yohannes Tadesse',   'Cardiologist',            4, '555-0205', 'y.tadesse@selihom-demo.org',     'Mon-Thu 09:00-17:30', 'Active'),
(6, 'DOC-1006', 'Dr. Kidist Mekonnen',    'Emergency Physician',     5, '555-0206', 'k.mekonnen@selihom-demo.org',    'Rotating 12h Shifts', 'Active'),
(7, 'DOC-1007', 'Dr. Abrham Gebremedhin', 'Diagnostic Radiologist',  6, '555-0207', 'a.gebremedhin@selihom-demo.org', 'Mon-Fri 08:00-16:00', 'Active'),
(8, 'DOC-1008', 'Dr. Bethlehem Kebede',   'Orthopedic Surgeon',      2, '555-0208', 'b.kebede@selihom-demo.org',      'Wed-Sun 08:30-16:30', 'On Leave');

-- ============================================================================
-- Seed Patients (Fictional Sample Records Only)
-- ============================================================================
INSERT OR IGNORE INTO patients (patient_id, patient_code, full_name, date_of_birth, gender, blood_group, phone, email, address, emergency_contact) VALUES
(1,  'PAT-1001', 'Amanuel Desta',    '1988-04-12', 'Male',   'O+',  '555-0301', 'amanuel.desta@example.test',   '142 Maple Street, Selihom',     'Genet Desta (555-0401)'),
(2,  'PAT-1002', 'Hiwot Tsegaye',    '1995-09-23', 'Female', 'A+',  '555-0302', 'hiwot.tsegaye@example.test',   '78 Cedar Avenue, Selihom',      'Mulugeta Tsegaye (555-0402)'),
(3,  'PAT-1003', 'Biniam Haile',     '2018-02-14', 'Male',   'B+',  '555-0303', 'haile.family@example.test',    '210 Birch Lane, Selihom',       'Tsion Haile (555-0403)'),
(4,  'PAT-1004', 'Meron Worku',      '1974-11-05', 'Female', 'AB+', '555-0304', 'meron.worku@example.test',     '19 Elm Court, Selihom',         'Girma Worku (555-0404)'),
(5,  'PAT-1005', 'Getachew Bekele',  '1963-06-30', 'Male',   'A-',  '555-0305', 'getachew.b@example.test',      '505 Pinecrest Blvd, Selihom',   'Almaz Bekele (555-0405)'),
(6,  'PAT-1006', 'Saron Kiros',      '2014-07-19', 'Female', 'O-',  '555-0306', 'kiros.home@example.test',      '88 Willow Way, Selihom',        'Haftom Kiros (555-0406)'),
(7,  'PAT-1007', 'Natnael Solomon',  '1991-01-28', 'Male',   'B-',  '555-0307', 'natnael.solomon@example.test', '331 Sycamore Rd, Selihom',      'Freweyni Solomon (555-0407)'),
(8,  'PAT-1008', 'Eyerusalem Abebe', '1982-12-09', 'Female', 'O+',  '555-0308', 'eyerusalem.a@example.test',    '64 Riverbend Dr, Selihom',      'Sisay Abebe (555-0408)'),
(9,  'PAT-1009', 'Robel Negash',     '2003-03-17', 'Male',   'AB-', '555-0309', 'robel.n@example.test',         '912 Summit Terrace, Selihom',   'Tesfay Negash (555-0409)'),
(10, 'PAT-1010', 'Semhar Berhe',     '1979-08-03', 'Female', 'A+',  '555-0310', 'semhar.b@example.test',        '47 Meadowbrook Pl, Selihom',    'Araya Berhe (555-0410)');

-- ============================================================================
-- Seed Appointments
-- ============================================================================
INSERT OR IGNORE INTO appointments (appointment_id, appointment_code, patient_id, doctor_id, department_id, appointment_date, appointment_time, reason, status, notes) VALUES
(1, 'APT-2001', 3,  1, 1, '2026-12-01', '09:30', 'Routine pediatric wellness checkup',       'Completed', 'Growth metrics recorded; follow-up in 6 months.'),
(2, 'APT-2002', 5,  5, 4, '2026-12-01', '11:00', 'Cardiology ECG and blood pressure review', 'Scheduled', 'Bring current medication list.'),
(3, 'APT-2003', 2,  4, 3, '2026-12-02', '08:45', 'Complete blood count and lipid panel',     'Scheduled', 'Patient instructed to fast 8 hours.'),
(4, 'APT-2004', 1,  3, 2, '2026-12-02', '14:00', 'Post-operative wound assessment',          'Scheduled', 'Check healing progress after minor procedure.'),
(5, 'APT-2005', 6,  2, 1, '2026-12-03', '10:15', 'Pediatric respiratory allergy consultation', 'Scheduled', 'Mild seasonal wheezing reported.'),
(6, 'APT-2006', 7,  7, 6, '2026-11-29', '15:30', 'Shoulder X-ray imaging evaluation',        'Completed', 'No fracture observed; physical therapy advised.'),
(7, 'APT-2007', 9,  5, 4, '2026-11-30', '13:00', 'Sports physical cardiovascular screening', 'Cancelled', 'Patient requested reschedule for next week.'),
(8, 'APT-2008', 10, 4, 3, '2026-12-03', '09:00', 'Thyroid function blood work',              'Scheduled', 'Morning laboratory draw scheduled.');

-- ============================================================================
-- Seed Admissions
-- ============================================================================
INSERT OR IGNORE INTO admissions (admission_id, admission_code, patient_id, doctor_id, department_id, ward_room, admission_date, discharge_date, diagnosis_summary, status) VALUES
(1, 'ADM-3001', 4, 5, 4, 'Cardiac Ward - Room 402',    '2026-11-28', NULL,         'Hypertensive episode under telemetry observation', 'Admitted'),
(2, 'ADM-3002', 8, 3, 2, 'Surgical Ward B - Room 308', '2026-11-29', NULL,         'Laparoscopic appendectomy recovery',               'Admitted'),
(3, 'ADM-3003', 3, 1, 1, 'Pediatrics Wing - Room 205', '2026-11-30', NULL,         'Acute dehydration observation and IV fluids',      'Admitted'),
(4, 'ADM-3004', 1, 3, 2, 'Surgical Ward A - Room 301', '2026-11-20', '2026-11-24', 'Elective hernia repair; recovery stable',          'Discharged'),
(5, 'ADM-3005', 5, 6, 5, 'Observation Unit - Bed 04',  '2026-11-18', '2026-11-19', 'Acute dizziness evaluation; cleared for outpatient', 'Discharged'),
(6, 'ADM-3006', 7, 6, 5, 'Emergency Short Stay - Bed 2', '2026-11-25', '2026-11-26', 'Minor trauma sprain stabilization',               'Discharged');

-- ============================================================================
-- Seed Billing & Payment Transactions
-- ============================================================================
INSERT OR IGNORE INTO billing (bill_id, invoice_number, patient_id, appointment_id, admission_id, service_description, service_charges, amount_paid, payment_date, payment_method, status, notes) VALUES
(1, 'INV-5001', 1, 4,    4,    'Surgical Ward Stay & Procedure Fee',       2450.00, 2450.00, '2026-11-24', 'Insurance',     'Paid',    'Settled upon discharge.'),
(2, 'INV-5002', 3, 1,    NULL, 'Pediatric Consultation & Screening',        140.00,  140.00, '2026-12-01', 'Card',          'Paid',    'Paid at reception desk.'),
(3, 'INV-5003', 4, NULL, 1,    'Cardiac Monitoring & Inpatient Deposit',   1850.00,  900.00, '2026-11-29', 'Card',          'Partial', 'Initial deposit paid; remainder due at discharge.'),
(4, 'INV-5004', 8, NULL, 2,    'Surgical Procedure & Ward Room Charges',   3200.00, 1500.00, '2026-11-30', 'Bank Transfer', 'Partial', 'Installment payment received.'),
(5, 'INV-5005', 5, NULL, 5,    'Emergency Triage & Diagnostic Panel',       620.00,  620.00, '2026-11-19', 'Cash',          'Paid',    'Full cash receipt issued.'),
(6, 'INV-5006', 7, 6,    6,    'Radiology X-Ray & Stabilization Fee',       410.00,    0.00, NULL,         'Pending',       'Unpaid',  'Awaiting insurance pre-authorization.'),
(7, 'INV-5007', 2, 3,    NULL, 'Laboratory Blood Panel Pre-Booking',        185.00,    0.00, NULL,         'Pending',       'Unpaid',  'Due on appointment check-in.');

INSERT OR IGNORE INTO payment_transactions (payment_id, bill_id, amount, payment_date, payment_method, reference_note, recorded_by) VALUES
(1, 1, 2450.00, '2026-11-24', 'Insurance',     'Claim #INS-88412',  'Mekdes Alemu'),
(2, 2,  140.00, '2026-12-01', 'Card',          'POS Terminal #02',  'Dawit Gebremariam'),
(3, 3,  900.00, '2026-11-29', 'Card',          'Admission deposit', 'Mekdes Alemu'),
(4, 4, 1500.00, '2026-11-30', 'Bank Transfer', 'Ref #TRF-90211',    'Mekdes Alemu'),
(5, 5,  620.00, '2026-11-19', 'Cash',          'Receipt #CSH-109',  'Mekdes Alemu');

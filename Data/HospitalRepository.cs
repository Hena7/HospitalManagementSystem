using System.Globalization;
using HospitalManagementSystem.Models;

namespace HospitalManagementSystem.Data;

/// <summary>
/// Data access and business validation layer for the Hospital Management System.
/// Uses parameterized SQLite queries and enforces referential integrity.
/// </summary>
public sealed class HospitalRepository
{
    private readonly SqliteDb _db;
    private readonly object _writeLock = new();

    public string DatabasePath => _db.DatabasePath;

    public HospitalRepository(string? databasePath = null)
    {
        string resolvedPath = string.IsNullOrWhiteSpace(databasePath)
            ? ResolveDefaultDatabasePath()
            : Path.GetFullPath(databasePath);

        _db = new SqliteDb(resolvedPath);
        EnsureInitialized();
    }

    public static string ResolveDefaultDatabasePath()
    {
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                string directDb = Path.Combine(dir.FullName, "database", "hospital.db");
                if (File.Exists(directDb) || File.Exists(Path.Combine(dir.FullName, "database", "schema_sqlite.sql")))
                {
                    return directDb;
                }

                string subDb = Path.Combine(dir.FullName, "HospitalManagementSystem", "database", "hospital.db");
                if (File.Exists(subDb) || File.Exists(Path.Combine(dir.FullName, "HospitalManagementSystem", "database", "schema_sqlite.sql")))
                {
                    return subDb;
                }

                dir = dir.Parent;
            }
        }

        return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "database", "hospital.db"));
    }

    private void EnsureInitialized()
    {
        lock (_writeLock)
        {
            _db.ExecuteScript("PRAGMA journal_mode = WAL; PRAGMA foreign_keys = ON;");
            long tableCount = _db.ExecuteScalar<long>(
                "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'users';");

            if (tableCount == 0)
            {
                string schemaSql = LoadSchemaScript();
                _db.ExecuteScript(schemaSql);
            }
        }
    }

    private static string LoadSchemaScript()
    {
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                string candidate1 = Path.Combine(dir.FullName, "database", "schema_sqlite.sql");
                if (File.Exists(candidate1))
                {
                    return File.ReadAllText(candidate1);
                }

                string candidate2 = Path.Combine(dir.FullName, "HospitalManagementSystem", "database", "schema_sqlite.sql");
                if (File.Exists(candidate2))
                {
                    return File.ReadAllText(candidate2);
                }

                dir = dir.Parent;
            }
        }

        throw new FileNotFoundException("Could not locate database/schema_sqlite.sql to initialize the database.");
    }

    // =========================================================================
    // Authentication
    // =========================================================================

    public LoginResult Authenticate(string? username, string? password)
    {
        string user = (username ?? string.Empty).Trim();
        string pass = password ?? string.Empty;

        if (string.IsNullOrWhiteSpace(user) || string.IsNullOrEmpty(pass))
        {
            return new LoginResult(false, "Username and password are required.");
        }

        var row = _db.QuerySingle(
            """
            SELECT user_id, username, password_hash, full_name, role, is_active
            FROM users
            WHERE username = ?1;
            """,
            r => new
            {
                UserId = r.GetInt32(0),
                Username = r.GetString(1),
                PasswordHash = r.GetString(2),
                FullName = r.GetString(3),
                Role = r.GetString(4),
                IsActive = r.GetInt32(5) == 1
            },
            user);

        if (row is null || !row.IsActive || !PasswordHasher.Verify(pass, row.PasswordHash))
        {
            return new LoginResult(false, "Invalid username or password. Please try again.");
        }

        return new LoginResult(
            true,
            $"Login successful. Welcome back, {row.FullName}!",
            new UserSessionInfo(row.UserId, row.Username, row.FullName, row.Role));
    }

    // =========================================================================
    // Department Management
    // =========================================================================

    public List<DepartmentRecord> ListDepartments(string? search = null)
    {
        string term = BuildLikeFilter(search);
        return _db.Query(
            """
            SELECT d.department_id, d.department_code, d.name, d.location, d.phone,
                   d.head_doctor_name, d.description,
                   COUNT(doc.doctor_id) AS doctor_count,
                   d.created_at
            FROM departments d
            LEFT JOIN doctors doc ON doc.department_id = d.department_id
            WHERE (?1 = '' OR d.department_code LIKE ?1 ESCAPE '\'
                          OR d.name LIKE ?1 ESCAPE '\'
                          OR d.location LIKE ?1 ESCAPE '\'
                          OR d.head_doctor_name LIKE ?1 ESCAPE '\')
            GROUP BY d.department_id
            ORDER BY d.name ASC;
            """,
            MapDepartment,
            term);
    }

    public DepartmentRecord? GetDepartment(int id) =>
        _db.QuerySingle(
            """
            SELECT d.department_id, d.department_code, d.name, d.location, d.phone,
                   d.head_doctor_name, d.description,
                   COUNT(doc.doctor_id) AS doctor_count,
                   d.created_at
            FROM departments d
            LEFT JOIN doctors doc ON doc.department_id = d.department_id
            WHERE d.department_id = ?1
            GROUP BY d.department_id;
            """,
            MapDepartment,
            id);

    public DepartmentRecord CreateDepartment(DepartmentInput input)
    {
        var (code, name, location, phone, headDoctor, description) = ValidateDepartment(input, existingId: null);
        lock (_writeLock)
        {
            if (string.IsNullOrEmpty(code))
            {
                code = GenerateDepartmentCode(name);
            }

            long id = _db.ExecuteInsert(
                """
                INSERT INTO departments (department_code, name, location, phone, head_doctor_name, description)
                VALUES (?1, ?2, ?3, ?4, ?5, ?6);
                """,
                code, name, location, phone, headDoctor, description);

            return GetDepartment((int)id)!;
        }
    }

    public DepartmentRecord UpdateDepartment(int id, DepartmentInput input)
    {
        var existing = GetDepartment(id) ?? throw new NotFoundException($"Department #{id} was not found.");
        var (code, name, location, phone, headDoctor, description) = ValidateDepartment(input, existingId: id);
        if (string.IsNullOrEmpty(code))
        {
            code = existing.DepartmentCode;
        }

        lock (_writeLock)
        {
            _db.ExecuteNonQuery(
                """
                UPDATE departments
                SET department_code = ?1, name = ?2, location = ?3, phone = ?4,
                    head_doctor_name = ?5, description = ?6
                WHERE department_id = ?7;
                """,
                code, name, location, phone, headDoctor, description, id);
        }

        return GetDepartment(id)!;
    }

    public void DeleteDepartment(int id)
    {
        var dept = GetDepartment(id) ?? throw new NotFoundException($"Department #{id} was not found.");
        long doctorRefs = _db.ExecuteScalar<long>("SELECT COUNT(*) FROM doctors WHERE department_id = ?1;", id);
        long apptRefs = _db.ExecuteScalar<long>("SELECT COUNT(*) FROM appointments WHERE department_id = ?1;", id);
        long admRefs = _db.ExecuteScalar<long>("SELECT COUNT(*) FROM admissions WHERE department_id = ?1;", id);

        if (doctorRefs > 0 || apptRefs > 0 || admRefs > 0)
        {
            throw new ConflictException(
                $"Cannot delete department '{dept.Name}' because it has {doctorRefs} doctor(s), {apptRefs} appointment(s), and {admRefs} admission(s) assigned.");
        }

        lock (_writeLock)
        {
            _db.ExecuteNonQuery("DELETE FROM departments WHERE department_id = ?1;", id);
        }
    }

    private (string code, string name, string location, string phone, string headDoctor, string description)
        ValidateDepartment(DepartmentInput input, int? existingId)
    {
        var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string code = InputValidator.OptionalText(input.DepartmentCode, 30).ToUpperInvariant();
        string name = InputValidator.RequireText(input.Name, "name", "Department name", errors, 2, 100);
        string location = InputValidator.RequireText(input.Location, "location", "Location / Floor", errors, 2, 120);
        string phone = InputValidator.RequirePhone(input.Phone, "phone", "Department phone", errors);
        string headDoctor = InputValidator.OptionalText(input.HeadDoctorName, 120);
        string description = InputValidator.OptionalText(input.Description, 400);

        if (!string.IsNullOrEmpty(name))
        {
            long dupName = _db.ExecuteScalar<long>(
                "SELECT COUNT(*) FROM departments WHERE LOWER(name) = LOWER(?1) AND department_id != ?2;",
                name, existingId ?? -1);
            if (dupName > 0)
            {
                errors["name"] = $"Department '{name}' already exists.";
            }
        }

        if (!string.IsNullOrEmpty(code))
        {
            long dupCode = _db.ExecuteScalar<long>(
                "SELECT COUNT(*) FROM departments WHERE LOWER(department_code) = LOWER(?1) AND department_id != ?2;",
                code, existingId ?? -1);
            if (dupCode > 0)
            {
                errors["departmentCode"] = $"Department code '{code}' is already in use.";
            }
        }

        InputValidator.ThrowIfAny(errors);
        return (code, name, location, phone, headDoctor, description);
    }

    private string GenerateDepartmentCode(string name)
    {
        string prefix = new string(name.Where(char.IsLetter).Take(3).ToArray()).ToUpperInvariant();
        if (prefix.Length < 3) prefix = prefix.PadRight(3, 'X');
        string candidate = $"DEPT-{prefix}";
        int suffix = 1;
        while (_db.ExecuteScalar<long>("SELECT COUNT(*) FROM departments WHERE LOWER(department_code) = LOWER(?1);", candidate) > 0)
        {
            candidate = $"DEPT-{prefix}{suffix++}";
        }
        return candidate;
    }

    // =========================================================================
    // Doctor Management
    // =========================================================================

    public List<DoctorRecord> ListDoctors(string? search = null, int? departmentId = null, string? status = null)
    {
        string term = BuildLikeFilter(search);
        string statusFilter = (status ?? string.Empty).Trim();
        return _db.Query(
            """
            SELECT d.doctor_id, d.doctor_code, d.full_name, d.specialization,
                   d.department_id, dept.name AS department_name,
                   d.phone, d.email, d.schedule_days, d.status, d.created_at
            FROM doctors d
            INNER JOIN departments dept ON dept.department_id = d.department_id
            WHERE (?1 = '' OR d.doctor_code LIKE ?1 ESCAPE '\'
                          OR d.full_name LIKE ?1 ESCAPE '\'
                          OR d.specialization LIKE ?1 ESCAPE '\'
                          OR dept.name LIKE ?1 ESCAPE '\'
                          OR d.phone LIKE ?1 ESCAPE '\'
                          OR d.email LIKE ?1 ESCAPE '\')
              AND (?2 = 0 OR d.department_id = ?2)
              AND (?3 = '' OR LOWER(d.status) = LOWER(?3))
            ORDER BY d.full_name ASC;
            """,
            MapDoctor,
            term, departmentId ?? 0, statusFilter);
    }

    public DoctorRecord? GetDoctor(int id) =>
        _db.QuerySingle(
            """
            SELECT d.doctor_id, d.doctor_code, d.full_name, d.specialization,
                   d.department_id, dept.name AS department_name,
                   d.phone, d.email, d.schedule_days, d.status, d.created_at
            FROM doctors d
            INNER JOIN departments dept ON dept.department_id = d.department_id
            WHERE d.doctor_id = ?1;
            """,
            MapDoctor,
            id);

    public DoctorRecord CreateDoctor(DoctorInput input)
    {
        var v = ValidateDoctor(input, existingId: null);
        lock (_writeLock)
        {
            string code = string.IsNullOrEmpty(v.Code) ? GenerateSequenceCode("doctors", "doctor_id", "DOC-", 1001) : v.Code;
            long id = _db.ExecuteInsert(
                """
                INSERT INTO doctors (doctor_code, full_name, specialization, department_id, phone, email, schedule_days, status)
                VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8);
                """,
                code, v.FullName, v.Specialization, v.DepartmentId, v.Phone, v.Email, v.ScheduleDays, v.Status);

            return GetDoctor((int)id)!;
        }
    }

    public DoctorRecord UpdateDoctor(int id, DoctorInput input)
    {
        var existing = GetDoctor(id) ?? throw new NotFoundException($"Doctor #{id} was not found.");
        var v = ValidateDoctor(input, existingId: id);
        string code = string.IsNullOrEmpty(v.Code) ? existing.DoctorCode : v.Code;

        lock (_writeLock)
        {
            _db.ExecuteNonQuery(
                """
                UPDATE doctors
                SET doctor_code = ?1, full_name = ?2, specialization = ?3, department_id = ?4,
                    phone = ?5, email = ?6, schedule_days = ?7, status = ?8
                WHERE doctor_id = ?9;
                """,
                code, v.FullName, v.Specialization, v.DepartmentId, v.Phone, v.Email, v.ScheduleDays, v.Status, id);
        }

        return GetDoctor(id)!;
    }

    public void DeleteDoctor(int id)
    {
        var doctor = GetDoctor(id) ?? throw new NotFoundException($"Doctor #{id} was not found.");
        long apptRefs = _db.ExecuteScalar<long>("SELECT COUNT(*) FROM appointments WHERE doctor_id = ?1;", id);
        long admRefs = _db.ExecuteScalar<long>("SELECT COUNT(*) FROM admissions WHERE doctor_id = ?1;", id);

        if (apptRefs > 0 || admRefs > 0)
        {
            throw new ConflictException(
                $"Cannot delete {doctor.FullName} because they are linked to {apptRefs} appointment(s) and {admRefs} admission(s). Set status to Inactive instead.");
        }

        lock (_writeLock)
        {
            _db.ExecuteNonQuery("DELETE FROM doctors WHERE doctor_id = ?1;", id);
        }
    }

    private (string Code, string FullName, string Specialization, int DepartmentId, string Phone, string Email, string ScheduleDays, string Status)
        ValidateDoctor(DoctorInput input, int? existingId)
    {
        var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string code = InputValidator.OptionalText(input.DoctorCode, 30).ToUpperInvariant();
        string fullName = InputValidator.RequireText(input.FullName, "fullName", "Doctor full name", errors, 2, 120);
        string specialization = InputValidator.RequireText(input.Specialization, "specialization", "Specialization", errors, 2, 120);
        string phone = InputValidator.RequirePhone(input.Phone, "phone", "Phone number", errors);
        string email = InputValidator.ValidateEmail(input.Email, "email", "Email address", required: true, errors);
        string schedule = InputValidator.RequireText(input.ScheduleDays, "scheduleDays", "Schedule", errors, 3, 120);
        string status = InputValidator.RequireAllowed(
            string.IsNullOrWhiteSpace(input.Status) ? "Active" : input.Status,
            InputValidator.AllowedDoctorStatuses,
            "status",
            "Doctor status",
            errors);

        if (input.DepartmentId <= 0 || GetDepartment(input.DepartmentId) is null)
        {
            errors["departmentId"] = "Please select a valid hospital department.";
        }

        if (!string.IsNullOrEmpty(code))
        {
            long dup = _db.ExecuteScalar<long>(
                "SELECT COUNT(*) FROM doctors WHERE LOWER(doctor_code) = LOWER(?1) AND doctor_id != ?2;",
                code, existingId ?? -1);
            if (dup > 0)
            {
                errors["doctorCode"] = $"Doctor code '{code}' already exists.";
            }
        }

        InputValidator.ThrowIfAny(errors);
        return (code, fullName, specialization, input.DepartmentId, phone, email, schedule, status);
    }

    // =========================================================================
    // Patient Management
    // =========================================================================

    public List<PatientRecord> ListPatients(string? search = null, string? gender = null)
    {
        string term = BuildLikeFilter(search);
        string genderFilter = (gender ?? string.Empty).Trim();
        return _db.Query(
            """
            SELECT patient_id, patient_code, full_name, date_of_birth, gender, blood_group,
                   phone, email, address, emergency_contact, registered_at
            FROM patients
            WHERE (?1 = '' OR patient_code LIKE ?1 ESCAPE '\'
                          OR full_name LIKE ?1 ESCAPE '\'
                          OR phone LIKE ?1 ESCAPE '\'
                          OR email LIKE ?1 ESCAPE '\'
                          OR blood_group LIKE ?1 ESCAPE '\'
                          OR address LIKE ?1 ESCAPE '\')
              AND (?2 = '' OR LOWER(gender) = LOWER(?2))
            ORDER BY patient_id DESC;
            """,
            MapPatient,
            term, genderFilter);
    }

    public PatientRecord? GetPatient(int id) =>
        _db.QuerySingle(
            """
            SELECT patient_id, patient_code, full_name, date_of_birth, gender, blood_group,
                   phone, email, address, emergency_contact, registered_at
            FROM patients
            WHERE patient_id = ?1;
            """,
            MapPatient,
            id);

    public PatientDetailBundle GetPatientDetails(int id)
    {
        var patient = GetPatient(id) ?? throw new NotFoundException($"Patient #{id} was not found.");
        var appointments = _db.Query(
            AppointmentSelectSql + " WHERE a.patient_id = ?1 ORDER BY a.appointment_date DESC, a.appointment_time DESC;",
            MapAppointment,
            id);
        var admissions = _db.Query(
            AdmissionSelectSql + " WHERE adm.patient_id = ?1 ORDER BY adm.admission_date DESC, adm.admission_id DESC;",
            MapAdmission,
            id);
        var bills = _db.Query(
            BillingSelectSql + " WHERE b.patient_id = ?1 ORDER BY b.bill_id DESC;",
            MapBilling,
            id);

        return new PatientDetailBundle(patient, appointments, admissions, bills);
    }

    public PatientRecord CreatePatient(PatientInput input)
    {
        var v = ValidatePatient(input, existingId: null);
        lock (_writeLock)
        {
            string code = string.IsNullOrEmpty(v.Code) ? GenerateSequenceCode("patients", "patient_id", "PAT-", 1001) : v.Code;
            long id = _db.ExecuteInsert(
                """
                INSERT INTO patients (patient_code, full_name, date_of_birth, gender, blood_group, phone, email, address, emergency_contact)
                VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9);
                """,
                code, v.FullName, v.Dob, v.Gender, v.BloodGroup, v.Phone, v.Email, v.Address, v.EmergencyContact);

            return GetPatient((int)id)!;
        }
    }

    public PatientRecord UpdatePatient(int id, PatientInput input)
    {
        var existing = GetPatient(id) ?? throw new NotFoundException($"Patient #{id} was not found.");
        var v = ValidatePatient(input, existingId: id);
        string code = string.IsNullOrEmpty(v.Code) ? existing.PatientCode : v.Code;

        lock (_writeLock)
        {
            _db.ExecuteNonQuery(
                """
                UPDATE patients
                SET patient_code = ?1, full_name = ?2, date_of_birth = ?3, gender = ?4,
                    blood_group = ?5, phone = ?6, email = ?7, address = ?8, emergency_contact = ?9
                WHERE patient_id = ?10;
                """,
                code, v.FullName, v.Dob, v.Gender, v.BloodGroup, v.Phone, v.Email, v.Address, v.EmergencyContact, id);
        }

        return GetPatient(id)!;
    }

    public void DeletePatient(int id)
    {
        var patient = GetPatient(id) ?? throw new NotFoundException($"Patient #{id} was not found.");
        long apptRefs = _db.ExecuteScalar<long>("SELECT COUNT(*) FROM appointments WHERE patient_id = ?1;", id);
        long admRefs = _db.ExecuteScalar<long>("SELECT COUNT(*) FROM admissions WHERE patient_id = ?1;", id);
        long billRefs = _db.ExecuteScalar<long>("SELECT COUNT(*) FROM billing WHERE patient_id = ?1;", id);

        if (apptRefs > 0 || admRefs > 0 || billRefs > 0)
        {
            throw new ConflictException(
                $"Cannot delete patient '{patient.FullName}' ({patient.PatientCode}) because they have {apptRefs} appointment(s), {admRefs} admission(s), and {billRefs} billing record(s).");
        }

        lock (_writeLock)
        {
            _db.ExecuteNonQuery("DELETE FROM patients WHERE patient_id = ?1;", id);
        }
    }

    private (string Code, string FullName, string Dob, string Gender, string BloodGroup, string Phone, string Email, string Address, string EmergencyContact)
        ValidatePatient(PatientInput input, int? existingId)
    {
        var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string code = InputValidator.OptionalText(input.PatientCode, 30).ToUpperInvariant();
        string fullName = InputValidator.RequireText(input.FullName, "fullName", "Patient full name", errors, 2, 120);
        DateOnly dob = InputValidator.RequireIsoDate(input.DateOfBirth, "dateOfBirth", "Date of birth", errors);
        string gender = InputValidator.RequireAllowed(input.Gender, InputValidator.AllowedGenders, "gender", "Gender", errors);
        string bloodGroup = InputValidator.RequireAllowed(
            string.IsNullOrWhiteSpace(input.BloodGroup) ? "Unknown" : input.BloodGroup,
            InputValidator.AllowedBloodGroups,
            "bloodGroup",
            "Blood group",
            errors);
        string phone = InputValidator.RequirePhone(input.Phone, "phone", "Phone number", errors);
        string email = InputValidator.ValidateEmail(input.Email, "email", "Email address", required: false, errors);
        string address = InputValidator.RequireText(input.Address, "address", "Residential address", errors, 3, 240);
        string emergencyContact = InputValidator.RequireText(input.EmergencyContact, "emergencyContact", "Emergency contact", errors, 3, 150);

        if (dob != default)
        {
            DateOnly today = DateOnly.FromDateTime(DateTime.Today);
            if (dob > today)
            {
                errors["dateOfBirth"] = "Date of birth cannot be in the future.";
            }
            else if (dob < today.AddYears(-130))
            {
                errors["dateOfBirth"] = "Date of birth cannot be more than 130 years in the past.";
            }
        }

        if (!string.IsNullOrEmpty(code))
        {
            long dup = _db.ExecuteScalar<long>(
                "SELECT COUNT(*) FROM patients WHERE LOWER(patient_code) = LOWER(?1) AND patient_id != ?2;",
                code, existingId ?? -1);
            if (dup > 0)
            {
                errors["patientCode"] = $"Patient ID '{code}' already exists.";
            }
        }

        InputValidator.ThrowIfAny(errors);
        return (code, fullName, dob.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), gender, bloodGroup, phone, email, address, emergencyContact);
    }

    // =========================================================================
    // Appointment Management
    // =========================================================================

    private const string AppointmentSelectSql = """
        SELECT a.appointment_id, a.appointment_code,
               a.patient_id, p.patient_code, p.full_name AS patient_name,
               a.doctor_id, d.full_name AS doctor_name,
               a.department_id, dept.name AS department_name,
               a.appointment_date, a.appointment_time, a.reason, a.status, a.notes, a.created_at
        FROM appointments a
        INNER JOIN patients p ON p.patient_id = a.patient_id
        INNER JOIN doctors d ON d.doctor_id = a.doctor_id
        INNER JOIN departments dept ON dept.department_id = a.department_id
        """;

    public List<AppointmentRecord> ListAppointments(string? search = null, string? status = null, string? date = null)
    {
        string term = BuildLikeFilter(search);
        string statusFilter = (status ?? string.Empty).Trim();
        string dateFilter = (date ?? string.Empty).Trim();

        return _db.Query(
            AppointmentSelectSql + """

            WHERE (?1 = '' OR a.appointment_code LIKE ?1 ESCAPE '\'
                          OR p.full_name LIKE ?1 ESCAPE '\'
                          OR p.patient_code LIKE ?1 ESCAPE '\'
                          OR d.full_name LIKE ?1 ESCAPE '\'
                          OR dept.name LIKE ?1 ESCAPE '\'
                          OR a.reason LIKE ?1 ESCAPE '\')
              AND (?2 = '' OR LOWER(a.status) = LOWER(?2))
              AND (?3 = '' OR a.appointment_date = ?3)
            ORDER BY a.appointment_date DESC, a.appointment_time DESC, a.appointment_id DESC;
            """,
            MapAppointment,
            term, statusFilter, dateFilter);
    }

    public AppointmentRecord? GetAppointment(int id) =>
        _db.QuerySingle(AppointmentSelectSql + " WHERE a.appointment_id = ?1;", MapAppointment, id);

    public AppointmentRecord CreateAppointment(AppointmentInput input)
    {
        var v = ValidateAppointment(input, existingId: null);
        lock (_writeLock)
        {
            string code = string.IsNullOrEmpty(v.Code) ? GenerateSequenceCode("appointments", "appointment_id", "APT-", 2001) : v.Code;
            long id = _db.ExecuteInsert(
                """
                INSERT INTO appointments (appointment_code, patient_id, doctor_id, department_id, appointment_date, appointment_time, reason, status, notes)
                VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9);
                """,
                code, v.PatientId, v.DoctorId, v.DepartmentId, v.Date, v.Time, v.Reason, v.Status, v.Notes);

            return GetAppointment((int)id)!;
        }
    }

    public AppointmentRecord UpdateAppointment(int id, AppointmentInput input)
    {
        var existing = GetAppointment(id) ?? throw new NotFoundException($"Appointment #{id} was not found.");
        var v = ValidateAppointment(input, existingId: id);
        string code = string.IsNullOrEmpty(v.Code) ? existing.AppointmentCode : v.Code;

        lock (_writeLock)
        {
            _db.ExecuteNonQuery(
                """
                UPDATE appointments
                SET appointment_code = ?1, patient_id = ?2, doctor_id = ?3, department_id = ?4,
                    appointment_date = ?5, appointment_time = ?6, reason = ?7, status = ?8, notes = ?9
                WHERE appointment_id = ?10;
                """,
                code, v.PatientId, v.DoctorId, v.DepartmentId, v.Date, v.Time, v.Reason, v.Status, v.Notes, id);
        }

        return GetAppointment(id)!;
    }

    public AppointmentRecord UpdateAppointmentStatus(int id, string status)
    {
        var existing = GetAppointment(id) ?? throw new NotFoundException($"Appointment #{id} was not found.");
        var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string validated = InputValidator.RequireAllowed(status, InputValidator.AllowedAppointmentStatuses, "status", "Status", errors);
        InputValidator.ThrowIfAny(errors);

        if (validated == "Scheduled")
        {
            long conflict = _db.ExecuteScalar<long>(
                """
                SELECT COUNT(*) FROM appointments
                WHERE doctor_id = ?1 AND appointment_date = ?2 AND appointment_time = ?3
                  AND status = 'Scheduled' AND appointment_id != ?4;
                """,
                existing.DoctorId, existing.AppointmentDate, existing.AppointmentTime, id);
            if (conflict > 0)
            {
                throw new ConflictException($"{existing.DoctorName} already has a scheduled appointment at {existing.AppointmentDate} {existing.AppointmentTime}.");
            }
        }

        lock (_writeLock)
        {
            _db.ExecuteNonQuery("UPDATE appointments SET status = ?1 WHERE appointment_id = ?2;", validated, id);
        }

        return GetAppointment(id)!;
    }

    public void DeleteAppointment(int id)
    {
        _ = GetAppointment(id) ?? throw new NotFoundException($"Appointment #{id} was not found.");
        lock (_writeLock)
        {
            _db.ExecuteNonQuery("DELETE FROM appointments WHERE appointment_id = ?1;", id);
        }
    }

    private (string Code, int PatientId, int DoctorId, int DepartmentId, string Date, string Time, string Reason, string Status, string Notes)
        ValidateAppointment(AppointmentInput input, int? existingId)
    {
        var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string code = InputValidator.OptionalText(input.AppointmentCode, 30).ToUpperInvariant();
        PatientRecord? patient = input.PatientId > 0 ? GetPatient(input.PatientId) : null;
        DoctorRecord? doctor = input.DoctorId > 0 ? GetDoctor(input.DoctorId) : null;
        int departmentId = input.DepartmentId > 0 ? input.DepartmentId : (doctor?.DepartmentId ?? 0);
        DepartmentRecord? dept = departmentId > 0 ? GetDepartment(departmentId) : null;

        if (patient is null) errors["patientId"] = "Please select a valid patient.";
        if (doctor is null) errors["doctorId"] = "Please select a valid doctor.";
        if (dept is null) errors["departmentId"] = "Please select a valid department.";

        DateOnly apptDate = InputValidator.RequireIsoDate(input.AppointmentDate, "appointmentDate", "Appointment date", errors);
        string apptTime = InputValidator.RequireTime24(input.AppointmentTime, "appointmentTime", "Appointment time", errors);
        string reason = InputValidator.RequireText(input.Reason, "reason", "Visit reason", errors, 3, 250);
        string status = InputValidator.RequireAllowed(
            string.IsNullOrWhiteSpace(input.Status) ? "Scheduled" : input.Status,
            InputValidator.AllowedAppointmentStatuses,
            "status",
            "Appointment status",
            errors);
        string notes = InputValidator.OptionalText(input.Notes, 400);

        if (!string.IsNullOrEmpty(code))
        {
            long dup = _db.ExecuteScalar<long>(
                "SELECT COUNT(*) FROM appointments WHERE LOWER(appointment_code) = LOWER(?1) AND appointment_id != ?2;",
                code, existingId ?? -1);
            if (dup > 0)
            {
                errors["appointmentCode"] = $"Appointment code '{code}' already exists.";
            }
        }

        InputValidator.ThrowIfAny(errors);

        string dateStr = apptDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (status == "Scheduled" && doctor is not null)
        {
            long conflict = _db.ExecuteScalar<long>(
                """
                SELECT COUNT(*) FROM appointments
                WHERE doctor_id = ?1 AND appointment_date = ?2 AND appointment_time = ?3
                  AND status = 'Scheduled' AND appointment_id != ?4;
                """,
                doctor.DoctorId, dateStr, apptTime, existingId ?? -1);

            if (conflict > 0)
            {
                throw new ConflictException(
                    $"Scheduling conflict: {doctor.FullName} already has a scheduled appointment on {dateStr} at {apptTime}.");
            }
        }

        return (code, patient!.PatientId, doctor!.DoctorId, dept!.DepartmentId, dateStr, apptTime, reason, status, notes);
    }

    // =========================================================================
    // Admission Management
    // =========================================================================

    private const string AdmissionSelectSql = """
        SELECT adm.admission_id, adm.admission_code,
               adm.patient_id, p.patient_code, p.full_name AS patient_name,
               adm.doctor_id, d.full_name AS doctor_name,
               adm.department_id, dept.name AS department_name,
               adm.ward_room, adm.admission_date, adm.discharge_date,
               adm.diagnosis_summary, adm.status, adm.created_at
        FROM admissions adm
        INNER JOIN patients p ON p.patient_id = adm.patient_id
        INNER JOIN doctors d ON d.doctor_id = adm.doctor_id
        INNER JOIN departments dept ON dept.department_id = adm.department_id
        """;

    public List<AdmissionRecord> ListAdmissions(string? search = null, string? status = null)
    {
        string term = BuildLikeFilter(search);
        string statusFilter = (status ?? string.Empty).Trim();
        return _db.Query(
            AdmissionSelectSql + """

            WHERE (?1 = '' OR adm.admission_code LIKE ?1 ESCAPE '\'
                          OR p.full_name LIKE ?1 ESCAPE '\'
                          OR p.patient_code LIKE ?1 ESCAPE '\'
                          OR d.full_name LIKE ?1 ESCAPE '\'
                          OR adm.ward_room LIKE ?1 ESCAPE '\'
                          OR adm.diagnosis_summary LIKE ?1 ESCAPE '\')
              AND (?2 = '' OR LOWER(adm.status) = LOWER(?2))
            ORDER BY CASE WHEN adm.status = 'Admitted' THEN 0 ELSE 1 END,
                     adm.admission_date DESC, adm.admission_id DESC;
            """,
            MapAdmission,
            term, statusFilter);
    }

    public AdmissionRecord? GetAdmission(int id) =>
        _db.QuerySingle(AdmissionSelectSql + " WHERE adm.admission_id = ?1;", MapAdmission, id);

    public AdmissionRecord CreateAdmission(AdmissionInput input)
    {
        var v = ValidateAdmission(input, existingId: null);
        lock (_writeLock)
        {
            string code = string.IsNullOrEmpty(v.Code) ? GenerateSequenceCode("admissions", "admission_id", "ADM-", 3001) : v.Code;
            long id = _db.ExecuteInsert(
                """
                INSERT INTO admissions (admission_code, patient_id, doctor_id, department_id, ward_room, admission_date, discharge_date, diagnosis_summary, status)
                VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9);
                """,
                code, v.PatientId, v.DoctorId, v.DepartmentId, v.WardRoom, v.AdmissionDate, v.DischargeDate, v.DiagnosisSummary, v.Status);

            return GetAdmission((int)id)!;
        }
    }

    public AdmissionRecord UpdateAdmission(int id, AdmissionInput input)
    {
        var existing = GetAdmission(id) ?? throw new NotFoundException($"Admission #{id} was not found.");
        var v = ValidateAdmission(input, existingId: id);
        string code = string.IsNullOrEmpty(v.Code) ? existing.AdmissionCode : v.Code;

        lock (_writeLock)
        {
            _db.ExecuteNonQuery(
                """
                UPDATE admissions
                SET admission_code = ?1, patient_id = ?2, doctor_id = ?3, department_id = ?4,
                    ward_room = ?5, admission_date = ?6, discharge_date = ?7, diagnosis_summary = ?8, status = ?9
                WHERE admission_id = ?10;
                """,
                code, v.PatientId, v.DoctorId, v.DepartmentId, v.WardRoom, v.AdmissionDate, v.DischargeDate, v.DiagnosisSummary, v.Status, id);
        }

        return GetAdmission(id)!;
    }

    public AdmissionRecord DischargeAdmission(int id, DischargeInput input)
    {
        var existing = GetAdmission(id) ?? throw new NotFoundException($"Admission #{id} was not found.");
        var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        string rawDate = string.IsNullOrWhiteSpace(input.DischargeDate)
            ? DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : input.DischargeDate;

        DateOnly dischargeDate = InputValidator.RequireIsoDate(rawDate, "dischargeDate", "Discharge date", errors);
        DateOnly admDate = DateOnly.ParseExact(existing.AdmissionDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);

        if (dischargeDate != default && dischargeDate < admDate)
        {
            errors["dischargeDate"] = $"Discharge date cannot be earlier than admission date ({existing.AdmissionDate}).";
        }

        string diagnosis = string.IsNullOrWhiteSpace(input.DiagnosisSummary)
            ? existing.DiagnosisSummary
            : InputValidator.RequireText(input.DiagnosisSummary, "diagnosisSummary", "Diagnosis summary", errors, 3, 300);

        InputValidator.ThrowIfAny(errors);

        lock (_writeLock)
        {
            _db.ExecuteNonQuery(
                """
                UPDATE admissions
                SET discharge_date = ?1, diagnosis_summary = ?2, status = 'Discharged'
                WHERE admission_id = ?3;
                """,
                dischargeDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), diagnosis, id);
        }

        return GetAdmission(id)!;
    }

    public void DeleteAdmission(int id)
    {
        _ = GetAdmission(id) ?? throw new NotFoundException($"Admission #{id} was not found.");
        lock (_writeLock)
        {
            _db.ExecuteNonQuery("DELETE FROM admissions WHERE admission_id = ?1;", id);
        }
    }

    private (string Code, int PatientId, int DoctorId, int DepartmentId, string WardRoom, string AdmissionDate, string? DischargeDate, string DiagnosisSummary, string Status)
        ValidateAdmission(AdmissionInput input, int? existingId)
    {
        var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string code = InputValidator.OptionalText(input.AdmissionCode, 30).ToUpperInvariant();
        PatientRecord? patient = input.PatientId > 0 ? GetPatient(input.PatientId) : null;
        DoctorRecord? doctor = input.DoctorId > 0 ? GetDoctor(input.DoctorId) : null;
        int departmentId = input.DepartmentId > 0 ? input.DepartmentId : (doctor?.DepartmentId ?? 0);
        DepartmentRecord? dept = departmentId > 0 ? GetDepartment(departmentId) : null;

        if (patient is null) errors["patientId"] = "Please select a valid patient.";
        if (doctor is null) errors["doctorId"] = "Please select a valid attending doctor.";
        if (dept is null) errors["departmentId"] = "Please select a valid department.";

        string wardRoom = InputValidator.RequireText(input.WardRoom, "wardRoom", "Ward / Room", errors, 2, 100);
        DateOnly admDate = InputValidator.RequireIsoDate(input.AdmissionDate, "admissionDate", "Admission date", errors);
        DateOnly? disDate = InputValidator.OptionalIsoDate(input.DischargeDate, "dischargeDate", "Discharge date", errors);
        string diagnosis = InputValidator.RequireText(input.DiagnosisSummary, "diagnosisSummary", "Diagnosis summary", errors, 3, 300);
        string status = InputValidator.RequireAllowed(
            string.IsNullOrWhiteSpace(input.Status) ? (disDate.HasValue ? "Discharged" : "Admitted") : input.Status,
            InputValidator.AllowedAdmissionStatuses,
            "status",
            "Admission status",
            errors);

        if (status == "Discharged" && !disDate.HasValue)
        {
            errors["dischargeDate"] = "Discharge date is required when admission status is Discharged.";
        }

        if (status == "Admitted" && disDate.HasValue)
        {
            errors["dischargeDate"] = "Clear the discharge date when status is Admitted, or change status to Discharged.";
        }

        if (admDate != default && disDate.HasValue && disDate.Value < admDate)
        {
            errors["dischargeDate"] = "Discharge date cannot be earlier than admission date.";
        }

        if (!string.IsNullOrEmpty(code))
        {
            long dup = _db.ExecuteScalar<long>(
                "SELECT COUNT(*) FROM admissions WHERE LOWER(admission_code) = LOWER(?1) AND admission_id != ?2;",
                code, existingId ?? -1);
            if (dup > 0)
            {
                errors["admissionCode"] = $"Admission code '{code}' already exists.";
            }
        }

        InputValidator.ThrowIfAny(errors);

        if (status == "Admitted" && patient is not null)
        {
            long activeAdms = _db.ExecuteScalar<long>(
                "SELECT COUNT(*) FROM admissions WHERE patient_id = ?1 AND status = 'Admitted' AND admission_id != ?2;",
                patient.PatientId, existingId ?? -1);
            if (activeAdms > 0)
            {
                throw new ConflictException($"Patient '{patient.FullName}' already has an active admission record.");
            }
        }

        return (
            code,
            patient!.PatientId,
            doctor!.DoctorId,
            dept!.DepartmentId,
            wardRoom,
            admDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            disDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            diagnosis,
            status);
    }

    // =========================================================================
    // Billing & Payment Management
    // =========================================================================

    private const string BillingSelectSql = """
        SELECT b.bill_id, b.invoice_number, b.patient_id, p.patient_code, p.full_name AS patient_name,
               b.appointment_id, b.admission_id, b.service_description,
               b.service_charges, b.amount_paid,
               MAX(0.0, ROUND(b.service_charges - b.amount_paid, 2)) AS outstanding_balance,
               b.payment_date, b.payment_method, b.status, b.notes, b.created_at
        FROM billing b
        INNER JOIN patients p ON p.patient_id = b.patient_id
        """;

    public List<BillingRecord> ListBills(string? search = null, string? status = null)
    {
        string term = BuildLikeFilter(search);
        string statusFilter = (status ?? string.Empty).Trim();
        return _db.Query(
            BillingSelectSql + """

            WHERE (?1 = '' OR b.invoice_number LIKE ?1 ESCAPE '\'
                          OR p.full_name LIKE ?1 ESCAPE '\'
                          OR p.patient_code LIKE ?1 ESCAPE '\'
                          OR b.service_description LIKE ?1 ESCAPE '\')
              AND (?2 = '' OR LOWER(b.status) = LOWER(?2))
            ORDER BY CASE b.status WHEN 'Unpaid' THEN 0 WHEN 'Partial' THEN 1 ELSE 2 END,
                     b.bill_id DESC;
            """,
            MapBilling,
            term, statusFilter);
    }

    public BillingRecord? GetBill(int id) =>
        _db.QuerySingle(BillingSelectSql + " WHERE b.bill_id = ?1;", MapBilling, id);

    public List<PaymentTransactionRecord> ListPaymentTransactions(int? billId = null) =>
        _db.Query(
            """
            SELECT pt.payment_id, pt.bill_id, b.invoice_number, p.full_name AS patient_name,
                   pt.amount, pt.payment_date, pt.payment_method, pt.reference_note, pt.recorded_by, pt.created_at
            FROM payment_transactions pt
            INNER JOIN billing b ON b.bill_id = pt.bill_id
            INNER JOIN patients p ON p.patient_id = b.patient_id
            WHERE (?1 = 0 OR pt.bill_id = ?1)
            ORDER BY pt.payment_date DESC, pt.payment_id DESC;
            """,
            MapPaymentTransaction,
            billId ?? 0);

    public BillingRecord CreateBill(BillingInput input, string recordedBy)
    {
        var v = ValidateBilling(input, existingId: null);
        lock (_writeLock)
        {
            long newBillId = _db.RunInTransaction(conn =>
            {
                string invoice = string.IsNullOrEmpty(v.InvoiceNumber)
                    ? GenerateSequenceCode(conn, "billing", "bill_id", "INV-", 5001)
                    : v.InvoiceNumber;

                conn.ExecuteNonQuery(
                    """
                    INSERT INTO billing (invoice_number, patient_id, appointment_id, admission_id,
                                         service_description, service_charges, amount_paid,
                                         payment_date, payment_method, status, notes)
                    VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9, ?10, ?11);
                    """,
                    invoice, v.PatientId, v.AppointmentId, v.AdmissionId,
                    v.ServiceDescription, (double)v.ServiceCharges, (double)v.AmountPaid,
                    v.PaymentDate, v.PaymentMethod, v.Status, v.Notes);

                long billId = conn.LastInsertRowId();

                if (v.AmountPaid > 0 && v.PaymentDate is not null)
                {
                    conn.ExecuteNonQuery(
                        """
                        INSERT INTO payment_transactions (bill_id, amount, payment_date, payment_method, reference_note, recorded_by)
                        VALUES (?1, ?2, ?3, ?4, ?5, ?6);
                        """,
                        billId, (double)v.AmountPaid, v.PaymentDate, v.PaymentMethod, "Initial invoice payment", recordedBy);
                }

                return billId;
            });

            return GetBill((int)newBillId)!;
        }
    }

    public BillingRecord UpdateBill(int id, BillingInput input)
    {
        var existing = GetBill(id) ?? throw new NotFoundException($"Billing record #{id} was not found.");
        var v = ValidateBilling(input, existingId: id);
        string invoice = string.IsNullOrEmpty(v.InvoiceNumber) ? existing.InvoiceNumber : v.InvoiceNumber;

        lock (_writeLock)
        {
            _db.ExecuteNonQuery(
                """
                UPDATE billing
                SET invoice_number = ?1, patient_id = ?2, appointment_id = ?3, admission_id = ?4,
                    service_description = ?5, service_charges = ?6, amount_paid = ?7,
                    payment_date = ?8, payment_method = ?9, status = ?10, notes = ?11
                WHERE bill_id = ?12;
                """,
                invoice, v.PatientId, v.AppointmentId, v.AdmissionId,
                v.ServiceDescription, (double)v.ServiceCharges, (double)v.AmountPaid,
                v.PaymentDate, v.PaymentMethod, v.Status, v.Notes, id);
        }

        return GetBill(id)!;
    }

    public BillingRecord RecordPayment(int billId, PaymentInput input, string recordedBy)
    {
        var existing = GetBill(billId) ?? throw new NotFoundException($"Billing record #{billId} was not found.");
        var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (existing.OutstandingBalance <= 0)
        {
            throw new ConflictException($"Invoice {existing.InvoiceNumber} is already paid in full.");
        }

        decimal amount = Math.Round(input.Amount, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0)
        {
            errors["amount"] = "Payment amount must be greater than zero.";
        }
        else if (amount > existing.OutstandingBalance)
        {
            errors["amount"] = $"Payment amount (${amount:F2}) cannot exceed the outstanding balance (${existing.OutstandingBalance:F2}).";
        }

        string rawDate = string.IsNullOrWhiteSpace(input.PaymentDate)
            ? DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : input.PaymentDate;
        DateOnly paymentDate = InputValidator.RequireIsoDate(rawDate, "paymentDate", "Payment date", errors);

        string method = InputValidator.RequireAllowed(
            string.IsNullOrWhiteSpace(input.PaymentMethod) ? "Card" : input.PaymentMethod,
            InputValidator.AllowedTransactionMethods,
            "paymentMethod",
            "Payment method",
            errors);

        string referenceNote = InputValidator.OptionalText(input.ReferenceNote, 200);
        InputValidator.ThrowIfAny(errors);

        string dateStr = paymentDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        decimal newTotalPaid = Math.Round(existing.AmountPaid + amount, 2, MidpointRounding.AwayFromZero);
        string newStatus = ComputeBillingStatus(existing.ServiceCharges, newTotalPaid);

        lock (_writeLock)
        {
            _db.RunInTransaction(conn =>
            {
                conn.ExecuteNonQuery(
                    """
                    INSERT INTO payment_transactions (bill_id, amount, payment_date, payment_method, reference_note, recorded_by)
                    VALUES (?1, ?2, ?3, ?4, ?5, ?6);
                    """,
                    billId, (double)amount, dateStr, method, referenceNote, recordedBy);

                conn.ExecuteNonQuery(
                    """
                    UPDATE billing
                    SET amount_paid = ?1, payment_date = ?2, payment_method = ?3, status = ?4
                    WHERE bill_id = ?5;
                    """,
                    (double)newTotalPaid, dateStr, method, newStatus, billId);
            });
        }

        return GetBill(billId)!;
    }

    public void DeleteBill(int id)
    {
        _ = GetBill(id) ?? throw new NotFoundException($"Billing record #{id} was not found.");
        lock (_writeLock)
        {
            _db.ExecuteNonQuery("DELETE FROM billing WHERE bill_id = ?1;", id);
        }
    }

    private (string InvoiceNumber, int PatientId, int? AppointmentId, int? AdmissionId, string ServiceDescription,
        decimal ServiceCharges, decimal AmountPaid, string? PaymentDate, string PaymentMethod, string Status, string Notes)
        ValidateBilling(BillingInput input, int? existingId)
    {
        var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string invoice = InputValidator.OptionalText(input.InvoiceNumber, 30).ToUpperInvariant();
        PatientRecord? patient = input.PatientId > 0 ? GetPatient(input.PatientId) : null;
        if (patient is null)
        {
            errors["patientId"] = "Please select a valid patient.";
        }

        string description = InputValidator.RequireText(input.ServiceDescription, "serviceDescription", "Service description", errors, 3, 250);
        decimal charges = Math.Round(input.ServiceCharges, 2, MidpointRounding.AwayFromZero);
        decimal paid = Math.Round(input.AmountPaid, 2, MidpointRounding.AwayFromZero);

        if (charges <= 0)
        {
            errors["serviceCharges"] = "Service charges must be greater than $0.00.";
        }

        if (paid < 0)
        {
            errors["amountPaid"] = "Payment amount cannot be negative.";
        }
        else if (charges > 0 && paid > charges)
        {
            errors["amountPaid"] = $"Payment amount (${paid:F2}) cannot exceed service charges (${charges:F2}).";
        }

        DateOnly? paymentDate = InputValidator.OptionalIsoDate(input.PaymentDate, "paymentDate", "Payment date", errors);
        string rawMethod = string.IsNullOrWhiteSpace(input.PaymentMethod)
            ? (paid > 0 ? "Cash" : "Pending")
            : input.PaymentMethod;

        string method = InputValidator.RequireAllowed(rawMethod, InputValidator.AllowedPaymentMethods, "paymentMethod", "Payment method", errors);

        if (paid > 0)
        {
            if (!paymentDate.HasValue)
            {
                paymentDate = DateOnly.FromDateTime(DateTime.Today);
            }
            if (method == "Pending")
            {
                errors["paymentMethod"] = "Select a payment method (Cash, Card, Bank Transfer, or Insurance) when payment amount is greater than $0.";
            }
        }
        else
        {
            paymentDate = null;
            method = "Pending";
        }

        if (input.AppointmentId.HasValue && GetAppointment(input.AppointmentId.Value) is null)
        {
            errors["appointmentId"] = "Selected linked appointment does not exist.";
        }

        if (input.AdmissionId.HasValue && GetAdmission(input.AdmissionId.Value) is null)
        {
            errors["admissionId"] = "Selected linked admission does not exist.";
        }

        if (!string.IsNullOrEmpty(invoice))
        {
            long dup = _db.ExecuteScalar<long>(
                "SELECT COUNT(*) FROM billing WHERE LOWER(invoice_number) = LOWER(?1) AND bill_id != ?2;",
                invoice, existingId ?? -1);
            if (dup > 0)
            {
                errors["invoiceNumber"] = $"Invoice number '{invoice}' already exists.";
            }
        }

        InputValidator.ThrowIfAny(errors);

        string status = ComputeBillingStatus(charges, paid);
        return (
            invoice,
            patient!.PatientId,
            input.AppointmentId,
            input.AdmissionId,
            description,
            charges,
            paid,
            paymentDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            method,
            status,
            InputValidator.OptionalText(input.Notes, 400));
    }

    private static string ComputeBillingStatus(decimal charges, decimal paid)
    {
        if (paid <= 0) return "Unpaid";
        if (paid >= charges) return "Paid";
        return "Partial";
    }

    // =========================================================================
    // Dashboard & Reports
    // =========================================================================

    public DashboardSummary GetDashboardSummary()
    {
        int totalPatients = (int)_db.ExecuteScalar<long>("SELECT COUNT(*) FROM patients;");
        int totalDoctors = (int)_db.ExecuteScalar<long>("SELECT COUNT(*) FROM doctors;");
        int activeDoctors = (int)_db.ExecuteScalar<long>("SELECT COUNT(*) FROM doctors WHERE status = 'Active';");
        int totalDepts = (int)_db.ExecuteScalar<long>("SELECT COUNT(*) FROM departments;");

        int scheduledAppts = (int)_db.ExecuteScalar<long>("SELECT COUNT(*) FROM appointments WHERE status = 'Scheduled';");
        int completedAppts = (int)_db.ExecuteScalar<long>("SELECT COUNT(*) FROM appointments WHERE status = 'Completed';");
        int cancelledAppts = (int)_db.ExecuteScalar<long>("SELECT COUNT(*) FROM appointments WHERE status = 'Cancelled';");

        int activeAdmissions = (int)_db.ExecuteScalar<long>("SELECT COUNT(*) FROM admissions WHERE status = 'Admitted';");
        int dischargedAdmissions = (int)_db.ExecuteScalar<long>("SELECT COUNT(*) FROM admissions WHERE status = 'Discharged';");

        decimal totalCharges = _db.ExecuteScalar<decimal>("SELECT COALESCE(SUM(service_charges), 0) FROM billing;");
        decimal totalPaid = _db.ExecuteScalar<decimal>("SELECT COALESCE(SUM(amount_paid), 0) FROM billing;");
        decimal totalOutstanding = _db.ExecuteScalar<decimal>("SELECT COALESCE(SUM(MAX(0.0, service_charges - amount_paid)), 0) FROM billing;");
        int pendingBillsCount = (int)_db.ExecuteScalar<long>("SELECT COUNT(*) FROM billing WHERE status IN ('Unpaid', 'Partial');");

        var upcoming = _db.Query(
            AppointmentSelectSql + " WHERE a.status = 'Scheduled' ORDER BY a.appointment_date ASC, a.appointment_time ASC LIMIT 6;",
            MapAppointment);
        var currentAdms = _db.Query(
            AdmissionSelectSql + " WHERE adm.status = 'Admitted' ORDER BY adm.admission_date DESC LIMIT 6;",
            MapAdmission);
        var pendingBills = _db.Query(
            BillingSelectSql + " WHERE b.status IN ('Unpaid', 'Partial') ORDER BY outstanding_balance DESC, b.bill_id DESC LIMIT 6;",
            MapBilling);

        return new DashboardSummary(
            totalPatients,
            activeDoctors,
            totalDoctors,
            totalDepts,
            scheduledAppts,
            completedAppts,
            cancelledAppts,
            activeAdmissions,
            dischargedAdmissions,
            totalCharges,
            totalPaid,
            totalOutstanding,
            pendingBillsCount,
            upcoming,
            currentAdms,
            pendingBills);
    }

    public ReportsBundle GetReportsBundle()
    {
        var summary = GetDashboardSummary();
        var byGender = _db.Query(
            "SELECT gender, COUNT(*) FROM patients GROUP BY gender ORDER BY COUNT(*) DESC;",
            r => new NameCountItem(r.GetString(0), r.GetInt32(1)));
        var byBlood = _db.Query(
            "SELECT blood_group, COUNT(*) FROM patients GROUP BY blood_group ORDER BY COUNT(*) DESC;",
            r => new NameCountItem(r.GetString(0), r.GetInt32(1)));
        var apptsByDept = _db.Query(
            """
            SELECT dept.name, COUNT(a.appointment_id)
            FROM departments dept
            LEFT JOIN appointments a ON a.department_id = dept.department_id
            GROUP BY dept.department_id
            ORDER BY COUNT(a.appointment_id) DESC, dept.name ASC;
            """,
            r => new NameCountItem(r.GetString(0), r.GetInt32(1)));
        var admsByDept = _db.Query(
            """
            SELECT dept.name, COUNT(adm.admission_id)
            FROM departments dept
            LEFT JOIN admissions adm ON adm.department_id = dept.department_id
            GROUP BY dept.department_id
            ORDER BY COUNT(adm.admission_id) DESC, dept.name ASC;
            """,
            r => new NameCountItem(r.GetString(0), r.GetInt32(1)));

        return new ReportsBundle(
            summary,
            byGender,
            byBlood,
            apptsByDept,
            admsByDept,
            ListPatients(),
            ListAppointments(),
            ListAdmissions(),
            ListBills(),
            ListPaymentTransactions());
    }

    // =========================================================================
    // Helpers & Row Mappers
    // =========================================================================

    private string GenerateSequenceCode(string table, string idColumn, string prefix, int startNumber)
    {
        using var conn = _db.OpenConnection();
        return GenerateSequenceCode(conn, table, idColumn, prefix, startNumber);
    }

    private static string GenerateSequenceCode(SqliteConnection conn, string table, string idColumn, string prefix, int startNumber)
    {
        long maxId = conn.ExecuteScalar<long>($"SELECT COALESCE(MAX({idColumn}), 0) FROM {table};");
        return $"{prefix}{startNumber + maxId}";
    }

    private static string BuildLikeFilter(string? search)
    {
        string trimmed = (search ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return string.Empty;
        }

        string escaped = trimmed
            .Replace("\\", "\\\\")
            .Replace("%", "\\%")
            .Replace("_", "\\_");
        return $"%{escaped}%";
    }

    private static DepartmentRecord MapDepartment(SqliteRow r) => new(
        r.GetInt32(0),
        r.GetString(1),
        r.GetString(2),
        r.GetString(3),
        r.GetString(4),
        r.GetString(5),
        r.GetString(6),
        r.GetInt32(7),
        r.GetString(8));

    private static DoctorRecord MapDoctor(SqliteRow r) => new(
        r.GetInt32(0),
        r.GetString(1),
        r.GetString(2),
        r.GetString(3),
        r.GetInt32(4),
        r.GetString(5),
        r.GetString(6),
        r.GetString(7),
        r.GetString(8),
        r.GetString(9),
        r.GetString(10));

    private static PatientRecord MapPatient(SqliteRow r)
    {
        string dob = r.GetString(3);
        return new PatientRecord(
            r.GetInt32(0),
            r.GetString(1),
            r.GetString(2),
            dob,
            InputValidator.CalculateAge(dob),
            r.GetString(4),
            r.GetString(5),
            r.GetString(6),
            r.GetString(7),
            r.GetString(8),
            r.GetString(9),
            r.GetString(10));
    }

    private static AppointmentRecord MapAppointment(SqliteRow r) => new(
        r.GetInt32(0),
        r.GetString(1),
        r.GetInt32(2),
        r.GetString(3),
        r.GetString(4),
        r.GetInt32(5),
        r.GetString(6),
        r.GetInt32(7),
        r.GetString(8),
        r.GetString(9),
        r.GetString(10),
        r.GetString(11),
        r.GetString(12),
        r.GetString(13),
        r.GetString(14));

    private static AdmissionRecord MapAdmission(SqliteRow r) => new(
        r.GetInt32(0),
        r.GetString(1),
        r.GetInt32(2),
        r.GetString(3),
        r.GetString(4),
        r.GetInt32(5),
        r.GetString(6),
        r.GetInt32(7),
        r.GetString(8),
        r.GetString(9),
        r.GetString(10),
        r.GetNullableString(11),
        r.GetString(12),
        r.GetString(13),
        r.GetString(14));

    private static BillingRecord MapBilling(SqliteRow r) => new(
        r.GetInt32(0),
        r.GetString(1),
        r.GetInt32(2),
        r.GetString(3),
        r.GetString(4),
        r.GetNullableInt32(5),
        r.GetNullableInt32(6),
        r.GetString(7),
        r.GetDecimal(8),
        r.GetDecimal(9),
        r.GetDecimal(10),
        r.GetNullableString(11),
        r.GetString(12),
        r.GetString(13),
        r.GetString(14),
        r.GetString(15));

    private static PaymentTransactionRecord MapPaymentTransaction(SqliteRow r) => new(
        r.GetInt32(0),
        r.GetInt32(1),
        r.GetString(2),
        r.GetString(3),
        r.GetDecimal(4),
        r.GetString(5),
        r.GetString(6),
        r.GetString(7),
        r.GetString(8),
        r.GetString(9));
}

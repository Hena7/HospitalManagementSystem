using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace HospitalManagementSystem.Models;

public sealed record UserSessionInfo(
    int UserId,
    string Username,
    string FullName,
    string Role
);

public sealed record LoginResult(
    bool Success,
    string Message,
    UserSessionInfo? User = null
);

public sealed record DepartmentRecord(
    int DepartmentId,
    string DepartmentCode,
    string Name,
    string Location,
    string Phone,
    string HeadDoctorName,
    string Description,
    int DoctorCount,
    string CreatedAt
);

public sealed record DoctorRecord(
    int DoctorId,
    string DoctorCode,
    string FullName,
    string Specialization,
    int DepartmentId,
    string DepartmentName,
    string Phone,
    string Email,
    string ScheduleDays,
    string Status,
    string CreatedAt
);

public sealed record PatientRecord(
    int PatientId,
    string PatientCode,
    string FullName,
    string DateOfBirth,
    int Age,
    string Gender,
    string BloodGroup,
    string Phone,
    string Email,
    string Address,
    string EmergencyContact,
    string RegisteredAt
);

public sealed record AppointmentRecord(
    int AppointmentId,
    string AppointmentCode,
    int PatientId,
    string PatientCode,
    string PatientName,
    int DoctorId,
    string DoctorName,
    int DepartmentId,
    string DepartmentName,
    string AppointmentDate,
    string AppointmentTime,
    string Reason,
    string Status,
    string Notes,
    string CreatedAt
);

public sealed record AdmissionRecord(
    int AdmissionId,
    string AdmissionCode,
    int PatientId,
    string PatientCode,
    string PatientName,
    int DoctorId,
    string DoctorName,
    int DepartmentId,
    string DepartmentName,
    string WardRoom,
    string AdmissionDate,
    string? DischargeDate,
    string DiagnosisSummary,
    string Status,
    string CreatedAt
);

public sealed record BillingRecord(
    int BillId,
    string InvoiceNumber,
    int PatientId,
    string PatientCode,
    string PatientName,
    int? AppointmentId,
    int? AdmissionId,
    string ServiceDescription,
    decimal ServiceCharges,
    decimal AmountPaid,
    decimal OutstandingBalance,
    string? PaymentDate,
    string PaymentMethod,
    string Status,
    string Notes,
    string CreatedAt
);

public sealed record PaymentTransactionRecord(
    int PaymentId,
    int BillId,
    string InvoiceNumber,
    string PatientName,
    decimal Amount,
    string PaymentDate,
    string PaymentMethod,
    string ReferenceNote,
    string RecordedBy,
    string CreatedAt
);

public sealed record DashboardSummary(
    int TotalPatients,
    int ActiveDoctors,
    int TotalDoctors,
    int TotalDepartments,
    int ScheduledAppointments,
    int CompletedAppointments,
    int CancelledAppointments,
    int ActiveAdmissions,
    int DischargedAdmissions,
    decimal TotalServiceCharges,
    decimal TotalAmountPaid,
    decimal TotalOutstandingBalance,
    int UnpaidOrPartialBills,
    IReadOnlyList<AppointmentRecord> UpcomingAppointments,
    IReadOnlyList<AdmissionRecord> CurrentAdmissions,
    IReadOnlyList<BillingRecord> PendingBills
);

public sealed record PatientDetailBundle(
    PatientRecord Patient,
    IReadOnlyList<AppointmentRecord> Appointments,
    IReadOnlyList<AdmissionRecord> Admissions,
    IReadOnlyList<BillingRecord> Bills
);

public sealed record NameCountItem(string Label, int Count);

public sealed record ReportsBundle(
    DashboardSummary Summary,
    IReadOnlyList<NameCountItem> PatientsByGender,
    IReadOnlyList<NameCountItem> PatientsByBloodGroup,
    IReadOnlyList<NameCountItem> AppointmentsByDepartment,
    IReadOnlyList<NameCountItem> AdmissionsByDepartment,
    IReadOnlyList<PatientRecord> Patients,
    IReadOnlyList<AppointmentRecord> Appointments,
    IReadOnlyList<AdmissionRecord> Admissions,
    IReadOnlyList<BillingRecord> Bills,
    IReadOnlyList<PaymentTransactionRecord> Transactions
);

public sealed class LoginRequest
{
    public string? Username { get; set; }
    public string? Password { get; set; }
}

public sealed class DepartmentInput
{
    public string? DepartmentCode { get; set; }
    public string? Name { get; set; }
    public string? Location { get; set; }
    public string? Phone { get; set; }
    public string? HeadDoctorName { get; set; }
    public string? Description { get; set; }
}

public sealed class DoctorInput
{
    public string? DoctorCode { get; set; }
    public string? FullName { get; set; }
    public string? Specialization { get; set; }
    public int DepartmentId { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? ScheduleDays { get; set; }
    public string? Status { get; set; }
}

public sealed class PatientInput
{
    public string? PatientCode { get; set; }
    public string? FullName { get; set; }
    public string? DateOfBirth { get; set; }
    public string? Gender { get; set; }
    public string? BloodGroup { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public string? EmergencyContact { get; set; }
}

public sealed class AppointmentInput
{
    public string? AppointmentCode { get; set; }
    public int PatientId { get; set; }
    public int DoctorId { get; set; }
    public int DepartmentId { get; set; }
    public string? AppointmentDate { get; set; }
    public string? AppointmentTime { get; set; }
    public string? Reason { get; set; }
    public string? Status { get; set; }
    public string? Notes { get; set; }
}

public sealed class AdmissionInput
{
    public string? AdmissionCode { get; set; }
    public int PatientId { get; set; }
    public int DoctorId { get; set; }
    public int DepartmentId { get; set; }
    public string? WardRoom { get; set; }
    public string? AdmissionDate { get; set; }
    public string? DischargeDate { get; set; }
    public string? DiagnosisSummary { get; set; }
    public string? Status { get; set; }
}

public sealed class DischargeInput
{
    public string? DischargeDate { get; set; }
    public string? DiagnosisSummary { get; set; }
}

public sealed class BillingInput
{
    public string? InvoiceNumber { get; set; }
    public int PatientId { get; set; }
    public int? AppointmentId { get; set; }
    public int? AdmissionId { get; set; }
    public string? ServiceDescription { get; set; }
    public decimal ServiceCharges { get; set; }
    public decimal AmountPaid { get; set; }
    public string? PaymentDate { get; set; }
    public string? PaymentMethod { get; set; }
    public string? Notes { get; set; }
}

public sealed class PaymentInput
{
    public decimal Amount { get; set; }
    public string? PaymentDate { get; set; }
    public string? PaymentMethod { get; set; }
    public string? ReferenceNote { get; set; }
}

public sealed class ValidationException : Exception
{
    public IReadOnlyDictionary<string, string> FieldErrors { get; }

    public ValidationException(string message, Dictionary<string, string>? fieldErrors = null)
        : base(message)
    {
        FieldErrors = fieldErrors ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }
}

public sealed class ConflictException : Exception
{
    public ConflictException(string message) : base(message) { }
}

public sealed class NotFoundException : Exception
{
    public NotFoundException(string message) : base(message) { }
}

public static partial class InputValidator
{
    public static readonly string[] AllowedGenders = ["Male", "Female", "Other"];
    public static readonly string[] AllowedBloodGroups = ["A+", "A-", "B+", "B-", "AB+", "AB-", "O+", "O-", "Unknown"];
    public static readonly string[] AllowedDoctorStatuses = ["Active", "On Leave", "Inactive"];
    public static readonly string[] AllowedAppointmentStatuses = ["Scheduled", "Completed", "Cancelled"];
    public static readonly string[] AllowedAdmissionStatuses = ["Admitted", "Discharged"];
    public static readonly string[] AllowedPaymentMethods = ["Pending", "Cash", "Card", "Bank Transfer", "Insurance"];
    public static readonly string[] AllowedTransactionMethods = ["Cash", "Card", "Bank Transfer", "Insurance"];

    public static string RequireText(
        string? raw,
        string fieldName,
        string label,
        Dictionary<string, string> errors,
        int minLength = 1,
        int maxLength = 200)
    {
        string value = (raw ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(value))
        {
            errors[fieldName] = $"{label} is required and cannot be empty.";
            return string.Empty;
        }

        if (value.Length < minLength)
        {
            errors[fieldName] = $"{label} must be at least {minLength} characters.";
            return value;
        }

        if (value.Length > maxLength)
        {
            errors[fieldName] = $"{label} cannot exceed {maxLength} characters.";
            return value;
        }

        return value;
    }

    public static string OptionalText(string? raw, int maxLength = 400)
    {
        string value = (raw ?? string.Empty).Trim();
        return value.Length > maxLength ? value[..maxLength] : value;
    }

    public static string RequirePhone(string? raw, string fieldName, string label, Dictionary<string, string> errors)
    {
        string value = RequireText(raw, fieldName, label, errors, 7, 30);
        if (errors.ContainsKey(fieldName))
        {
            return value;
        }

        int digitCount = value.Count(char.IsDigit);
        if (digitCount < 7 || !PhonePattern().IsMatch(value))
        {
            errors[fieldName] = $"{label} must be a valid phone number (at least 7 digits).";
        }

        return value;
    }

    public static string ValidateEmail(string? raw, string fieldName, string label, bool required, Dictionary<string, string> errors)
    {
        string value = (raw ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(value))
        {
            if (required)
            {
                errors[fieldName] = $"{label} is required.";
            }
            return string.Empty;
        }

        if (value.Length > 120 || !EmailPattern().IsMatch(value))
        {
            errors[fieldName] = $"{label} must be a valid email address (for example, name@example.org).";
        }

        return value;
    }

    public static DateOnly RequireIsoDate(string? raw, string fieldName, string label, Dictionary<string, string> errors)
    {
        string value = (raw ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(value))
        {
            errors[fieldName] = $"{label} is required.";
            return default;
        }

        if (!DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly parsed))
        {
            errors[fieldName] = $"{label} must be a valid date in YYYY-MM-DD format.";
            return default;
        }

        return parsed;
    }

    public static DateOnly? OptionalIsoDate(string? raw, string fieldName, string label, Dictionary<string, string> errors)
    {
        string value = (raw ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        if (!DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly parsed))
        {
            errors[fieldName] = $"{label} must be a valid date in YYYY-MM-DD format.";
            return null;
        }

        return parsed;
    }

    public static string RequireTime24(string? raw, string fieldName, string label, Dictionary<string, string> errors)
    {
        string value = (raw ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(value))
        {
            errors[fieldName] = $"{label} is required.";
            return string.Empty;
        }

        if (!TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out TimeOnly parsed))
        {
            errors[fieldName] = $"{label} must be a valid time in HH:MM format (e.g., 09:30).";
            return value;
        }

        return parsed.ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    public static string RequireAllowed(
        string? raw,
        string[] allowed,
        string fieldName,
        string label,
        Dictionary<string, string> errors)
    {
        string value = (raw ?? string.Empty).Trim();
        string? match = allowed.FirstOrDefault(a => a.Equals(value, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            errors[fieldName] = $"{label} must be one of: {string.Join(", ", allowed)}.";
            return value;
        }

        return match;
    }

    public static int CalculateAge(string isoDate)
    {
        if (!DateOnly.TryParseExact(isoDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly dob))
        {
            return 0;
        }

        DateOnly today = DateOnly.FromDateTime(DateTime.Today);
        int age = today.Year - dob.Year;
        if (dob > today.AddYears(-age))
        {
            age--;
        }

        return Math.Max(0, age);
    }

    public static void ThrowIfAny(Dictionary<string, string> errors)
    {
        if (errors.Count > 0)
        {
            string summary = errors.Count == 1
                ? errors.Values.First()
                : $"Please fix the {errors.Count} validation issue(s): {string.Join(" ", errors.Values)}";
            throw new ValidationException(summary, errors);
        }
    }

    [GeneratedRegex(@"^[0-9+\-\s().]{7,30}$")]
    private static partial Regex PhonePattern();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailPattern();
}

public static class PasswordHasher
{
    private const int DefaultIterations = 100_000;
    private const int SaltSize = 16;
    private const int HashSize = 32;

    public static string Hash(string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            salt,
            DefaultIterations,
            HashAlgorithmName.SHA256,
            HashSize);

        return $"PBKDF2${DefaultIterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool Verify(string password, string storedHash)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(storedHash))
        {
            return false;
        }

        string[] parts = storedHash.Split('$');
        if (parts.Length == 4 &&
            parts[0] == "PBKDF2" &&
            int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int iterations) &&
            iterations > 0)
        {
            try
            {
                byte[] salt = Convert.FromBase64String(parts[2]);
                byte[] expected = Convert.FromBase64String(parts[3]);
                byte[] actual = Rfc2898DeriveBytes.Pbkdf2(
                    Encoding.UTF8.GetBytes(password),
                    salt,
                    iterations,
                    HashAlgorithmName.SHA256,
                    expected.Length);

                return CryptographicOperations.FixedTimeEquals(actual, expected);
            }
            catch
            {
                return false;
            }
        }

        return false;
    }
}

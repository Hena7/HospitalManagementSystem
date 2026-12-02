using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HospitalManagementSystem.Data;
using HospitalManagementSystem.Models;
using HospitalManagementSystem.Web;

namespace HospitalManagementSystem.Tests;

/// <summary>
/// Automated integration tests covering database seeding, authentication, validation,
/// CRUD operations, referential integrity, billing calculations, and HTTP API endpoints.
/// </summary>
public static class HospitalSystemTests
{
    public static async Task<int> RunAllAsync()
    {
        string tempDb = Path.Combine(Path.GetTempPath(), $"hms_test_{Guid.NewGuid():N}.db");
        int passed = 0;
        int failed = 0;

        void Check(string name, Func<bool> assertion)
        {
            try
            {
                if (assertion())
                {
                    passed++;
                    Console.WriteLine($"[PASS] {name}");
                }
                else
                {
                    failed++;
                    Console.WriteLine($"[FAIL] {name}");
                }
            }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine($"[FAIL] {name} -> {ex.GetType().Name}: {ex.Message}");
            }
        }

        void ExpectThrows<TException>(string name, Action action) where TException : Exception
        {
            try
            {
                action();
                failed++;
                Console.WriteLine($"[FAIL] {name} (expected {typeof(TException).Name}, no exception thrown)");
            }
            catch (TException)
            {
                passed++;
                Console.WriteLine($"[PASS] {name}");
            }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine($"[FAIL] {name} (expected {typeof(TException).Name}, got {ex.GetType().Name}: {ex.Message})");
            }
        }

        try
        {
            Console.WriteLine("Running Hospital Management System test suite...");
            var repo = new HospitalRepository(tempDb);

            // 1. Seeded data & Authentication
            Check("Initial sample data seeded", () =>
                repo.ListDepartments().Count == 6 &&
                repo.ListDoctors().Count == 8 &&
                repo.ListPatients().Count == 10 &&
                repo.ListAppointments().Count == 8 &&
                repo.ListAdmissions().Count == 6 &&
                repo.ListBills().Count == 7);

            Check("Login succeeds for valid admin credentials", () =>
            {
                var res = repo.Authenticate("admin", "Admin@123");
                return res.Success && res.User?.Role == "Administrator";
            });

            Check("Login fails for invalid password", () => !repo.Authenticate("admin", "WrongPass").Success);
            Check("Login fails for empty credentials", () => !repo.Authenticate("", "").Success);

            // 2. Department CRUD & FK guard
            ExpectThrows<ValidationException>("Department rejects empty name", () =>
                repo.CreateDepartment(new DepartmentInput { Name = "", Location = "Floor 1", Phone = "555-0199" }));

            ExpectThrows<ConflictException>("Department cannot be deleted when doctors exist", () =>
                repo.DeleteDepartment(1));

            var createdDept = repo.CreateDepartment(new DepartmentInput
            {
                Name = "Dermatology",
                Location = "Building D - Floor 1",
                Phone = "555-0190",
                HeadDoctorName = "Dr. Test Head"
            });
            Check("Department created & searchable", () =>
                repo.ListDepartments("Dermatology").Any(d => d.DepartmentId == createdDept.DepartmentId));

            var updatedDept = repo.UpdateDepartment(createdDept.DepartmentId, new DepartmentInput
            {
                DepartmentCode = createdDept.DepartmentCode,
                Name = "Dermatology & Allergy",
                Location = "Building D - Floor 2",
                Phone = "555-0191"
            });
            Check("Department updated", () => updatedDept.Name == "Dermatology & Allergy");

            // 3. Doctor CRUD & Validation
            ExpectThrows<ValidationException>("Doctor rejects invalid email", () =>
                repo.CreateDoctor(new DoctorInput
                {
                    FullName = "Dr. Bad Email",
                    Specialization = "Dermatologist",
                    DepartmentId = createdDept.DepartmentId,
                    Phone = "555-0299",
                    Email = "not-an-email",
                    ScheduleDays = "Mon-Fri"
                }));

            var createdDoc = repo.CreateDoctor(new DoctorInput
            {
                FullName = "Dr. Maya Sterling",
                Specialization = "Dermatologist",
                DepartmentId = createdDept.DepartmentId,
                Phone = "555-0290",
                Email = "m.sterling@oakridge-demo.org",
                ScheduleDays = "Mon-Fri 09:00-17:00",
                Status = "Active"
            });
            Check("Doctor created & filtered by department", () =>
                repo.ListDoctors(departmentId: createdDept.DepartmentId).Any(d => d.DoctorId == createdDoc.DoctorId));

            // 4. Patient CRUD & Validation
            ExpectThrows<ValidationException>("Patient rejects empty name", () =>
                repo.CreatePatient(new PatientInput
                {
                    FullName = "   ",
                    DateOfBirth = "1990-05-10",
                    Gender = "Male",
                    Phone = "555-0900",
                    Address = "1 Test St",
                    EmergencyContact = "Test (555-0901)"
                }));

            ExpectThrows<ValidationException>("Patient rejects future date of birth", () =>
                repo.CreatePatient(new PatientInput
                {
                    FullName = "Future Patient",
                    DateOfBirth = DateOnly.FromDateTime(DateTime.Today.AddDays(5)).ToString("yyyy-MM-dd"),
                    Gender = "Female",
                    Phone = "555-0900",
                    Address = "1 Test St",
                    EmergencyContact = "Test (555-0901)"
                }));

            var createdPatient = repo.CreatePatient(new PatientInput
            {
                FullName = "Jordan Mercer",
                DateOfBirth = "1992-03-15",
                Gender = "Male",
                BloodGroup = "O+",
                Phone = "555-0888",
                Email = "jordan.m@example.test",
                Address = "90 Oak Street, Oakridge",
                EmergencyContact = "Alex Mercer (555-0889)"
            });
            Check("Patient created & searchable", () =>
                repo.ListPatients("Jordan Mercer").Any(p => p.PatientId == createdPatient.PatientId));

            var updatedPatient = repo.UpdatePatient(createdPatient.PatientId, new PatientInput
            {
                PatientCode = createdPatient.PatientCode,
                FullName = "Jordan A. Mercer",
                DateOfBirth = "1992-03-15",
                Gender = "Male",
                BloodGroup = "O+",
                Phone = "555-0887",
                Email = "jordan.m@example.test",
                Address = "92 Oak Street, Oakridge",
                EmergencyContact = "Alex Mercer (555-0889)"
            });
            Check("Patient updated", () => updatedPatient.FullName == "Jordan A. Mercer");

            // 5. Appointments & Double-booking conflict
            var createdAppt = repo.CreateAppointment(new AppointmentInput
            {
                PatientId = createdPatient.PatientId,
                DoctorId = createdDoc.DoctorId,
                DepartmentId = createdDept.DepartmentId,
                AppointmentDate = "2026-12-15",
                AppointmentTime = "10:00",
                Reason = "Initial dermatology consult"
            });
            Check("Appointment scheduled", () => createdAppt.Status == "Scheduled");

            ExpectThrows<ConflictException>("Appointment prevents doctor double-booking", () =>
                repo.CreateAppointment(new AppointmentInput
                {
                    PatientId = 1,
                    DoctorId = createdDoc.DoctorId,
                    DepartmentId = createdDept.DepartmentId,
                    AppointmentDate = "2026-12-15",
                    AppointmentTime = "10:00",
                    Reason = "Conflicting slot"
                }));

            var cancelledAppt = repo.UpdateAppointmentStatus(createdAppt.AppointmentId, "Cancelled");
            Check("Appointment cancelled", () => cancelledAppt.Status == "Cancelled");

            // 6. Admissions & Discharge validation
            var createdAdm = repo.CreateAdmission(new AdmissionInput
            {
                PatientId = createdPatient.PatientId,
                DoctorId = createdDoc.DoctorId,
                DepartmentId = createdDept.DepartmentId,
                WardRoom = "Ward D - Room 101",
                AdmissionDate = "2026-12-10",
                DiagnosisSummary = "Severe allergic reaction monitoring"
            });
            Check("Admission recorded as Admitted", () => createdAdm.Status == "Admitted");

            ExpectThrows<ConflictException>("Prevents duplicate active admission for same patient", () =>
                repo.CreateAdmission(new AdmissionInput
                {
                    PatientId = createdPatient.PatientId,
                    DoctorId = createdDoc.DoctorId,
                    DepartmentId = createdDept.DepartmentId,
                    WardRoom = "Ward D - Room 102",
                    AdmissionDate = "2026-12-11",
                    DiagnosisSummary = "Duplicate admission"
                }));

            ExpectThrows<ValidationException>("Discharge rejects date earlier than admission date", () =>
                repo.DischargeAdmission(createdAdm.AdmissionId, new DischargeInput
                {
                    DischargeDate = "2026-12-09"
                }));

            var dischargedAdm = repo.DischargeAdmission(createdAdm.AdmissionId, new DischargeInput
            {
                DischargeDate = "2026-12-12",
                DiagnosisSummary = "Resolved and discharged"
            });
            Check("Admission discharged successfully", () =>
                dischargedAdm.Status == "Discharged" && dischargedAdm.DischargeDate == "2026-12-12");

            // 7. Billing & Payment
            ExpectThrows<ValidationException>("Billing rejects amount paid exceeding service charges", () =>
                repo.CreateBill(new BillingInput
                {
                    PatientId = createdPatient.PatientId,
                    ServiceDescription = "Consultation",
                    ServiceCharges = 100m,
                    AmountPaid = 150m,
                    PaymentDate = "2026-12-12",
                    PaymentMethod = "Card"
                }, "Tester"));

            var createdBill = repo.CreateBill(new BillingInput
            {
                PatientId = createdPatient.PatientId,
                AppointmentId = createdAppt.AppointmentId,
                AdmissionId = createdAdm.AdmissionId,
                ServiceDescription = "Inpatient Observation & Consult",
                ServiceCharges = 500m,
                AmountPaid = 200m,
                PaymentDate = "2026-12-12",
                PaymentMethod = "Card"
            }, "Tester");
            Check("Billing partial status & balance computed", () =>
                createdBill.Status == "Partial" && createdBill.OutstandingBalance == 300m);

            var paidBill = repo.RecordPayment(createdBill.BillId, new PaymentInput
            {
                Amount = 300m,
                PaymentDate = "2026-12-13",
                PaymentMethod = "Cash",
                ReferenceNote = "Final settlement"
            }, "Tester");
            Check("Billing full payment updates status to Paid & balance to 0", () =>
                paidBill.Status == "Paid" &&
                paidBill.OutstandingBalance == 0m &&
                repo.ListPaymentTransactions(createdBill.BillId).Count == 2);

            // Cleanup created test records in reverse dependency order
            ExpectThrows<ConflictException>("Patient with linked records cannot be deleted", () =>
                repo.DeletePatient(createdPatient.PatientId));

            repo.DeleteBill(createdBill.BillId);
            repo.DeleteAdmission(createdAdm.AdmissionId);
            repo.DeleteAppointment(createdAppt.AppointmentId);
            repo.DeletePatient(createdPatient.PatientId);
            repo.DeleteDoctor(createdDoc.DoctorId);
            repo.DeleteDepartment(createdDept.DepartmentId);
            Check("Clean cascading/ordered deletion leaves seeded state intact", () =>
                repo.ListPatients().Count == 10 &&
                repo.ListDoctors().Count == 8 &&
                repo.ListDepartments().Count == 6);

            // 8. End-to-End HTTP API & Auth Cookie Tests
            using var server = new HospitalWebServer(repo);
            string baseUrl = server.Start(5180);

            var cookieContainer = new CookieContainer();
            using var handler = new HttpClientHandler { CookieContainer = cookieContainer };
            using var client = new HttpClient(handler) { BaseAddress = new Uri(baseUrl) };

            var homeRes = await client.GetAsync("/");
            string homeHtml = await homeRes.Content.ReadAsStringAsync();
            Check("HTTP GET / serves Web UI HTML", () =>
                homeRes.StatusCode == HttpStatusCode.OK && homeHtml.Contains("Oakridge General Hospital"));

            var unauthRes = await client.GetAsync("/api/patients");
            Check("HTTP GET /api/patients requires authentication (401)", () =>
                unauthRes.StatusCode == HttpStatusCode.Unauthorized);

            var badLogin = await client.PostAsJsonAsync("/api/auth/login", new { username = "admin", password = "bad" });
            Check("HTTP POST /api/auth/login rejects invalid credentials (401)", () =>
                badLogin.StatusCode == HttpStatusCode.Unauthorized);

            var goodLogin = await client.PostAsJsonAsync("/api/auth/login", new { username = "admin", password = "Admin@123" });
            Check("HTTP POST /api/auth/login succeeds (200)", () => goodLogin.StatusCode == HttpStatusCode.OK);

            var invalidCreate = await client.PostAsJsonAsync("/api/patients", new { fullName = "" });
            string invalidBody = await invalidCreate.Content.ReadAsStringAsync();
            Check("HTTP POST /api/patients returns 400 validation errors", () =>
                invalidCreate.StatusCode == HttpStatusCode.BadRequest && invalidBody.Contains("fieldErrors"));

            var apiCreate = await client.PostAsJsonAsync("/api/patients", new
            {
                fullName = "HTTP Test Patient",
                dateOfBirth = "1990-01-01",
                gender = "Female",
                bloodGroup = "A+",
                phone = "555-0911",
                email = "http.test@example.test",
                address = "10 Api Way",
                emergencyContact = "Sam (555-0912)"
            });
            string apiCreateJson = await apiCreate.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(apiCreateJson);
            int httpPatientId = doc.RootElement.GetProperty("record").GetProperty("patientId").GetInt32();
            Check("HTTP POST /api/patients creates patient (201)", () =>
                apiCreate.StatusCode == HttpStatusCode.Created && httpPatientId > 0);

            var apiSearch = await client.GetAsync("/api/patients?search=HTTP%20Test");
            string apiSearchJson = await apiSearch.Content.ReadAsStringAsync();
            Check("HTTP GET /api/patients?search= finds created patient", () =>
                apiSearch.StatusCode == HttpStatusCode.OK && apiSearchJson.Contains("HTTP Test Patient"));

            var apiReports = await client.GetAsync("/api/reports");
            Check("HTTP GET /api/reports returns 200 OK", () => apiReports.StatusCode == HttpStatusCode.OK);

            var apiDelete = await client.DeleteAsync($"/api/patients/{httpPatientId}");
            Check("HTTP DELETE /api/patients/{id} deletes test patient (200)", () => apiDelete.StatusCode == HttpStatusCode.OK);

            var logoutRes = await client.PostAsync("/api/auth/logout", null);
            var afterLogout = await client.GetAsync("/api/patients");
            Check("HTTP POST /api/auth/logout clears session", () =>
                logoutRes.StatusCode == HttpStatusCode.OK && afterLogout.StatusCode == HttpStatusCode.Unauthorized);

            Console.WriteLine();
            Console.WriteLine($"Test Summary: {passed} passed, {failed} failed.");
            return failed == 0 ? 0 : 1;
        }
        finally
        {
            foreach (string path in new[] { tempDb, tempDb + "-wal", tempDb + "-shm" })
            {
                if (File.Exists(path))
                {
                    try { File.Delete(path); } catch { /* ignore cleanup */ }
                }
            }
        }
    }
}

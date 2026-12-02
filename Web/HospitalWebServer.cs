using System.Collections.Concurrent;
using System.Collections.Specialized;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HospitalManagementSystem.Data;
using HospitalManagementSystem.Models;

namespace HospitalManagementSystem.Web;

/// <summary>
/// Embedded HTTP server hosting the Hospital Management System Web UI and REST JSON API.
/// </summary>
public sealed class HospitalWebServer : IDisposable
{
    private const string SessionCookieName = "hms_session";
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(8);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly HospitalRepository _repo;
    private readonly string _wwwrootDir;
    private readonly ConcurrentDictionary<string, SessionEntry> _sessions = new();

    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _listenTask;

    public string Url { get; private set; } = string.Empty;

    private sealed record SessionEntry(UserSessionInfo User, DateTime ExpiresUtc);

    public HospitalWebServer(HospitalRepository repo, string? wwwrootDir = null)
    {
        _repo = repo;
        _wwwrootDir = wwwrootDir ?? ResolveWwwrootDir();
    }

    public string Start(int preferredPort = 5080)
    {
        _cts = new CancellationTokenSource();

        for (int port = preferredPort; port < preferredPort + 50; port++)
        {
            var candidate = new HttpListener();
            candidate.Prefixes.Add($"http://127.0.0.1:{port}/");
            candidate.Prefixes.Add($"http://localhost:{port}/");
            try
            {
                candidate.Start();
                _listener = candidate;
                Url = $"http://127.0.0.1:{port}/";
                break;
            }
            catch
            {
                candidate.Close();
            }
        }

        if (_listener is null || !_listener.IsListening)
        {
            throw new InvalidOperationException("Failed to bind HttpListener to an available local port.");
        }

        _listenTask = Task.Run(() => ListenLoopAsync(_cts.Token));
        return Url;
    }

    public void Stop()
    {
        _cts?.Cancel();
        if (_listener is not null && _listener.IsListening)
        {
            _listener.Stop();
        }
        _listener?.Close();
        try
        {
            _listenTask?.Wait(TimeSpan.FromSeconds(2));
        }
        catch
        {
            // Ignore shutdown cancellation errors.
        }
    }

    public void Dispose()
    {
        Stop();
        _cts?.Dispose();
    }

    private async Task ListenLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested && _listener is not null && _listener.IsListening)
        {
            try
            {
                HttpListenerContext ctx = await _listener.GetContextAsync();
                _ = Task.Run(() => HandleContextAsync(ctx), token);
            }
            catch (HttpListenerException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
        }
    }

    private async Task HandleContextAsync(HttpListenerContext ctx)
    {
        HttpListenerRequest req = ctx.Request;
        HttpListenerResponse res = ctx.Response;
        string path = req.Url?.AbsolutePath ?? "/";
        string method = req.HttpMethod.ToUpperInvariant();

        try
        {
            if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
            {
                await HandleApiAsync(req, res, method, path);
                return;
            }

            if (method == "GET")
            {
                await ServeStaticFileAsync(res, path);
                return;
            }

            await WriteJsonErrorAsync(res, HttpStatusCode.MethodNotAllowed, "Method not allowed.");
        }
        catch (ValidationException ex)
        {
            await WriteJsonAsync(res, HttpStatusCode.BadRequest, new
            {
                message = ex.Message,
                fieldErrors = ex.FieldErrors
            });
        }
        catch (ConflictException ex)
        {
            await WriteJsonErrorAsync(res, HttpStatusCode.Conflict, ex.Message);
        }
        catch (NotFoundException ex)
        {
            await WriteJsonErrorAsync(res, HttpStatusCode.NotFound, ex.Message);
        }
        catch (JsonException)
        {
            await WriteJsonErrorAsync(res, HttpStatusCode.BadRequest, "Invalid request data format.");
        }
        catch (Exception ex)
        {
            await WriteJsonErrorAsync(res, HttpStatusCode.InternalServerError, $"Server error: {ex.Message}");
        }
    }

    private async Task HandleApiAsync(HttpListenerRequest req, HttpListenerResponse res, string method, string path)
    {
        string normalized = path.TrimEnd('/');
        if (normalized.Equals("/api/health", StringComparison.OrdinalIgnoreCase) && method == "GET")
        {
            await WriteJsonAsync(res, HttpStatusCode.OK, new { status = "ok", prototype = true });
            return;
        }

        if (normalized.Equals("/api/auth/login", StringComparison.OrdinalIgnoreCase) && method == "POST")
        {
            var loginReq = await ReadJsonBodyAsync<LoginRequest>(req);
            LoginResult result = _repo.Authenticate(loginReq.Username, loginReq.Password);
            if (!result.Success || result.User is null)
            {
                await WriteJsonAsync(res, HttpStatusCode.Unauthorized, new { success = false, message = result.Message });
                return;
            }

            string token = CreateSession(result.User);
            SetSessionCookie(res, token);
            await WriteJsonAsync(res, HttpStatusCode.OK, new
            {
                success = true,
                message = result.Message,
                user = result.User
            });
            return;
        }

        if (normalized.Equals("/api/auth/logout", StringComparison.OrdinalIgnoreCase) && method == "POST")
        {
            string? token = ExtractSessionToken(req);
            if (!string.IsNullOrEmpty(token))
            {
                _sessions.TryRemove(token, out _);
            }
            ClearSessionCookie(res);
            await WriteJsonAsync(res, HttpStatusCode.OK, new { success = true, message = "Signed out successfully." });
            return;
        }

        UserSessionInfo? currentUser = GetAuthenticatedUser(req);
        if (currentUser is null)
        {
            await WriteJsonErrorAsync(res, HttpStatusCode.Unauthorized, "Authentication required. Please log in.");
            return;
        }

        if (normalized.Equals("/api/auth/me", StringComparison.OrdinalIgnoreCase) && method == "GET")
        {
            await WriteJsonAsync(res, HttpStatusCode.OK, new { user = currentUser });
            return;
        }

        if (normalized.Equals("/api/dashboard", StringComparison.OrdinalIgnoreCase) && method == "GET")
        {
            await WriteJsonAsync(res, HttpStatusCode.OK, _repo.GetDashboardSummary());
            return;
        }

        if (normalized.Equals("/api/reports", StringComparison.OrdinalIgnoreCase) && method == "GET")
        {
            await WriteJsonAsync(res, HttpStatusCode.OK, _repo.GetReportsBundle());
            return;
        }

        string[] segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        // Expected patterns: ["api", "<resource>"] or ["api", "<resource>", "<id>"] or ["api", "<resource>", "<id>", "<action>"]
        if (segments.Length < 2)
        {
            await WriteJsonErrorAsync(res, HttpStatusCode.NotFound, "API endpoint not found.");
            return;
        }

        string resource = segments[1].ToLowerInvariant();
        NameValueCollection query = req.QueryString;

        switch (resource)
        {
            case "departments":
                await HandleDepartmentsAsync(req, res, method, segments, query);
                return;
            case "doctors":
                await HandleDoctorsAsync(req, res, method, segments, query);
                return;
            case "patients":
                await HandlePatientsAsync(req, res, method, segments, query);
                return;
            case "appointments":
                await HandleAppointmentsAsync(req, res, method, segments, query);
                return;
            case "admissions":
                await HandleAdmissionsAsync(req, res, method, segments, query);
                return;
            case "billing":
                await HandleBillingAsync(req, res, method, segments, query, currentUser);
                return;
            default:
                await WriteJsonErrorAsync(res, HttpStatusCode.NotFound, "API resource not found.");
                return;
        }
    }

    private async Task HandleDepartmentsAsync(HttpListenerRequest req, HttpListenerResponse res, string method, string[] segments, NameValueCollection query)
    {
        if (segments.Length == 2 && method == "GET")
        {
            await WriteJsonAsync(res, HttpStatusCode.OK, _repo.ListDepartments(query["search"]));
            return;
        }
        if (segments.Length == 2 && method == "POST")
        {
            var input = await ReadJsonBodyAsync<DepartmentInput>(req);
            var created = _repo.CreateDepartment(input);
            await WriteJsonAsync(res, HttpStatusCode.Created, new { message = $"Department '{created.Name}' added successfully.", record = created });
            return;
        }
        if (segments.Length == 3 && TryParseId(segments[2], out int id))
        {
            if (method == "PUT")
            {
                var input = await ReadJsonBodyAsync<DepartmentInput>(req);
                var updated = _repo.UpdateDepartment(id, input);
                await WriteJsonAsync(res, HttpStatusCode.OK, new { message = $"Department '{updated.Name}' updated successfully.", record = updated });
                return;
            }
            if (method == "DELETE")
            {
                _repo.DeleteDepartment(id);
                await WriteJsonAsync(res, HttpStatusCode.OK, new { message = "Department deleted successfully." });
                return;
            }
        }

        await WriteJsonErrorAsync(res, HttpStatusCode.NotFound, "Department endpoint not found.");
    }

    private async Task HandleDoctorsAsync(HttpListenerRequest req, HttpListenerResponse res, string method, string[] segments, NameValueCollection query)
    {
        if (segments.Length == 2 && method == "GET")
        {
            int? deptId = int.TryParse(query["departmentId"], out int parsed) && parsed > 0 ? parsed : null;
            await WriteJsonAsync(res, HttpStatusCode.OK, _repo.ListDoctors(query["search"], deptId, query["status"]));
            return;
        }
        if (segments.Length == 2 && method == "POST")
        {
            var input = await ReadJsonBodyAsync<DoctorInput>(req);
            var created = _repo.CreateDoctor(input);
            await WriteJsonAsync(res, HttpStatusCode.Created, new { message = $"Doctor '{created.FullName}' registered successfully.", record = created });
            return;
        }
        if (segments.Length == 3 && TryParseId(segments[2], out int id))
        {
            if (method == "PUT")
            {
                var input = await ReadJsonBodyAsync<DoctorInput>(req);
                var updated = _repo.UpdateDoctor(id, input);
                await WriteJsonAsync(res, HttpStatusCode.OK, new { message = $"Doctor '{updated.FullName}' updated successfully.", record = updated });
                return;
            }
            if (method == "DELETE")
            {
                _repo.DeleteDoctor(id);
                await WriteJsonAsync(res, HttpStatusCode.OK, new { message = "Doctor record deleted successfully." });
                return;
            }
        }

        await WriteJsonErrorAsync(res, HttpStatusCode.NotFound, "Doctor endpoint not found.");
    }

    private async Task HandlePatientsAsync(HttpListenerRequest req, HttpListenerResponse res, string method, string[] segments, NameValueCollection query)
    {
        if (segments.Length == 2 && method == "GET")
        {
            await WriteJsonAsync(res, HttpStatusCode.OK, _repo.ListPatients(query["search"], query["gender"]));
            return;
        }
        if (segments.Length == 2 && method == "POST")
        {
            var input = await ReadJsonBodyAsync<PatientInput>(req);
            var created = _repo.CreatePatient(input);
            await WriteJsonAsync(res, HttpStatusCode.Created, new { message = $"Patient '{created.FullName}' ({created.PatientCode}) registered successfully.", record = created });
            return;
        }
        if (segments.Length == 3 && TryParseId(segments[2], out int id))
        {
            if (method == "GET")
            {
                await WriteJsonAsync(res, HttpStatusCode.OK, _repo.GetPatientDetails(id));
                return;
            }
            if (method == "PUT")
            {
                var input = await ReadJsonBodyAsync<PatientInput>(req);
                var updated = _repo.UpdatePatient(id, input);
                await WriteJsonAsync(res, HttpStatusCode.OK, new { message = $"Patient '{updated.FullName}' updated successfully.", record = updated });
                return;
            }
            if (method == "DELETE")
            {
                _repo.DeletePatient(id);
                await WriteJsonAsync(res, HttpStatusCode.OK, new { message = "Patient record deleted successfully." });
                return;
            }
        }

        await WriteJsonErrorAsync(res, HttpStatusCode.NotFound, "Patient endpoint not found.");
    }

    private async Task HandleAppointmentsAsync(HttpListenerRequest req, HttpListenerResponse res, string method, string[] segments, NameValueCollection query)
    {
        if (segments.Length == 2 && method == "GET")
        {
            await WriteJsonAsync(res, HttpStatusCode.OK, _repo.ListAppointments(query["search"], query["status"], query["date"]));
            return;
        }
        if (segments.Length == 2 && method == "POST")
        {
            var input = await ReadJsonBodyAsync<AppointmentInput>(req);
            var created = _repo.CreateAppointment(input);
            await WriteJsonAsync(res, HttpStatusCode.Created, new { message = $"Appointment {created.AppointmentCode} scheduled for {created.PatientName}.", record = created });
            return;
        }
        if (segments.Length == 3 && TryParseId(segments[2], out int id))
        {
            if (method == "PUT")
            {
                var input = await ReadJsonBodyAsync<AppointmentInput>(req);
                var updated = _repo.UpdateAppointment(id, input);
                await WriteJsonAsync(res, HttpStatusCode.OK, new { message = $"Appointment {updated.AppointmentCode} updated successfully.", record = updated });
                return;
            }
            if (method == "DELETE")
            {
                _repo.DeleteAppointment(id);
                await WriteJsonAsync(res, HttpStatusCode.OK, new { message = "Appointment deleted successfully." });
                return;
            }
        }
        if (segments.Length == 4 && TryParseId(segments[2], out int statusId) && segments[3].Equals("status", StringComparison.OrdinalIgnoreCase) && method == "POST")
        {
            var body = await ReadJsonBodyAsync<StatusUpdatePayload>(req);
            var updated = _repo.UpdateAppointmentStatus(statusId, body.Status ?? string.Empty);
            await WriteJsonAsync(res, HttpStatusCode.OK, new { message = $"Appointment {updated.AppointmentCode} marked as {updated.Status}.", record = updated });
            return;
        }

        await WriteJsonErrorAsync(res, HttpStatusCode.NotFound, "Appointment endpoint not found.");
    }

    private async Task HandleAdmissionsAsync(HttpListenerRequest req, HttpListenerResponse res, string method, string[] segments, NameValueCollection query)
    {
        if (segments.Length == 2 && method == "GET")
        {
            await WriteJsonAsync(res, HttpStatusCode.OK, _repo.ListAdmissions(query["search"], query["status"]));
            return;
        }
        if (segments.Length == 2 && method == "POST")
        {
            var input = await ReadJsonBodyAsync<AdmissionInput>(req);
            var created = _repo.CreateAdmission(input);
            await WriteJsonAsync(res, HttpStatusCode.Created, new { message = $"Patient '{created.PatientName}' admitted to {created.WardRoom} ({created.AdmissionCode}).", record = created });
            return;
        }
        if (segments.Length == 3 && TryParseId(segments[2], out int id))
        {
            if (method == "PUT")
            {
                var input = await ReadJsonBodyAsync<AdmissionInput>(req);
                var updated = _repo.UpdateAdmission(id, input);
                await WriteJsonAsync(res, HttpStatusCode.OK, new { message = $"Admission {updated.AdmissionCode} updated successfully.", record = updated });
                return;
            }
            if (method == "DELETE")
            {
                _repo.DeleteAdmission(id);
                await WriteJsonAsync(res, HttpStatusCode.OK, new { message = "Admission record deleted successfully." });
                return;
            }
        }
        if (segments.Length == 4 && TryParseId(segments[2], out int disId) && segments[3].Equals("discharge", StringComparison.OrdinalIgnoreCase) && method == "POST")
        {
            var input = await ReadJsonBodyAsync<DischargeInput>(req);
            var updated = _repo.DischargeAdmission(disId, input);
            await WriteJsonAsync(res, HttpStatusCode.OK, new { message = $"Patient '{updated.PatientName}' discharged on {updated.DischargeDate}.", record = updated });
            return;
        }

        await WriteJsonErrorAsync(res, HttpStatusCode.NotFound, "Admission endpoint not found.");
    }

    private async Task HandleBillingAsync(HttpListenerRequest req, HttpListenerResponse res, string method, string[] segments, NameValueCollection query, UserSessionInfo currentUser)
    {
        if (segments.Length == 2 && method == "GET")
        {
            await WriteJsonAsync(res, HttpStatusCode.OK, _repo.ListBills(query["search"], query["status"]));
            return;
        }
        if (segments.Length == 2 && method == "POST")
        {
            var input = await ReadJsonBodyAsync<BillingInput>(req);
            var created = _repo.CreateBill(input, currentUser.FullName);
            await WriteJsonAsync(res, HttpStatusCode.Created, new { message = $"Invoice {created.InvoiceNumber} created successfully.", record = created });
            return;
        }
        if (segments.Length == 3 && TryParseId(segments[2], out int id))
        {
            if (method == "PUT")
            {
                var input = await ReadJsonBodyAsync<BillingInput>(req);
                var updated = _repo.UpdateBill(id, input);
                await WriteJsonAsync(res, HttpStatusCode.OK, new { message = $"Invoice {updated.InvoiceNumber} updated successfully.", record = updated });
                return;
            }
            if (method == "DELETE")
            {
                _repo.DeleteBill(id);
                await WriteJsonAsync(res, HttpStatusCode.OK, new { message = "Billing record deleted successfully." });
                return;
            }
        }
        if (segments.Length == 4 && TryParseId(segments[2], out int billId) && segments[3].Equals("payments", StringComparison.OrdinalIgnoreCase))
        {
            if (method == "GET")
            {
                await WriteJsonAsync(res, HttpStatusCode.OK, _repo.ListPaymentTransactions(billId));
                return;
            }
            if (method == "POST")
            {
                var input = await ReadJsonBodyAsync<PaymentInput>(req);
                var updated = _repo.RecordPayment(billId, input, currentUser.FullName);
                await WriteJsonAsync(res, HttpStatusCode.OK, new
                {
                    message = $"Payment recorded for {updated.InvoiceNumber}. Remaining balance: ${updated.OutstandingBalance:F2}.",
                    record = updated
                });
                return;
            }
        }

        await WriteJsonErrorAsync(res, HttpStatusCode.NotFound, "Billing endpoint not found.");
    }

    private sealed class StatusUpdatePayload
    {
        public string? Status { get; set; }
    }

    private async Task ServeStaticFileAsync(HttpListenerResponse res, string requestPath)
    {
        string relative = requestPath.TrimStart('/');
        if (string.IsNullOrEmpty(relative) || relative.Equals("login", StringComparison.OrdinalIgnoreCase))
        {
            relative = "index.html";
        }

        string rootFull = Path.GetFullPath(_wwwrootDir);
        string targetFull = Path.GetFullPath(Path.Combine(rootFull, relative));

        if (!targetFull.StartsWith(rootFull, StringComparison.Ordinal))
        {
            res.StatusCode = (int)HttpStatusCode.Forbidden;
            res.Close();
            return;
        }

        if (!File.Exists(targetFull))
        {
            // Fallback to SPA shell for client-side navigation routes without file extensions
            if (!Path.HasExtension(relative))
            {
                targetFull = Path.Combine(rootFull, "index.html");
            }
            else
            {
                res.StatusCode = (int)HttpStatusCode.NotFound;
                res.Close();
                return;
            }
        }

        byte[] content = await File.ReadAllBytesAsync(targetFull);
        res.StatusCode = (int)HttpStatusCode.OK;
        res.ContentType = GetContentType(targetFull);
        res.ContentEncoding = Encoding.UTF8;
        res.ContentLength64 = content.Length;
        await res.OutputStream.WriteAsync(content);
        res.Close();
    }

    private string CreateSession(UserSessionInfo user)
    {
        byte[] bytes = RandomNumberGenerator.GetBytes(32);
        string token = Convert.ToHexString(bytes);
        _sessions[token] = new SessionEntry(user, DateTime.UtcNow.Add(SessionLifetime));
        return token;
    }

    private UserSessionInfo? GetAuthenticatedUser(HttpListenerRequest req)
    {
        string? token = ExtractSessionToken(req);
        if (string.IsNullOrEmpty(token) || !_sessions.TryGetValue(token, out SessionEntry? entry))
        {
            return null;
        }

        if (entry.ExpiresUtc < DateTime.UtcNow)
        {
            _sessions.TryRemove(token, out _);
            return null;
        }

        return entry.User;
    }

    private static string? ExtractSessionToken(HttpListenerRequest req)
    {
        Cookie? cookie = req.Cookies[SessionCookieName];
        if (cookie is not null && !string.IsNullOrWhiteSpace(cookie.Value))
        {
            return cookie.Value;
        }

        string? rawCookieHeader = req.Headers["Cookie"];
        if (!string.IsNullOrWhiteSpace(rawCookieHeader))
        {
            foreach (string part in rawCookieHeader.Split(';', StringSplitOptions.TrimEntries))
            {
                if (part.StartsWith(SessionCookieName + "=", StringComparison.Ordinal))
                {
                    return part[(SessionCookieName.Length + 1)..];
                }
            }
        }

        string? auth = req.Headers["Authorization"];
        if (!string.IsNullOrWhiteSpace(auth) && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return auth["Bearer ".Length..].Trim();
        }

        return null;
    }

    private static void SetSessionCookie(HttpListenerResponse res, string token)
    {
        res.Headers.Add("Set-Cookie", $"{SessionCookieName}={token}; Path=/; HttpOnly; SameSite=Lax");
    }

    private static void ClearSessionCookie(HttpListenerResponse res)
    {
        res.Headers.Add("Set-Cookie", $"{SessionCookieName}=; Path=/; HttpOnly; SameSite=Lax; Max-Age=0");
    }

    private static async Task<T> ReadJsonBodyAsync<T>(HttpListenerRequest req) where T : class, new()
    {
        using var reader = new StreamReader(req.InputStream, req.ContentEncoding ?? Encoding.UTF8);
        string raw = await reader.ReadToEndAsync();
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new T();
        }

        return JsonSerializer.Deserialize<T>(raw, JsonOptions) ?? new T();
    }

    private static async Task WriteJsonErrorAsync(HttpListenerResponse res, HttpStatusCode status, string message)
    {
        await WriteJsonAsync(res, status, new { message });
    }

    private static async Task WriteJsonAsync(HttpListenerResponse res, HttpStatusCode status, object payload)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload, JsonOptions));
        res.StatusCode = (int)status;
        res.ContentType = "application/json; charset=utf-8";
        res.ContentEncoding = Encoding.UTF8;
        res.Headers["Cache-Control"] = "no-store";
        res.ContentLength64 = bytes.Length;
        await res.OutputStream.WriteAsync(bytes);
        res.Close();
    }

    private static bool TryParseId(string raw, out int id) => int.TryParse(raw, out id) && id > 0;

    private static string GetContentType(string filePath) => Path.GetExtension(filePath).ToLowerInvariant() switch
    {
        ".html" => "text/html; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".js" => "application/javascript; charset=utf-8",
        ".json" => "application/json; charset=utf-8",
        ".svg" => "image/svg+xml",
        ".png" => "image/png",
        _ => "application/octet-stream"
    };

    private static string ResolveWwwrootDir()
    {
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                string direct = Path.Combine(dir.FullName, "wwwroot");
                if (File.Exists(Path.Combine(direct, "index.html")))
                {
                    return direct;
                }

                string sub = Path.Combine(dir.FullName, "HospitalManagementSystem", "wwwroot");
                if (File.Exists(Path.Combine(sub, "index.html")))
                {
                    return sub;
                }

                dir = dir.Parent;
            }
        }

        throw new DirectoryNotFoundException("Could not locate wwwroot/index.html.");
    }
}

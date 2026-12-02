(() => {
  "use strict";

  const state = {
    user: null,
    view: "dashboard",
    reportTab: "patients",
    departments: [],
    doctors: [],
    patients: [],
    appointments: [],
    admissions: [],
    bills: [],
    dashboard: null,
    reports: null,
    filters: {
      patients: { search: "", gender: "" },
      doctors: { search: "", departmentId: "", status: "" },
      departments: { search: "" },
      appointments: { search: "", status: "", date: "" },
      admissions: { search: "", status: "" },
      billing: { search: "", status: "" }
    }
  };

  const VIEW_META = {
    dashboard: { title: "Dashboard", subtitle: "Real-time overview of hospital operations", actionLabel: "+ Register Patient", action: () => openPatientModal() },
    patients: { title: "Patient Management", subtitle: "Register, search, view, update, and manage patient records", actionLabel: "+ Register Patient", action: () => openPatientModal() },
    doctors: { title: "Doctor Management", subtitle: "Manage physicians, specializations, schedules, and contact details", actionLabel: "+ Add Doctor", action: () => openDoctorModal() },
    departments: { title: "Department Management", subtitle: "Organize clinical departments, wards, and laboratory units", actionLabel: "+ Add Department", action: () => openDepartmentModal() },
    appointments: { title: "Appointment Management", subtitle: "Schedule, update, complete, and cancel patient appointments", actionLabel: "+ Schedule Appointment", action: () => openAppointmentModal() },
    admissions: { title: "Admission Management", subtitle: "Track inpatient ward/room assignments, admission dates, and discharges", actionLabel: "+ Admit Patient", action: () => openAdmissionModal() },
    billing: { title: "Billing & Payment", subtitle: "Manage service charges, payments, payment dates, and outstanding balances", actionLabel: "+ Create Invoice", action: () => openBillingModal() },
    reports: { title: "Reports & Analytics", subtitle: "Operational summaries, patient directories, financial balances, and CSV export", actionLabel: "Print Report", action: () => window.print() }
  };

  // =========================================================================
  // DOM Helpers & Utilities
  // =========================================================================

  const $ = (id) => document.getElementById(id);

  function esc(val) {
    if (val === null || val === undefined) return "";
    return String(val)
      .replace(/&/g, "&amp;")
      .replace(/</g, "&lt;")
      .replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;")
      .replace(/'/g, "&#39;");
  }

  function money(num) {
    const n = Number(num || 0);
    return "$" + n.toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  }

  function todayIso() {
    const d = new Date();
    const y = d.getFullYear();
    const m = String(d.getMonth() + 1).padStart(2, "0");
    const day = String(d.getDate()).padStart(2, "0");
    return `${y}-${m}-${day}`;
  }

  function statusBadge(status) {
    const s = String(status || "");
    const map = {
      Active: "badge-success",
      Completed: "badge-success",
      Paid: "badge-success",
      Discharged: "badge-neutral",
      Scheduled: "badge-info",
      Admitted: "badge-warning",
      Partial: "badge-warning",
      "On Leave": "badge-neutral",
      Inactive: "badge-danger",
      Cancelled: "badge-danger",
      Unpaid: "badge-danger"
    };
    const cls = map[s] || "badge-neutral";
    return `<span class="badge ${cls}">${esc(s)}</span>`;
  }

  function debounce(fn, delay = 220) {
    let timer = null;
    return (...args) => {
      clearTimeout(timer);
      timer = setTimeout(() => fn(...args), delay);
    };
  }

  function showToast(message, type = "success") {
    const container = $("toastContainer");
    const toast = document.createElement("div");
    toast.className = `toast ${type}`;
    toast.innerHTML = `
      <span>${esc(message)}</span>
      <button type="button" class="toast-close" aria-label="Dismiss">&times;</button>
    `;
    toast.querySelector(".toast-close").addEventListener("click", () => toast.remove());
    container.appendChild(toast);
    setTimeout(() => {
      if (toast.parentNode) toast.remove();
    }, 4500);
  }

  async function api(path, options = {}) {
    const res = await fetch(path, {
      credentials: "same-origin",
      headers: {
        "Content-Type": "application/json",
        ...(options.headers || {})
      },
      ...options
    });

    let data = null;
    try {
      data = await res.json();
    } catch {
      data = null;
    }

    if (res.status === 401 && !path.startsWith("/api/auth/login")) {
      state.user = null;
      showLoginView("Your session has expired. Please sign in again.");
      throw new Error("Unauthorized");
    }

    if (!res.ok) {
      const err = new Error(data?.message || `Request failed (${res.status})`);
      err.fieldErrors = data?.fieldErrors || {};
      err.status = res.status;
      throw err;
    }

    return data;
  }

  // =========================================================================
  // Authentication & Shell Initialization
  // =========================================================================

  async function init() {
    bindStaticEvents();

    const params = new URLSearchParams(window.location.search);
    const requestedView = params.get("view") || window.location.hash.replace("#", "");
    if (requestedView && VIEW_META[requestedView]) {
      state.view = requestedView;
    }
    const requestedTab = params.get("tab");
    if (requestedTab) {
      state.reportTab = requestedTab;
    }

    try {
      const me = await fetch("/api/auth/me", { credentials: "same-origin" });
      if (me.ok) {
        const data = await me.json();
        onLoggedIn(data.user);
        return;
      }
    } catch {
      // Fall back to login screen
    }

    showLoginView();
  }

  function bindStaticEvents() {
    $("togglePasswordBtn").addEventListener("click", () => {
      const inp = $("loginPassword");
      const show = inp.type === "password";
      inp.type = show ? "text" : "password";
      $("togglePasswordBtn").textContent = show ? "Hide" : "Show";
    });

    document.querySelectorAll(".demo-chip").forEach((btn) => {
      btn.addEventListener("click", () => {
        $("loginUsername").value = btn.dataset.user || "";
        $("loginPassword").value = btn.dataset.pass || "";
        clearFormErrors($("loginForm"));
        $("loginAlert").classList.add("hidden");
      });
    });

    $("loginForm").addEventListener("submit", handleLoginSubmit);

    $("logoutBtn").addEventListener("click", async () => {
      try {
        await api("/api/auth/logout", { method: "POST" });
      } catch {
        // ignore
      }
      state.user = null;
      showLoginView("Signed out successfully.", "success");
    });

    document.querySelectorAll(".nav-item").forEach((btn) => {
      btn.addEventListener("click", () => {
        $("sidebar").classList.remove("open");
        navigateTo(btn.dataset.view);
      });
    });

    $("mobileMenuBtn").addEventListener("click", () => {
      $("sidebar").classList.toggle("open");
    });

    $("topbarPrimaryBtn").addEventListener("click", () => {
      const meta = VIEW_META[state.view];
      if (meta && typeof meta.action === "function") {
        meta.action();
      }
    });

    $("modalCloseBtn").addEventListener("click", closeModal);
    $("modalBackdrop").addEventListener("click", (e) => {
      if (e.target === $("modalBackdrop")) closeModal();
    });
    document.addEventListener("keydown", (e) => {
      if (e.key === "Escape" && !$("modalBackdrop").classList.contains("hidden")) {
        closeModal();
      }
    });
  }

  function showLoginView(alertMessage = "", alertType = "error") {
    $("appView").classList.add("hidden");
    $("loginView").classList.remove("hidden");
    const alertEl = $("loginAlert");
    if (alertMessage) {
      alertEl.textContent = alertMessage;
      alertEl.className = `alert alert-${alertType}`;
    } else {
      alertEl.className = "alert hidden";
    }
  }

  async function handleLoginSubmit(e) {
    e.preventDefault();
    const form = e.currentTarget;
    clearFormErrors(form);

    const username = $("loginUsername").value.trim();
    const password = $("loginPassword").value;
    let valid = true;

    if (!username) {
      setFieldError(form, "username", "Username is required.");
      valid = false;
    }
    if (!password) {
      setFieldError(form, "password", "Password is required.");
      valid = false;
    }
    if (!valid) return;

    const btn = $("loginSubmitBtn");
    btn.disabled = true;
    btn.textContent = "Signing in...";

    try {
      const data = await api("/api/auth/login", {
        method: "POST",
        body: JSON.stringify({ username, password })
      });
      $("loginPassword").value = "";
      showToast(data.message || "Login successful!", "success");
      onLoggedIn(data.user);
    } catch (err) {
      const alertEl = $("loginAlert");
      alertEl.textContent = err.message || "Invalid username or password.";
      alertEl.className = "alert alert-error";
    } finally {
      btn.disabled = false;
      btn.textContent = "Sign In to System";
    }
  }

  function onLoggedIn(user) {
    state.user = user;
    $("loginView").classList.add("hidden");
    $("appView").classList.remove("hidden");

    const initials = (user.fullName || user.username || "U")
      .split(/\s+/)
      .filter((p) => !p.startsWith("Dr."))
      .slice(0, 2)
      .map((p) => p[0]?.toUpperCase() || "")
      .join("") || "HM";

    $("userAvatar").textContent = initials;
    $("currentUserName").textContent = user.fullName;
    $("currentUserRole").textContent = user.role;

    navigateTo(state.view, false);
  }

  async function navigateTo(view, updateHistory = true) {
    if (!VIEW_META[view]) view = "dashboard";
    state.view = view;

    document.querySelectorAll(".nav-item").forEach((el) => {
      el.classList.toggle("active", el.dataset.view === view);
    });

    const meta = VIEW_META[view];
    $("pageTitle").textContent = meta.title;
    $("pageSubtitle").textContent = meta.subtitle;
    $("topbarPrimaryBtn").textContent = meta.actionLabel;

    if (updateHistory) {
      window.history.replaceState(null, "", `#${view}`);
    }

    await loadAndRenderCurrentView();
  }

  async function loadReferenceLists() {
    const [depts, docs, pats] = await Promise.all([
      api("/api/departments"),
      api("/api/doctors"),
      api("/api/patients")
    ]);
    state.departments = depts;
    state.doctors = docs;
    state.patients = pats;
  }

  async function loadAndRenderCurrentView() {
    const main = $("mainContent");
    main.innerHTML = `<div class="panel"><div class="panel-body">Loading ${esc(VIEW_META[state.view].title)}...</div></div>`;

    try {
      switch (state.view) {
        case "dashboard":
          state.dashboard = await api("/api/dashboard");
          renderDashboard();
          break;
        case "patients":
          await fetchAndRenderPatients();
          break;
        case "doctors":
          state.departments = await api("/api/departments");
          await fetchAndRenderDoctors();
          break;
        case "departments":
          await fetchAndRenderDepartments();
          break;
        case "appointments":
          await loadReferenceLists();
          await fetchAndRenderAppointments();
          break;
        case "admissions":
          await loadReferenceLists();
          await fetchAndRenderAdmissions();
          break;
        case "billing":
          state.patients = await api("/api/patients");
          await fetchAndRenderBilling();
          break;
        case "reports":
          state.reports = await api("/api/reports");
          renderReports();
          break;
      }
    } catch (err) {
      if (err.message !== "Unauthorized") {
        main.innerHTML = `<div class="alert alert-error">${esc(err.message)}</div>`;
      }
    }
  }

  // =========================================================================
  // 1. Dashboard View
  // =========================================================================

  function renderDashboard() {
    const d = state.dashboard;
    if (!d) return;

    $("mainContent").innerHTML = `
      <div class="quick-actions-row">
        <button class="btn btn-primary" id="qaPatient">+ Register Patient</button>
        <button class="btn btn-secondary" id="qaAppointment">+ Schedule Appointment</button>
        <button class="btn btn-secondary" id="qaAdmission">+ Admit Patient</button>
        <button class="btn btn-secondary" id="qaBilling">+ Create Invoice</button>
        <button class="btn btn-secondary" id="qaReports">View Full Reports</button>
      </div>

      <div class="kpi-grid">
        <div class="kpi-card teal">
          <div class="kpi-label">Registered Patients</div>
          <div class="kpi-value">${d.totalPatients}</div>
          <div class="kpi-note">${d.activeAdmissions} currently admitted</div>
        </div>
        <div class="kpi-card blue">
          <div class="kpi-label">Medical Staff</div>
          <div class="kpi-value">${d.activeDoctors} <span class="subtext">/ ${d.totalDoctors}</span></div>
          <div class="kpi-note">Across ${d.totalDepartments} hospital departments</div>
        </div>
        <div class="kpi-card amber">
          <div class="kpi-label">Scheduled Appointments</div>
          <div class="kpi-value">${d.scheduledAppointments}</div>
          <div class="kpi-note">${d.completedAppointments} completed &bull; ${d.cancelledAppointments} cancelled</div>
        </div>
        <div class="kpi-card green">
          <div class="kpi-label">Revenue Collected</div>
          <div class="kpi-value">${money(d.totalAmountPaid)}</div>
          <div class="kpi-note">Outstanding: <strong class="money-due">${money(d.totalOutstandingBalance)}</strong> (${d.unpaidOrPartialBills} open)</div>
        </div>
      </div>

      <div class="dashboard-split">
        <div class="panel">
          <div class="panel-header">
            <h3>Upcoming Appointments</h3>
            <button class="btn btn-secondary btn-sm" data-goto="appointments">Manage All</button>
          </div>
          <div class="table-wrap">
            ${d.upcomingAppointments.length === 0 ? `<div class="empty-state">No upcoming scheduled appointments.</div>` : `
            <table>
              <thead><tr><th>Date / Time</th><th>Patient</th><th>Doctor</th><th>Department</th></tr></thead>
              <tbody>
                ${d.upcomingAppointments.map((a) => `
                  <tr>
                    <td><strong>${esc(a.appointmentDate)}</strong><div class="subtext">${esc(a.appointmentTime)}</div></td>
                    <td>${esc(a.patientName)}<div class="subtext">${esc(a.patientCode)}</div></td>
                    <td>${esc(a.doctorName)}</td>
                    <td>${esc(a.departmentName)}</td>
                  </tr>`).join("")}
              </tbody>
            </table>`}
          </div>
        </div>

        <div class="panel">
          <div class="panel-header">
            <h3>Currently Admitted Patients</h3>
            <button class="btn btn-secondary btn-sm" data-goto="admissions">Manage All</button>
          </div>
          <div class="table-wrap">
            ${d.currentAdmissions.length === 0 ? `<div class="empty-state">No patients currently admitted.</div>` : `
            <table>
              <thead><tr><th>Code</th><th>Patient</th><th>Ward / Room</th><th>Admitted</th></tr></thead>
              <tbody>
                ${d.currentAdmissions.map((adm) => `
                  <tr>
                    <td><span class="code-badge">${esc(adm.admissionCode)}</span></td>
                    <td>${esc(adm.patientName)}<div class="subtext">${esc(adm.doctorName)}</div></td>
                    <td>${esc(adm.wardRoom)}</td>
                    <td>${esc(adm.admissionDate)}</td>
                  </tr>`).join("")}
              </tbody>
            </table>`}
          </div>
        </div>
      </div>

      <div class="panel">
        <div class="panel-header">
          <h3>Open Invoices &amp; Outstanding Balances</h3>
          <button class="btn btn-secondary btn-sm" data-goto="billing">Open Billing</button>
        </div>
        <div class="table-wrap">
          ${d.pendingBills.length === 0 ? `<div class="empty-state">All invoices are paid in full.</div>` : `
          <table>
            <thead>
              <tr><th>Invoice #</th><th>Patient</th><th>Service</th><th>Charges</th><th>Paid</th><th>Outstanding</th><th>Status</th></tr>
            </thead>
            <tbody>
              ${d.pendingBills.map((b) => `
                <tr>
                  <td><span class="code-badge">${esc(b.invoiceNumber)}</span></td>
                  <td>${esc(b.patientName)}</td>
                  <td>${esc(b.serviceDescription)}</td>
                  <td class="money">${money(b.serviceCharges)}</td>
                  <td class="money">${money(b.amountPaid)}</td>
                  <td class="money money-due">${money(b.outstandingBalance)}</td>
                  <td>${statusBadge(b.status)}</td>
                </tr>`).join("")}
            </tbody>
          </table>`}
        </div>
      </div>
    `;

    $("qaPatient").addEventListener("click", () => openPatientModal());
    $("qaAppointment").addEventListener("click", async () => { await loadReferenceLists(); openAppointmentModal(); });
    $("qaAdmission").addEventListener("click", async () => { await loadReferenceLists(); openAdmissionModal(); });
    $("qaBilling").addEventListener("click", async () => { state.patients = await api("/api/patients"); openBillingModal(); });
    $("qaReports").addEventListener("click", () => navigateTo("reports"));
    $("mainContent").querySelectorAll("[data-goto]").forEach((btn) => {
      btn.addEventListener("click", () => navigateTo(btn.dataset.goto));
    });
  }

  // =========================================================================
  // 2. Patient Management
  // =========================================================================

  async function fetchAndRenderPatients() {
    const f = state.filters.patients;
    const qs = new URLSearchParams({ search: f.search, gender: f.gender }).toString();
    state.patients = await api(`/api/patients?${qs}`);
    renderPatientsShell();
  }

  function renderPatientsShell() {
    const f = state.filters.patients;
    if (!$("patientSearchInput")) {
      $("mainContent").innerHTML = `
        <div class="panel">
          <div class="panel-header">
            <h3>Patient Directory</h3>
            <span class="subtext" id="patientsCountLabel"></span>
          </div>
          <div class="panel-body">
            <div class="toolbar">
              <div class="toolbar-filters">
                <input id="patientSearchInput" class="search-input" type="search" placeholder="Search by name, ID, phone, blood group..." value="${esc(f.search)}" />
                <select id="patientGenderFilter" class="filter-select">
                  <option value="">All Genders</option>
                  <option value="Male">Male</option>
                  <option value="Female">Female</option>
                  <option value="Other">Other</option>
                </select>
              </div>
              <button class="btn btn-primary" id="addPatientBtn">+ Register Patient</button>
            </div>
            <div class="table-wrap" id="patientsTableWrap"></div>
          </div>
        </div>
      `;
      $("patientGenderFilter").value = f.gender;
      $("patientSearchInput").addEventListener("input", debounce((e) => {
        state.filters.patients.search = e.target.value;
        fetchAndRenderPatients();
      }));
      $("patientGenderFilter").addEventListener("change", (e) => {
        state.filters.patients.gender = e.target.value;
        fetchAndRenderPatients();
      });
      $("addPatientBtn").addEventListener("click", () => openPatientModal());
    }

    $("patientsCountLabel").textContent = `${state.patients.length} record(s)`;
    const wrap = $("patientsTableWrap");
    if (state.patients.length === 0) {
      wrap.innerHTML = `<div class="empty-state">No patient records match your search criteria.</div>`;
      return;
    }

    wrap.innerHTML = `
      <table>
        <thead>
          <tr>
            <th>Patient ID</th>
            <th>Full Name</th>
            <th>DOB / Age</th>
            <th>Gender</th>
            <th>Blood</th>
            <th>Phone</th>
            <th>Emergency Contact</th>
            <th>Actions</th>
          </tr>
        </thead>
        <tbody>
          ${state.patients.map((p) => `
            <tr>
              <td><span class="code-badge">${esc(p.patientCode)}</span></td>
              <td><strong>${esc(p.fullName)}</strong><div class="subtext">${esc(p.address)}</div></td>
              <td>${esc(p.dateOfBirth)}<div class="subtext">${p.age} yrs</div></td>
              <td>${esc(p.gender)}</td>
              <td><span class="badge badge-neutral">${esc(p.bloodGroup)}</span></td>
              <td>${esc(p.phone)}<div class="subtext">${esc(p.email || "—")}</div></td>
              <td>${esc(p.emergencyContact)}</td>
              <td>
                <div class="actions-cell">
                  <button class="btn btn-secondary btn-sm" data-act="view" data-id="${p.patientId}">View</button>
                  <button class="btn btn-secondary btn-sm" data-act="edit" data-id="${p.patientId}">Edit</button>
                  <button class="btn btn-danger btn-sm" data-act="delete" data-id="${p.patientId}">Delete</button>
                </div>
              </td>
            </tr>
          `).join("")}
        </tbody>
      </table>
    `;

    wrap.querySelectorAll("[data-act]").forEach((btn) => {
      const id = Number(btn.dataset.id);
      const patient = state.patients.find((x) => x.patientId === id);
      btn.addEventListener("click", () => {
        if (btn.dataset.act === "view") openPatientDetailsModal(id);
        else if (btn.dataset.act === "edit") openPatientModal(patient);
        else if (btn.dataset.act === "delete") confirmDelete("Delete Patient Record", `Delete patient "${patient.fullName}" (${patient.patientCode})?`, async () => {
          const res = await api(`/api/patients/${id}`, { method: "DELETE" });
          showToast(res.message, "success");
          await fetchAndRenderPatients();
        });
      });
    });
  }

  function openPatientModal(patient = null) {
    const isEdit = Boolean(patient);
    openModal(isEdit ? `Edit Patient — ${patient.patientCode}` : "Register New Patient", `
      <form id="patientForm" novalidate>
        <div class="form-grid">
          <div class="form-group">
            <label for="pCode">Patient ID (Optional — auto-generated)</label>
            <input id="pCode" name="patientCode" value="${esc(patient?.patientCode || "")}" placeholder="e.g. PAT-1011" />
            <span class="field-error" data-error-for="patientCode"></span>
          </div>
          <div class="form-group">
            <label for="pName">Full Name <span class="req">*</span></label>
            <input id="pName" name="fullName" value="${esc(patient?.fullName || "")}" placeholder="Patient full name" required />
            <span class="field-error" data-error-for="fullName"></span>
          </div>
          <div class="form-group">
            <label for="pDob">Date of Birth <span class="req">*</span></label>
            <input id="pDob" name="dateOfBirth" type="date" max="${todayIso()}" value="${esc(patient?.dateOfBirth || "")}" required />
            <span class="field-error" data-error-for="dateOfBirth"></span>
          </div>
          <div class="form-group">
            <label for="pGender">Gender <span class="req">*</span></label>
            <select id="pGender" name="gender" required>
              <option value="">Select gender...</option>
              ${["Male", "Female", "Other"].map((g) => `<option value="${g}" ${patient?.gender === g ? "selected" : ""}>${g}</option>`).join("")}
            </select>
            <span class="field-error" data-error-for="gender"></span>
          </div>
          <div class="form-group">
            <label for="pBlood">Blood Group</label>
            <select id="pBlood" name="bloodGroup">
              ${["Unknown", "A+", "A-", "B+", "B-", "AB+", "AB-", "O+", "O-"].map((b) => `<option value="${b}" ${(patient?.bloodGroup || "Unknown") === b ? "selected" : ""}>${b}</option>`).join("")}
            </select>
            <span class="field-error" data-error-for="bloodGroup"></span>
          </div>
          <div class="form-group">
            <label for="pPhone">Phone Number <span class="req">*</span></label>
            <input id="pPhone" name="phone" value="${esc(patient?.phone || "")}" placeholder="e.g. 555-0320" required />
            <span class="field-error" data-error-for="phone"></span>
          </div>
          <div class="form-group">
            <label for="pEmail">Email Address</label>
            <input id="pEmail" name="email" type="email" value="${esc(patient?.email || "")}" placeholder="optional@example.test" />
            <span class="field-error" data-error-for="email"></span>
          </div>
          <div class="form-group">
            <label for="pEmergency">Emergency Contact <span class="req">*</span></label>
            <input id="pEmergency" name="emergencyContact" value="${esc(patient?.emergencyContact || "")}" placeholder="Name &amp; phone" required />
            <span class="field-error" data-error-for="emergencyContact"></span>
          </div>
          <div class="form-group span-2">
            <label for="pAddress">Residential Address <span class="req">*</span></label>
            <input id="pAddress" name="address" value="${esc(patient?.address || "")}" placeholder="Street, city" required />
            <span class="field-error" data-error-for="address"></span>
          </div>
        </div>
        <div class="modal-footer">
          <button type="button" class="btn btn-secondary" data-close-modal>Cancel</button>
          <button type="submit" class="btn btn-primary">${isEdit ? "Save Changes" : "Register Patient"}</button>
        </div>
      </form>
    `);

    $("patientForm").addEventListener("submit", async (e) => {
      e.preventDefault();
      const form = e.currentTarget;
      clearFormErrors(form);
      const payload = {
        patientCode: form.patientCode.value.trim(),
        fullName: form.fullName.value.trim(),
        dateOfBirth: form.dateOfBirth.value,
        gender: form.gender.value,
        bloodGroup: form.bloodGroup.value,
        phone: form.phone.value.trim(),
        email: form.email.value.trim(),
        address: form.address.value.trim(),
        emergencyContact: form.emergencyContact.value.trim()
      };

      const errs = {};
      if (!payload.fullName) errs.fullName = "Patient full name is required and cannot be empty.";
      if (!payload.dateOfBirth) errs.dateOfBirth = "Date of birth is required.";
      if (!payload.gender) errs.gender = "Please select gender.";
      if (!payload.phone) errs.phone = "Phone number is required.";
      if (!payload.address) errs.address = "Residential address is required.";
      if (!payload.emergencyContact) errs.emergencyContact = "Emergency contact is required.";
      if (Object.keys(errs).length > 0) {
        applyFieldErrors(form, errs);
        return;
      }

      await submitModalForm(form, async () => {
        const res = await api(isEdit ? `/api/patients/${patient.patientId}` : "/api/patients", {
          method: isEdit ? "PUT" : "POST",
          body: JSON.stringify(payload)
        });
        showToast(res.message, "success");
        closeModal();
        if (state.view === "patients") await fetchAndRenderPatients();
        else await loadAndRenderCurrentView();
      });
    });
  }

  async function openPatientDetailsModal(patientId) {
    try {
      const detail = await api(`/api/patients/${patientId}`);
      const p = detail.patient;
      openModal(`Patient Profile — ${p.fullName} (${p.patientCode})`, `
        <div class="detail-kv-grid">
          <div><div class="detail-kv-label">Date of Birth / Age</div><div class="detail-kv-val">${esc(p.dateOfBirth)} (${p.age} yrs)</div></div>
          <div><div class="detail-kv-label">Gender / Blood Group</div><div class="detail-kv-val">${esc(p.gender)} &bull; ${esc(p.bloodGroup)}</div></div>
          <div><div class="detail-kv-label">Phone</div><div class="detail-kv-val">${esc(p.phone)}</div></div>
          <div><div class="detail-kv-label">Email</div><div class="detail-kv-val">${esc(p.email || "—")}</div></div>
          <div><div class="detail-kv-label">Address</div><div class="detail-kv-val">${esc(p.address)}</div></div>
          <div><div class="detail-kv-label">Emergency Contact</div><div class="detail-kv-val">${esc(p.emergencyContact)}</div></div>
        </div>

        <h4>Appointments (${detail.appointments.length})</h4>
        ${detail.appointments.length === 0 ? `<p class="subtext">No appointments recorded.</p>` : `
          <table>
            <thead><tr><th>Code</th><th>Date</th><th>Doctor</th><th>Reason</th><th>Status</th></tr></thead>
            <tbody>
              ${detail.appointments.map((a) => `<tr><td>${esc(a.appointmentCode)}</td><td>${esc(a.appointmentDate)} ${esc(a.appointmentTime)}</td><td>${esc(a.doctorName)}</td><td>${esc(a.reason)}</td><td>${statusBadge(a.status)}</td></tr>`).join("")}
            </tbody>
          </table>`}

        <h4 style="margin-top:16px">Admissions (${detail.admissions.length})</h4>
        ${detail.admissions.length === 0 ? `<p class="subtext">No hospital admissions recorded.</p>` : `
          <table>
            <thead><tr><th>Code</th><th>Ward / Room</th><th>Admitted</th><th>Discharged</th><th>Status</th></tr></thead>
            <tbody>
              ${detail.admissions.map((adm) => `<tr><td>${esc(adm.admissionCode)}</td><td>${esc(adm.wardRoom)}</td><td>${esc(adm.admissionDate)}</td><td>${esc(adm.dischargeDate || "—")}</td><td>${statusBadge(adm.status)}</td></tr>`).join("")}
            </tbody>
          </table>`}

        <h4 style="margin-top:16px">Billing History (${detail.bills.length})</h4>
        ${detail.bills.length === 0 ? `<p class="subtext">No invoices recorded.</p>` : `
          <table>
            <thead><tr><th>Invoice</th><th>Service</th><th>Charges</th><th>Paid</th><th>Balance</th><th>Status</th></tr></thead>
            <tbody>
              ${detail.bills.map((b) => `<tr><td>${esc(b.invoiceNumber)}</td><td>${esc(b.serviceDescription)}</td><td class="money">${money(b.serviceCharges)}</td><td class="money">${money(b.amountPaid)}</td><td class="money money-due">${money(b.outstandingBalance)}</td><td>${statusBadge(b.status)}</td></tr>`).join("")}
            </tbody>
          </table>`}

        <div class="modal-footer">
          <button type="button" class="btn btn-secondary" data-close-modal>Close</button>
        </div>
      `);
    } catch (err) {
      showToast(err.message, "error");
    }
  }

  // =========================================================================
  // 3. Doctor Management
  // =========================================================================

  async function fetchAndRenderDoctors() {
    const f = state.filters.doctors;
    const qs = new URLSearchParams({ search: f.search, departmentId: f.departmentId, status: f.status }).toString();
    state.doctors = await api(`/api/doctors?${qs}`);
    renderDoctorsShell();
  }

  function renderDoctorsShell() {
    const f = state.filters.doctors;
    if (!$("doctorSearchInput")) {
      $("mainContent").innerHTML = `
        <div class="panel">
          <div class="panel-header">
            <h3>Medical Staff Directory</h3>
            <span class="subtext" id="doctorsCountLabel"></span>
          </div>
          <div class="panel-body">
            <div class="toolbar">
              <div class="toolbar-filters">
                <input id="doctorSearchInput" class="search-input" type="search" placeholder="Search doctor, specialization, department..." value="${esc(f.search)}" />
                <select id="doctorDeptFilter" class="filter-select">
                  <option value="">All Departments</option>
                  ${state.departments.map((d) => `<option value="${d.departmentId}">${esc(d.name)}</option>`).join("")}
                </select>
                <select id="doctorStatusFilter" class="filter-select">
                  <option value="">All Statuses</option>
                  <option value="Active">Active</option>
                  <option value="On Leave">On Leave</option>
                  <option value="Inactive">Inactive</option>
                </select>
              </div>
              <button class="btn btn-primary" id="addDoctorBtn">+ Add Doctor</button>
            </div>
            <div class="table-wrap" id="doctorsTableWrap"></div>
          </div>
        </div>
      `;
      $("doctorDeptFilter").value = f.departmentId;
      $("doctorStatusFilter").value = f.status;
      $("doctorSearchInput").addEventListener("input", debounce((e) => {
        state.filters.doctors.search = e.target.value;
        fetchAndRenderDoctors();
      }));
      $("doctorDeptFilter").addEventListener("change", (e) => {
        state.filters.doctors.departmentId = e.target.value;
        fetchAndRenderDoctors();
      });
      $("doctorStatusFilter").addEventListener("change", (e) => {
        state.filters.doctors.status = e.target.value;
        fetchAndRenderDoctors();
      });
      $("addDoctorBtn").addEventListener("click", () => openDoctorModal());
    }

    $("doctorsCountLabel").textContent = `${state.doctors.length} doctor(s)`;
    const wrap = $("doctorsTableWrap");
    if (state.doctors.length === 0) {
      wrap.innerHTML = `<div class="empty-state">No doctors match your search criteria.</div>`;
      return;
    }

    wrap.innerHTML = `
      <table>
        <thead>
          <tr><th>Code</th><th>Doctor Name</th><th>Specialization</th><th>Department</th><th>Contact</th><th>Schedule</th><th>Status</th><th>Actions</th></tr>
        </thead>
        <tbody>
          ${state.doctors.map((d) => `
            <tr>
              <td><span class="code-badge">${esc(d.doctorCode)}</span></td>
              <td><strong>${esc(d.fullName)}</strong></td>
              <td>${esc(d.specialization)}</td>
              <td>${esc(d.departmentName)}</td>
              <td>${esc(d.phone)}<div class="subtext">${esc(d.email)}</div></td>
              <td>${esc(d.scheduleDays)}</td>
              <td>${statusBadge(d.status)}</td>
              <td>
                <div class="actions-cell">
                  <button class="btn btn-secondary btn-sm" data-act="edit" data-id="${d.doctorId}">Edit</button>
                  <button class="btn btn-danger btn-sm" data-act="delete" data-id="${d.doctorId}">Delete</button>
                </div>
              </td>
            </tr>
          `).join("")}
        </tbody>
      </table>
    `;

    wrap.querySelectorAll("[data-act]").forEach((btn) => {
      const id = Number(btn.dataset.id);
      const doc = state.doctors.find((x) => x.doctorId === id);
      btn.addEventListener("click", () => {
        if (btn.dataset.act === "edit") openDoctorModal(doc);
        else confirmDelete("Delete Doctor Record", `Delete "${doc.fullName}" (${doc.doctorCode})?`, async () => {
          const res = await api(`/api/doctors/${id}`, { method: "DELETE" });
          showToast(res.message, "success");
          await fetchAndRenderDoctors();
        });
      });
    });
  }

  async function openDoctorModal(doctor = null) {
    if (state.departments.length === 0) {
      state.departments = await api("/api/departments");
    }
    const isEdit = Boolean(doctor);
    openModal(isEdit ? `Edit Doctor — ${doctor.doctorCode}` : "Add New Doctor", `
      <form id="doctorForm" novalidate>
        <div class="form-grid">
          <div class="form-group">
            <label for="dCode">Doctor Code (Optional)</label>
            <input id="dCode" name="doctorCode" value="${esc(doctor?.doctorCode || "")}" placeholder="e.g. DOC-1009" />
            <span class="field-error" data-error-for="doctorCode"></span>
          </div>
          <div class="form-group">
            <label for="dName">Doctor Full Name <span class="req">*</span></label>
            <input id="dName" name="fullName" value="${esc(doctor?.fullName || "")}" placeholder="e.g. Dr. Tewodros Assefa" required />
            <span class="field-error" data-error-for="fullName"></span>
          </div>
          <div class="form-group">
            <label for="dSpec">Specialization <span class="req">*</span></label>
            <input id="dSpec" name="specialization" value="${esc(doctor?.specialization || "")}" placeholder="e.g. Neurologist" required />
            <span class="field-error" data-error-for="specialization"></span>
          </div>
          <div class="form-group">
            <label for="dDept">Department <span class="req">*</span></label>
            <select id="dDept" name="departmentId" required>
              <option value="">Select department...</option>
              ${state.departments.map((dept) => `<option value="${dept.departmentId}" ${doctor?.departmentId === dept.departmentId ? "selected" : ""}>${esc(dept.name)}</option>`).join("")}
            </select>
            <span class="field-error" data-error-for="departmentId"></span>
          </div>
          <div class="form-group">
            <label for="dPhone">Phone Number <span class="req">*</span></label>
            <input id="dPhone" name="phone" value="${esc(doctor?.phone || "")}" placeholder="e.g. 555-0210" required />
            <span class="field-error" data-error-for="phone"></span>
          </div>
          <div class="form-group">
            <label for="dEmail">Email Address <span class="req">*</span></label>
            <input id="dEmail" name="email" type="email" value="${esc(doctor?.email || "")}" placeholder="doctor@selihom-demo.org" required />
            <span class="field-error" data-error-for="email"></span>
          </div>
          <div class="form-group">
            <label for="dSchedule">Schedule / Shift <span class="req">*</span></label>
            <input id="dSchedule" name="scheduleDays" value="${esc(doctor?.scheduleDays || "")}" placeholder="e.g. Mon-Fri 08:30-16:30" required />
            <span class="field-error" data-error-for="scheduleDays"></span>
          </div>
          <div class="form-group">
            <label for="dStatus">Status <span class="req">*</span></label>
            <select id="dStatus" name="status">
              ${["Active", "On Leave", "Inactive"].map((s) => `<option value="${s}" ${(doctor?.status || "Active") === s ? "selected" : ""}>${s}</option>`).join("")}
            </select>
            <span class="field-error" data-error-for="status"></span>
          </div>
        </div>
        <div class="modal-footer">
          <button type="button" class="btn btn-secondary" data-close-modal>Cancel</button>
          <button type="submit" class="btn btn-primary">${isEdit ? "Save Changes" : "Add Doctor"}</button>
        </div>
      </form>
    `);

    $("doctorForm").addEventListener("submit", async (e) => {
      e.preventDefault();
      const form = e.currentTarget;
      clearFormErrors(form);
      const payload = {
        doctorCode: form.doctorCode.value.trim(),
        fullName: form.fullName.value.trim(),
        specialization: form.specialization.value.trim(),
        departmentId: Number(form.departmentId.value || 0),
        phone: form.phone.value.trim(),
        email: form.email.value.trim(),
        scheduleDays: form.scheduleDays.value.trim(),
        status: form.status.value
      };

      const errs = {};
      if (!payload.fullName) errs.fullName = "Doctor full name is required.";
      if (!payload.specialization) errs.specialization = "Specialization is required.";
      if (!payload.departmentId) errs.departmentId = "Please select a department.";
      if (!payload.phone) errs.phone = "Phone number is required.";
      if (!payload.email) errs.email = "Email address is required.";
      if (!payload.scheduleDays) errs.scheduleDays = "Schedule is required.";
      if (Object.keys(errs).length > 0) {
        applyFieldErrors(form, errs);
        return;
      }

      await submitModalForm(form, async () => {
        const res = await api(isEdit ? `/api/doctors/${doctor.doctorId}` : "/api/doctors", {
          method: isEdit ? "PUT" : "POST",
          body: JSON.stringify(payload)
        });
        showToast(res.message, "success");
        closeModal();
        await fetchAndRenderDoctors();
      });
    });
  }

  // =========================================================================
  // 4. Department Management
  // =========================================================================

  async function fetchAndRenderDepartments() {
    const f = state.filters.departments;
    const qs = new URLSearchParams({ search: f.search }).toString();
    state.departments = await api(`/api/departments?${qs}`);
    renderDepartmentsShell();
  }

  function renderDepartmentsShell() {
    const f = state.filters.departments;
    if (!$("deptSearchInput")) {
      $("mainContent").innerHTML = `
        <div class="panel">
          <div class="panel-header">
            <h3>Hospital Departments</h3>
            <span class="subtext" id="deptsCountLabel"></span>
          </div>
          <div class="panel-body">
            <div class="toolbar">
              <div class="toolbar-filters">
                <input id="deptSearchInput" class="search-input" type="search" placeholder="Search department, code, location..." value="${esc(f.search)}" />
              </div>
              <button class="btn btn-primary" id="addDeptBtn">+ Add Department</button>
            </div>
            <div class="table-wrap" id="deptsTableWrap"></div>
          </div>
        </div>
      `;
      $("deptSearchInput").addEventListener("input", debounce((e) => {
        state.filters.departments.search = e.target.value;
        fetchAndRenderDepartments();
      }));
      $("addDeptBtn").addEventListener("click", () => openDepartmentModal());
    }

    $("deptsCountLabel").textContent = `${state.departments.length} department(s)`;
    const wrap = $("deptsTableWrap");
    if (state.departments.length === 0) {
      wrap.innerHTML = `<div class="empty-state">No departments match your search.</div>`;
      return;
    }

    wrap.innerHTML = `
      <table>
        <thead>
          <tr><th>Code</th><th>Department Name</th><th>Location</th><th>Extension / Phone</th><th>Department Head</th><th>Doctors</th><th>Actions</th></tr>
        </thead>
        <tbody>
          ${state.departments.map((d) => `
            <tr>
              <td><span class="code-badge">${esc(d.departmentCode)}</span></td>
              <td><strong>${esc(d.name)}</strong><div class="subtext">${esc(d.description)}</div></td>
              <td>${esc(d.location)}</td>
              <td>${esc(d.phone)}</td>
              <td>${esc(d.headDoctorName || "—")}</td>
              <td><span class="badge badge-info">${d.doctorCount}</span></td>
              <td>
                <div class="actions-cell">
                  <button class="btn btn-secondary btn-sm" data-act="edit" data-id="${d.departmentId}">Edit</button>
                  <button class="btn btn-danger btn-sm" data-act="delete" data-id="${d.departmentId}">Delete</button>
                </div>
              </td>
            </tr>
          `).join("")}
        </tbody>
      </table>
    `;

    wrap.querySelectorAll("[data-act]").forEach((btn) => {
      const id = Number(btn.dataset.id);
      const dept = state.departments.find((x) => x.departmentId === id);
      btn.addEventListener("click", () => {
        if (btn.dataset.act === "edit") openDepartmentModal(dept);
        else confirmDelete("Delete Department", `Delete department "${dept.name}" (${dept.departmentCode})?`, async () => {
          const res = await api(`/api/departments/${id}`, { method: "DELETE" });
          showToast(res.message, "success");
          await fetchAndRenderDepartments();
        });
      });
    });
  }

  function openDepartmentModal(dept = null) {
    const isEdit = Boolean(dept);
    openModal(isEdit ? `Edit Department — ${dept.departmentCode}` : "Add Hospital Department", `
      <form id="deptForm" novalidate>
        <div class="form-grid">
          <div class="form-group">
            <label for="dpCode">Department Code (Optional)</label>
            <input id="dpCode" name="departmentCode" value="${esc(dept?.departmentCode || "")}" placeholder="e.g. DEPT-NEU" />
            <span class="field-error" data-error-for="departmentCode"></span>
          </div>
          <div class="form-group">
            <label for="dpName">Department Name <span class="req">*</span></label>
            <input id="dpName" name="name" value="${esc(dept?.name || "")}" placeholder="e.g. Neurology" required />
            <span class="field-error" data-error-for="name"></span>
          </div>
          <div class="form-group">
            <label for="dpLocation">Location / Building <span class="req">*</span></label>
            <input id="dpLocation" name="location" value="${esc(dept?.location || "")}" placeholder="e.g. Building A - Floor 3" required />
            <span class="field-error" data-error-for="location"></span>
          </div>
          <div class="form-group">
            <label for="dpPhone">Department Phone <span class="req">*</span></label>
            <input id="dpPhone" name="phone" value="${esc(dept?.phone || "")}" placeholder="e.g. 555-0109" required />
            <span class="field-error" data-error-for="phone"></span>
          </div>
          <div class="form-group span-2">
            <label for="dpHead">Head of Department</label>
            <input id="dpHead" name="headDoctorName" value="${esc(dept?.headDoctorName || "")}" placeholder="e.g. Dr. Tewodros Assefa" />
            <span class="field-error" data-error-for="headDoctorName"></span>
          </div>
          <div class="form-group span-2">
            <label for="dpDesc">Description</label>
            <textarea id="dpDesc" name="description" rows="2" placeholder="Services and clinical scope...">${esc(dept?.description || "")}</textarea>
            <span class="field-error" data-error-for="description"></span>
          </div>
        </div>
        <div class="modal-footer">
          <button type="button" class="btn btn-secondary" data-close-modal>Cancel</button>
          <button type="submit" class="btn btn-primary">${isEdit ? "Save Changes" : "Add Department"}</button>
        </div>
      </form>
    `);

    $("deptForm").addEventListener("submit", async (e) => {
      e.preventDefault();
      const form = e.currentTarget;
      clearFormErrors(form);
      const payload = {
        departmentCode: form.departmentCode.value.trim(),
        name: form.name.value.trim(),
        location: form.location.value.trim(),
        phone: form.phone.value.trim(),
        headDoctorName: form.headDoctorName.value.trim(),
        description: form.description.value.trim()
      };

      const errs = {};
      if (!payload.name) errs.name = "Department name is required.";
      if (!payload.location) errs.location = "Location is required.";
      if (!payload.phone) errs.phone = "Department phone is required.";
      if (Object.keys(errs).length > 0) {
        applyFieldErrors(form, errs);
        return;
      }

      await submitModalForm(form, async () => {
        const res = await api(isEdit ? `/api/departments/${dept.departmentId}` : "/api/departments", {
          method: isEdit ? "PUT" : "POST",
          body: JSON.stringify(payload)
        });
        showToast(res.message, "success");
        closeModal();
        await fetchAndRenderDepartments();
      });
    });
  }

  // =========================================================================
  // 5. Appointment Management
  // =========================================================================

  async function fetchAndRenderAppointments() {
    const f = state.filters.appointments;
    const qs = new URLSearchParams({ search: f.search, status: f.status, date: f.date }).toString();
    state.appointments = await api(`/api/appointments?${qs}`);
    renderAppointmentsShell();
  }

  function renderAppointmentsShell() {
    const f = state.filters.appointments;
    if (!$("apptSearchInput")) {
      $("mainContent").innerHTML = `
        <div class="panel">
          <div class="panel-header">
            <h3>Appointment Schedule</h3>
            <span class="subtext" id="apptsCountLabel"></span>
          </div>
          <div class="panel-body">
            <div class="toolbar">
              <div class="toolbar-filters">
                <input id="apptSearchInput" class="search-input" type="search" placeholder="Search code, patient, doctor, reason..." value="${esc(f.search)}" />
                <select id="apptStatusFilter" class="filter-select">
                  <option value="">All Statuses</option>
                  <option value="Scheduled">Scheduled</option>
                  <option value="Completed">Completed</option>
                  <option value="Cancelled">Cancelled</option>
                </select>
                <input id="apptDateFilter" class="filter-select" type="date" value="${esc(f.date)}" title="Filter by date" />
              </div>
              <button class="btn btn-primary" id="addApptBtn">+ Schedule Appointment</button>
            </div>
            <div class="table-wrap" id="apptsTableWrap"></div>
          </div>
        </div>
      `;
      $("apptStatusFilter").value = f.status;
      $("apptSearchInput").addEventListener("input", debounce((e) => {
        state.filters.appointments.search = e.target.value;
        fetchAndRenderAppointments();
      }));
      $("apptStatusFilter").addEventListener("change", (e) => {
        state.filters.appointments.status = e.target.value;
        fetchAndRenderAppointments();
      });
      $("apptDateFilter").addEventListener("change", (e) => {
        state.filters.appointments.date = e.target.value;
        fetchAndRenderAppointments();
      });
      $("addApptBtn").addEventListener("click", () => openAppointmentModal());
    }

    $("apptsCountLabel").textContent = `${state.appointments.length} appointment(s)`;
    const wrap = $("apptsTableWrap");
    if (state.appointments.length === 0) {
      wrap.innerHTML = `<div class="empty-state">No appointments found for the selected filters.</div>`;
      return;
    }

    wrap.innerHTML = `
      <table>
        <thead>
          <tr><th>Code</th><th>Date &amp; Time</th><th>Patient</th><th>Doctor &amp; Dept</th><th>Reason</th><th>Status</th><th>Actions</th></tr>
        </thead>
        <tbody>
          ${state.appointments.map((a) => `
            <tr>
              <td><span class="code-badge">${esc(a.appointmentCode)}</span></td>
              <td><strong>${esc(a.appointmentDate)}</strong><div class="subtext">${esc(a.appointmentTime)}</div></td>
              <td><strong>${esc(a.patientName)}</strong><div class="subtext">${esc(a.patientCode)}</div></td>
              <td>${esc(a.doctorName)}<div class="subtext">${esc(a.departmentName)}</div></td>
              <td>${esc(a.reason)}</td>
              <td>${statusBadge(a.status)}</td>
              <td>
                <div class="actions-cell">
                  <button class="btn btn-secondary btn-sm" data-act="edit" data-id="${a.appointmentId}">Edit</button>
                  ${a.status === "Scheduled" ? `
                    <button class="btn btn-primary btn-sm" data-act="complete" data-id="${a.appointmentId}">Complete</button>
                    <button class="btn btn-warning btn-sm" data-act="cancel" data-id="${a.appointmentId}">Cancel</button>
                  ` : ""}
                  <button class="btn btn-danger btn-sm" data-act="delete" data-id="${a.appointmentId}">Delete</button>
                </div>
              </td>
            </tr>
          `).join("")}
        </tbody>
      </table>
    `;

    wrap.querySelectorAll("[data-act]").forEach((btn) => {
      const id = Number(btn.dataset.id);
      const appt = state.appointments.find((x) => x.appointmentId === id);
      const act = btn.dataset.act;
      btn.addEventListener("click", async () => {
        if (act === "edit") openAppointmentModal(appt);
        else if (act === "complete") {
          try {
            const res = await api(`/api/appointments/${id}/status`, { method: "POST", body: JSON.stringify({ status: "Completed" }) });
            showToast(res.message, "success");
            await fetchAndRenderAppointments();
          } catch (err) {
            showToast(err.message, "error");
          }
        } else if (act === "cancel") {
          confirmDelete("Cancel Appointment", `Cancel appointment ${appt.appointmentCode} for ${appt.patientName} on ${appt.appointmentDate} at ${appt.appointmentTime}?`, async () => {
            const res = await api(`/api/appointments/${id}/status`, { method: "POST", body: JSON.stringify({ status: "Cancelled" }) });
            showToast(res.message, "success");
            await fetchAndRenderAppointments();
          }, "Cancel Appointment", "btn-warning");
        } else if (act === "delete") {
          confirmDelete("Delete Appointment", `Permanently delete appointment ${appt.appointmentCode}?`, async () => {
            const res = await api(`/api/appointments/${id}`, { method: "DELETE" });
            showToast(res.message, "success");
            await fetchAndRenderAppointments();
          });
        }
      });
    });
  }

  async function openAppointmentModal(appt = null) {
    if (state.patients.length === 0 || state.doctors.length === 0 || state.departments.length === 0) {
      await loadReferenceLists();
    }
    const isEdit = Boolean(appt);
    openModal(isEdit ? `Edit Appointment — ${appt.appointmentCode}` : "Schedule Appointment", `
      <form id="apptForm" novalidate>
        <div class="form-grid">
          <div class="form-group">
            <label for="apPatient">Patient <span class="req">*</span></label>
            <select id="apPatient" name="patientId" required>
              <option value="">Select patient...</option>
              ${state.patients.map((p) => `<option value="${p.patientId}" ${appt?.patientId === p.patientId ? "selected" : ""}>${esc(p.fullName)} (${esc(p.patientCode)})</option>`).join("")}
            </select>
            <span class="field-error" data-error-for="patientId"></span>
          </div>
          <div class="form-group">
            <label for="apDoctor">Doctor <span class="req">*</span></label>
            <select id="apDoctor" name="doctorId" required>
              <option value="">Select doctor...</option>
              ${state.doctors.map((d) => `<option value="${d.doctorId}" data-dept="${d.departmentId}" ${appt?.doctorId === d.doctorId ? "selected" : ""}>${esc(d.fullName)} (${esc(d.specialization)})</option>`).join("")}
            </select>
            <span class="field-error" data-error-for="doctorId"></span>
          </div>
          <div class="form-group">
            <label for="apDept">Department <span class="req">*</span></label>
            <select id="apDept" name="departmentId" required>
              <option value="">Select department...</option>
              ${state.departments.map((d) => `<option value="${d.departmentId}" ${appt?.departmentId === d.departmentId ? "selected" : ""}>${esc(d.name)}</option>`).join("")}
            </select>
            <span class="field-error" data-error-for="departmentId"></span>
          </div>
          <div class="form-group">
            <label for="apStatus">Status</label>
            <select id="apStatus" name="status">
              ${["Scheduled", "Completed", "Cancelled"].map((s) => `<option value="${s}" ${(appt?.status || "Scheduled") === s ? "selected" : ""}>${s}</option>`).join("")}
            </select>
            <span class="field-error" data-error-for="status"></span>
          </div>
          <div class="form-group">
            <label for="apDate">Appointment Date <span class="req">*</span></label>
            <input id="apDate" name="appointmentDate" type="date" value="${esc(appt?.appointmentDate || todayIso())}" required />
            <span class="field-error" data-error-for="appointmentDate"></span>
          </div>
          <div class="form-group">
            <label for="apTime">Appointment Time <span class="req">*</span></label>
            <input id="apTime" name="appointmentTime" type="time" value="${esc(appt?.appointmentTime || "09:30")}" required />
            <span class="field-error" data-error-for="appointmentTime"></span>
          </div>
          <div class="form-group span-2">
            <label for="apReason">Reason for Visit <span class="req">*</span></label>
            <input id="apReason" name="reason" value="${esc(appt?.reason || "")}" placeholder="e.g. Routine consultation or follow-up" required />
            <span class="field-error" data-error-for="reason"></span>
          </div>
          <div class="form-group span-2">
            <label for="apNotes">Clinical / Scheduling Notes</label>
            <textarea id="apNotes" name="notes" rows="2" placeholder="Optional instructions...">${esc(appt?.notes || "")}</textarea>
          </div>
        </div>
        <div class="modal-footer">
          <button type="button" class="btn btn-secondary" data-close-modal>Cancel</button>
          <button type="submit" class="btn btn-primary">${isEdit ? "Update Appointment" : "Schedule Appointment"}</button>
        </div>
      </form>
    `);

    $("apDoctor").addEventListener("change", (e) => {
      const opt = e.target.selectedOptions[0];
      if (opt?.dataset.dept) {
        $("apDept").value = opt.dataset.dept;
      }
    });

    $("apptForm").addEventListener("submit", async (e) => {
      e.preventDefault();
      const form = e.currentTarget;
      clearFormErrors(form);
      const payload = {
        appointmentCode: appt?.appointmentCode || "",
        patientId: Number(form.patientId.value || 0),
        doctorId: Number(form.doctorId.value || 0),
        departmentId: Number(form.departmentId.value || 0),
        appointmentDate: form.appointmentDate.value,
        appointmentTime: form.appointmentTime.value.slice(0, 5),
        reason: form.reason.value.trim(),
        status: form.status.value,
        notes: form.notes.value.trim()
      };

      const errs = {};
      if (!payload.patientId) errs.patientId = "Please select a patient.";
      if (!payload.doctorId) errs.doctorId = "Please select a doctor.";
      if (!payload.departmentId) errs.departmentId = "Please select a department.";
      if (!payload.appointmentDate) errs.appointmentDate = "Date is required.";
      if (!payload.appointmentTime) errs.appointmentTime = "Time is required.";
      if (!payload.reason) errs.reason = "Reason for visit is required.";
      if (Object.keys(errs).length > 0) {
        applyFieldErrors(form, errs);
        return;
      }

      await submitModalForm(form, async () => {
        const res = await api(isEdit ? `/api/appointments/${appt.appointmentId}` : "/api/appointments", {
          method: isEdit ? "PUT" : "POST",
          body: JSON.stringify(payload)
        });
        showToast(res.message, "success");
        closeModal();
        if (state.view === "appointments") await fetchAndRenderAppointments();
        else await loadAndRenderCurrentView();
      });
    });
  }

  // =========================================================================
  // 6. Admission Management
  // =========================================================================

  async function fetchAndRenderAdmissions() {
    const f = state.filters.admissions;
    const qs = new URLSearchParams({ search: f.search, status: f.status }).toString();
    state.admissions = await api(`/api/admissions?${qs}`);
    renderAdmissionsShell();
  }

  function renderAdmissionsShell() {
    const f = state.filters.admissions;
    if (!$("admSearchInput")) {
      $("mainContent").innerHTML = `
        <div class="panel">
          <div class="panel-header">
            <h3>Inpatient Admissions &amp; Ward Registry</h3>
            <span class="subtext" id="admsCountLabel"></span>
          </div>
          <div class="panel-body">
            <div class="toolbar">
              <div class="toolbar-filters">
                <input id="admSearchInput" class="search-input" type="search" placeholder="Search code, patient, ward/room, diagnosis..." value="${esc(f.search)}" />
                <select id="admStatusFilter" class="filter-select">
                  <option value="">All Statuses</option>
                  <option value="Admitted">Admitted</option>
                  <option value="Discharged">Discharged</option>
                </select>
              </div>
              <button class="btn btn-primary" id="addAdmBtn">+ Admit Patient</button>
            </div>
            <div class="table-wrap" id="admsTableWrap"></div>
          </div>
        </div>
      `;
      $("admStatusFilter").value = f.status;
      $("admSearchInput").addEventListener("input", debounce((e) => {
        state.filters.admissions.search = e.target.value;
        fetchAndRenderAdmissions();
      }));
      $("admStatusFilter").addEventListener("change", (e) => {
        state.filters.admissions.status = e.target.value;
        fetchAndRenderAdmissions();
      });
      $("addAdmBtn").addEventListener("click", () => openAdmissionModal());
    }

    $("admsCountLabel").textContent = `${state.admissions.length} admission(s)`;
    const wrap = $("admsTableWrap");
    if (state.admissions.length === 0) {
      wrap.innerHTML = `<div class="empty-state">No admission records match your filter.</div>`;
      return;
    }

    wrap.innerHTML = `
      <table>
        <thead>
          <tr><th>Code</th><th>Patient</th><th>Attending Doctor</th><th>Ward / Room</th><th>Admitted</th><th>Discharged</th><th>Diagnosis</th><th>Status</th><th>Actions</th></tr>
        </thead>
        <tbody>
          ${state.admissions.map((adm) => `
            <tr>
              <td><span class="code-badge">${esc(adm.admissionCode)}</span></td>
              <td><strong>${esc(adm.patientName)}</strong><div class="subtext">${esc(adm.patientCode)}</div></td>
              <td>${esc(adm.doctorName)}<div class="subtext">${esc(adm.departmentName)}</div></td>
              <td>${esc(adm.wardRoom)}</td>
              <td>${esc(adm.admissionDate)}</td>
              <td>${esc(adm.dischargeDate || "—")}</td>
              <td>${esc(adm.diagnosisSummary)}</td>
              <td>${statusBadge(adm.status)}</td>
              <td>
                <div class="actions-cell">
                  <button class="btn btn-secondary btn-sm" data-act="edit" data-id="${adm.admissionId}">Edit</button>
                  ${adm.status === "Admitted" ? `<button class="btn btn-primary btn-sm" data-act="discharge" data-id="${adm.admissionId}">Discharge</button>` : ""}
                  <button class="btn btn-danger btn-sm" data-act="delete" data-id="${adm.admissionId}">Delete</button>
                </div>
              </td>
            </tr>
          `).join("")}
        </tbody>
      </table>
    `;

    wrap.querySelectorAll("[data-act]").forEach((btn) => {
      const id = Number(btn.dataset.id);
      const adm = state.admissions.find((x) => x.admissionId === id);
      const act = btn.dataset.act;
      btn.addEventListener("click", () => {
        if (act === "edit") openAdmissionModal(adm);
        else if (act === "discharge") openDischargeModal(adm);
        else confirmDelete("Delete Admission Record", `Delete admission ${adm.admissionCode} for ${adm.patientName}?`, async () => {
          const res = await api(`/api/admissions/${id}`, { method: "DELETE" });
          showToast(res.message, "success");
          await fetchAndRenderAdmissions();
        });
      });
    });
  }

  async function openAdmissionModal(adm = null) {
    if (state.patients.length === 0 || state.doctors.length === 0 || state.departments.length === 0) {
      await loadReferenceLists();
    }
    const isEdit = Boolean(adm);
    openModal(isEdit ? `Edit Admission — ${adm.admissionCode}` : "Admit Patient", `
      <form id="admForm" novalidate>
        <div class="form-grid">
          <div class="form-group">
            <label for="adPatient">Patient <span class="req">*</span></label>
            <select id="adPatient" name="patientId" required>
              <option value="">Select patient...</option>
              ${state.patients.map((p) => `<option value="${p.patientId}" ${adm?.patientId === p.patientId ? "selected" : ""}>${esc(p.fullName)} (${esc(p.patientCode)})</option>`).join("")}
            </select>
            <span class="field-error" data-error-for="patientId"></span>
          </div>
          <div class="form-group">
            <label for="adDoctor">Attending Doctor <span class="req">*</span></label>
            <select id="adDoctor" name="doctorId" required>
              <option value="">Select doctor...</option>
              ${state.doctors.map((d) => `<option value="${d.doctorId}" data-dept="${d.departmentId}" ${adm?.doctorId === d.doctorId ? "selected" : ""}>${esc(d.fullName)}</option>`).join("")}
            </select>
            <span class="field-error" data-error-for="doctorId"></span>
          </div>
          <div class="form-group">
            <label for="adDept">Department <span class="req">*</span></label>
            <select id="adDept" name="departmentId" required>
              <option value="">Select department...</option>
              ${state.departments.map((d) => `<option value="${d.departmentId}" ${adm?.departmentId === d.departmentId ? "selected" : ""}>${esc(d.name)}</option>`).join("")}
            </select>
            <span class="field-error" data-error-for="departmentId"></span>
          </div>
          <div class="form-group">
            <label for="adWard">Ward / Room <span class="req">*</span></label>
            <input id="adWard" name="wardRoom" value="${esc(adm?.wardRoom || "")}" placeholder="e.g. Surgical Ward A - Room 302" required />
            <span class="field-error" data-error-for="wardRoom"></span>
          </div>
          <div class="form-group">
            <label for="adDate">Admission Date <span class="req">*</span></label>
            <input id="adDate" name="admissionDate" type="date" value="${esc(adm?.admissionDate || todayIso())}" required />
            <span class="field-error" data-error-for="admissionDate"></span>
          </div>
          <div class="form-group">
            <label for="adStatus">Status</label>
            <select id="adStatus" name="status">
              <option value="Admitted" ${(adm?.status || "Admitted") === "Admitted" ? "selected" : ""}>Admitted</option>
              <option value="Discharged" ${adm?.status === "Discharged" ? "selected" : ""}>Discharged</option>
            </select>
            <span class="field-error" data-error-for="status"></span>
          </div>
          <div class="form-group">
            <label for="adDischarge">Discharge Date (if Discharged)</label>
            <input id="adDischarge" name="dischargeDate" type="date" value="${esc(adm?.dischargeDate || "")}" />
            <span class="field-error" data-error-for="dischargeDate"></span>
          </div>
          <div class="form-group span-2">
            <label for="adDiagnosis">Diagnosis / Admission Notes <span class="req">*</span></label>
            <textarea id="adDiagnosis" name="diagnosisSummary" rows="2" placeholder="Primary reason for admission..." required>${esc(adm?.diagnosisSummary || "")}</textarea>
            <span class="field-error" data-error-for="diagnosisSummary"></span>
          </div>
        </div>
        <div class="modal-footer">
          <button type="button" class="btn btn-secondary" data-close-modal>Cancel</button>
          <button type="submit" class="btn btn-primary">${isEdit ? "Save Changes" : "Admit Patient"}</button>
        </div>
      </form>
    `);

    $("adDoctor").addEventListener("change", (e) => {
      const opt = e.target.selectedOptions[0];
      if (opt?.dataset.dept) $("adDept").value = opt.dataset.dept;
    });

    $("admForm").addEventListener("submit", async (e) => {
      e.preventDefault();
      const form = e.currentTarget;
      clearFormErrors(form);
      const payload = {
        admissionCode: adm?.admissionCode || "",
        patientId: Number(form.patientId.value || 0),
        doctorId: Number(form.doctorId.value || 0),
        departmentId: Number(form.departmentId.value || 0),
        wardRoom: form.wardRoom.value.trim(),
        admissionDate: form.admissionDate.value,
        dischargeDate: form.dischargeDate.value || null,
        diagnosisSummary: form.diagnosisSummary.value.trim(),
        status: form.status.value
      };

      const errs = {};
      if (!payload.patientId) errs.patientId = "Please select a patient.";
      if (!payload.doctorId) errs.doctorId = "Please select an attending doctor.";
      if (!payload.departmentId) errs.departmentId = "Please select a department.";
      if (!payload.wardRoom) errs.wardRoom = "Ward / Room is required.";
      if (!payload.admissionDate) errs.admissionDate = "Admission date is required.";
      if (!payload.diagnosisSummary) errs.diagnosisSummary = "Diagnosis summary is required.";
      if (Object.keys(errs).length > 0) {
        applyFieldErrors(form, errs);
        return;
      }

      await submitModalForm(form, async () => {
        const res = await api(isEdit ? `/api/admissions/${adm.admissionId}` : "/api/admissions", {
          method: isEdit ? "PUT" : "POST",
          body: JSON.stringify(payload)
        });
        showToast(res.message, "success");
        closeModal();
        if (state.view === "admissions") await fetchAndRenderAdmissions();
        else await loadAndRenderCurrentView();
      });
    });
  }

  function openDischargeModal(adm) {
    openModal(`Discharge Patient — ${adm.patientName}`, `
      <form id="dischargeForm" novalidate>
        <p class="subtext" style="margin-top:0">
          Admission <strong>${esc(adm.admissionCode)}</strong> &bull; ${esc(adm.wardRoom)} &bull; Admitted on <strong>${esc(adm.admissionDate)}</strong>
        </p>
        <div class="form-group">
          <label for="disDate">Discharge Date <span class="req">*</span></label>
          <input id="disDate" name="dischargeDate" type="date" min="${esc(adm.admissionDate)}" value="${todayIso()}" required />
          <span class="field-error" data-error-for="dischargeDate"></span>
        </div>
        <div class="form-group">
          <label for="disDiag">Final Discharge Notes / Diagnosis</label>
          <textarea id="disDiag" name="diagnosisSummary" rows="3">${esc(adm.diagnosisSummary)}</textarea>
          <span class="field-error" data-error-for="diagnosisSummary"></span>
        </div>
        <div class="modal-footer">
          <button type="button" class="btn btn-secondary" data-close-modal>Cancel</button>
          <button type="submit" class="btn btn-primary">Confirm Discharge</button>
        </div>
      </form>
    `);

    $("dischargeForm").addEventListener("submit", async (e) => {
      e.preventDefault();
      const form = e.currentTarget;
      clearFormErrors(form);
      await submitModalForm(form, async () => {
        const res = await api(`/api/admissions/${adm.admissionId}/discharge`, {
          method: "POST",
          body: JSON.stringify({
            dischargeDate: form.dischargeDate.value,
            diagnosisSummary: form.diagnosisSummary.value.trim()
          })
        });
        showToast(res.message, "success");
        closeModal();
        await fetchAndRenderAdmissions();
      });
    });
  }

  // =========================================================================
  // 7. Billing & Payment Management
  // =========================================================================

  async function fetchAndRenderBilling() {
    const f = state.filters.billing;
    const qs = new URLSearchParams({ search: f.search, status: f.status }).toString();
    state.bills = await api(`/api/billing?${qs}`);
    renderBillingShell();
  }

  function renderBillingShell() {
    const f = state.filters.billing;
    if (!$("billSearchInput")) {
      $("mainContent").innerHTML = `
        <div class="kpi-grid" id="billingKpiRow"></div>
        <div class="panel">
          <div class="panel-header">
            <h3>Invoices &amp; Payment Ledger</h3>
            <span class="subtext" id="billsCountLabel"></span>
          </div>
          <div class="panel-body">
            <div class="toolbar">
              <div class="toolbar-filters">
                <input id="billSearchInput" class="search-input" type="search" placeholder="Search invoice #, patient, service..." value="${esc(f.search)}" />
                <select id="billStatusFilter" class="filter-select">
                  <option value="">All Statuses</option>
                  <option value="Unpaid">Unpaid</option>
                  <option value="Partial">Partial</option>
                  <option value="Paid">Paid</option>
                </select>
              </div>
              <button class="btn btn-primary" id="addBillBtn">+ Create Invoice</button>
            </div>
            <div class="table-wrap" id="billsTableWrap"></div>
          </div>
        </div>
      `;
      $("billStatusFilter").value = f.status;
      $("billSearchInput").addEventListener("input", debounce((e) => {
        state.filters.billing.search = e.target.value;
        fetchAndRenderBilling();
      }));
      $("billStatusFilter").addEventListener("change", (e) => {
        state.filters.billing.status = e.target.value;
        fetchAndRenderBilling();
      });
      $("addBillBtn").addEventListener("click", () => openBillingModal());
    }

    const totalCharges = state.bills.reduce((acc, b) => acc + Number(b.serviceCharges || 0), 0);
    const totalPaid = state.bills.reduce((acc, b) => acc + Number(b.amountPaid || 0), 0);
    const totalBalance = state.bills.reduce((acc, b) => acc + Number(b.outstandingBalance || 0), 0);
    const openCount = state.bills.filter((b) => b.status !== "Paid").length;

    $("billingKpiRow").innerHTML = `
      <div class="kpi-card teal"><div class="kpi-label">Total Service Charges</div><div class="kpi-value">${money(totalCharges)}</div></div>
      <div class="kpi-card green"><div class="kpi-label">Total Payments Received</div><div class="kpi-value">${money(totalPaid)}</div></div>
      <div class="kpi-card amber"><div class="kpi-label">Outstanding Balance</div><div class="kpi-value money-due">${money(totalBalance)}</div></div>
      <div class="kpi-card blue"><div class="kpi-label">Open Invoices</div><div class="kpi-value">${openCount}</div></div>
    `;

    $("billsCountLabel").textContent = `${state.bills.length} invoice(s)`;
    const wrap = $("billsTableWrap");
    if (state.bills.length === 0) {
      wrap.innerHTML = `<div class="empty-state">No billing records match your filter.</div>`;
      return;
    }

    wrap.innerHTML = `
      <table>
        <thead>
          <tr><th>Invoice #</th><th>Patient</th><th>Service Description</th><th>Charges</th><th>Paid</th><th>Balance</th><th>Payment Date</th><th>Status</th><th>Actions</th></tr>
        </thead>
        <tbody>
          ${state.bills.map((b) => `
            <tr>
              <td><span class="code-badge">${esc(b.invoiceNumber)}</span></td>
              <td><strong>${esc(b.patientName)}</strong><div class="subtext">${esc(b.patientCode)}</div></td>
              <td>${esc(b.serviceDescription)}<div class="subtext">${esc(b.paymentMethod)}</div></td>
              <td class="money">${money(b.serviceCharges)}</td>
              <td class="money">${money(b.amountPaid)}</td>
              <td class="money ${b.outstandingBalance > 0 ? "money-due" : ""}">${money(b.outstandingBalance)}</td>
              <td>${esc(b.paymentDate || "—")}</td>
              <td>${statusBadge(b.status)}</td>
              <td>
                <div class="actions-cell">
                  ${b.outstandingBalance > 0 ? `<button class="btn btn-primary btn-sm" data-act="pay" data-id="${b.billId}">Pay</button>` : ""}
                  <button class="btn btn-secondary btn-sm" data-act="history" data-id="${b.billId}">History</button>
                  <button class="btn btn-secondary btn-sm" data-act="edit" data-id="${b.billId}">Edit</button>
                  <button class="btn btn-danger btn-sm" data-act="delete" data-id="${b.billId}">Delete</button>
                </div>
              </td>
            </tr>
          `).join("")}
        </tbody>
      </table>
    `;

    wrap.querySelectorAll("[data-act]").forEach((btn) => {
      const id = Number(btn.dataset.id);
      const bill = state.bills.find((x) => x.billId === id);
      const act = btn.dataset.act;
      btn.addEventListener("click", () => {
        if (act === "pay") openRecordPaymentModal(bill);
        else if (act === "history") openPaymentHistoryModal(bill);
        else if (act === "edit") openBillingModal(bill);
        else confirmDelete("Delete Invoice", `Delete invoice ${bill.invoiceNumber} (${bill.patientName})?`, async () => {
          const res = await api(`/api/billing/${id}`, { method: "DELETE" });
          showToast(res.message, "success");
          await fetchAndRenderBilling();
        });
      });
    });
  }

  async function openBillingModal(bill = null) {
    if (state.patients.length === 0) {
      state.patients = await api("/api/patients");
    }
    const isEdit = Boolean(bill);
    openModal(isEdit ? `Edit Invoice — ${bill.invoiceNumber}` : "Create New Invoice", `
      <form id="billForm" novalidate>
        <div class="form-grid">
          <div class="form-group">
            <label for="bPatient">Patient <span class="req">*</span></label>
            <select id="bPatient" name="patientId" required>
              <option value="">Select patient...</option>
              ${state.patients.map((p) => `<option value="${p.patientId}" ${bill?.patientId === p.patientId ? "selected" : ""}>${esc(p.fullName)} (${esc(p.patientCode)})</option>`).join("")}
            </select>
            <span class="field-error" data-error-for="patientId"></span>
          </div>
          <div class="form-group">
            <label for="bInvoice">Invoice Number (Optional)</label>
            <input id="bInvoice" name="invoiceNumber" value="${esc(bill?.invoiceNumber || "")}" placeholder="Auto-generated if empty" />
            <span class="field-error" data-error-for="invoiceNumber"></span>
          </div>
          <div class="form-group span-2">
            <label for="bDesc">Service Description <span class="req">*</span></label>
            <input id="bDesc" name="serviceDescription" value="${esc(bill?.serviceDescription || "")}" placeholder="e.g. Consultation, Lab Panel &amp; Medication" required />
            <span class="field-error" data-error-for="serviceDescription"></span>
          </div>
          <div class="form-group">
            <label for="bCharges">Service Charges ($) <span class="req">*</span></label>
            <input id="bCharges" name="serviceCharges" type="number" step="0.01" min="0.01" value="${bill ? Number(bill.serviceCharges).toFixed(2) : ""}" required />
            <span class="field-error" data-error-for="serviceCharges"></span>
          </div>
          <div class="form-group">
            <label for="bPaid">Amount Paid ($)</label>
            <input id="bPaid" name="amountPaid" type="number" step="0.01" min="0" value="${bill ? Number(bill.amountPaid).toFixed(2) : "0.00"}" />
            <span class="field-error" data-error-for="amountPaid"></span>
          </div>
          <div class="form-group">
            <label for="bDate">Payment Date</label>
            <input id="bDate" name="paymentDate" type="date" value="${esc(bill?.paymentDate || todayIso())}" />
            <span class="field-error" data-error-for="paymentDate"></span>
          </div>
          <div class="form-group">
            <label for="bMethod">Payment Method</label>
            <select id="bMethod" name="paymentMethod">
              ${["Pending", "Cash", "Card", "Bank Transfer", "Insurance"].map((m) => `<option value="${m}" ${(bill?.paymentMethod || "Pending") === m ? "selected" : ""}>${m}</option>`).join("")}
            </select>
            <span class="field-error" data-error-for="paymentMethod"></span>
          </div>
          <div class="form-group span-2">
            <div class="detail-kv-grid" style="margin-bottom:4px">
              <div><div class="detail-kv-label">Calculated Balance</div><div class="detail-kv-val money-due" id="bPreviewBalance">$0.00</div></div>
              <div><div class="detail-kv-label">Invoice Status</div><div class="detail-kv-val" id="bPreviewStatus">Unpaid</div></div>
            </div>
          </div>
          <div class="form-group span-2">
            <label for="bNotes">Notes</label>
            <input id="bNotes" name="notes" value="${esc(bill?.notes || "")}" placeholder="Optional billing reference..." />
          </div>
        </div>
        <div class="modal-footer">
          <button type="button" class="btn btn-secondary" data-close-modal>Cancel</button>
          <button type="submit" class="btn btn-primary">${isEdit ? "Save Changes" : "Create Invoice"}</button>
        </div>
      </form>
    `);

    const updateBalancePreview = () => {
      const ch = Number($("bCharges").value || 0);
      const pd = Number($("bPaid").value || 0);
      const bal = Math.max(0, ch - pd);
      $("bPreviewBalance").textContent = money(bal);
      $("bPreviewStatus").textContent = pd <= 0 ? "Unpaid" : (pd >= ch && ch > 0 ? "Paid" : "Partial");
      if (pd > 0 && $("bMethod").value === "Pending") {
        $("bMethod").value = "Card";
      }
    };
    $("bCharges").addEventListener("input", updateBalancePreview);
    $("bPaid").addEventListener("input", updateBalancePreview);
    updateBalancePreview();

    $("billForm").addEventListener("submit", async (e) => {
      e.preventDefault();
      const form = e.currentTarget;
      clearFormErrors(form);
      const charges = Number(form.serviceCharges.value || 0);
      const paid = Number(form.amountPaid.value || 0);
      const payload = {
        invoiceNumber: form.invoiceNumber.value.trim(),
        patientId: Number(form.patientId.value || 0),
        serviceDescription: form.serviceDescription.value.trim(),
        serviceCharges: charges,
        amountPaid: paid,
        paymentDate: paid > 0 ? form.paymentDate.value : null,
        paymentMethod: paid > 0 ? form.paymentMethod.value : "Pending",
        notes: form.notes.value.trim()
      };

      const errs = {};
      if (!payload.patientId) errs.patientId = "Please select a patient.";
      if (!payload.serviceDescription) errs.serviceDescription = "Service description is required.";
      if (!(charges > 0)) errs.serviceCharges = "Service charges must be greater than $0.00.";
      if (paid < 0) errs.amountPaid = "Payment amount cannot be negative.";
      if (charges > 0 && paid > charges) errs.amountPaid = "Payment cannot exceed service charges.";
      if (Object.keys(errs).length > 0) {
        applyFieldErrors(form, errs);
        return;
      }

      await submitModalForm(form, async () => {
        const res = await api(isEdit ? `/api/billing/${bill.billId}` : "/api/billing", {
          method: isEdit ? "PUT" : "POST",
          body: JSON.stringify(payload)
        });
        showToast(res.message, "success");
        closeModal();
        if (state.view === "billing") await fetchAndRenderBilling();
        else await loadAndRenderCurrentView();
      });
    });
  }

  function openRecordPaymentModal(bill) {
    openModal(`Record Payment — ${bill.invoiceNumber}`, `
      <form id="payForm" novalidate>
        <div class="detail-kv-grid">
          <div><div class="detail-kv-label">Patient</div><div class="detail-kv-val">${esc(bill.patientName)}</div></div>
          <div><div class="detail-kv-label">Service</div><div class="detail-kv-val">${esc(bill.serviceDescription)}</div></div>
          <div><div class="detail-kv-label">Total Charges</div><div class="detail-kv-val money">${money(bill.serviceCharges)}</div></div>
          <div><div class="detail-kv-label">Outstanding Balance</div><div class="detail-kv-val money money-due">${money(bill.outstandingBalance)}</div></div>
        </div>
        <div class="form-grid">
          <div class="form-group">
            <label for="payAmt">Payment Amount ($) <span class="req">*</span></label>
            <input id="payAmt" name="amount" type="number" step="0.01" min="0.01" max="${Number(bill.outstandingBalance).toFixed(2)}" value="${Number(bill.outstandingBalance).toFixed(2)}" required />
            <span class="field-error" data-error-for="amount"></span>
          </div>
          <div class="form-group">
            <label for="payDate">Payment Date <span class="req">*</span></label>
            <input id="payDate" name="paymentDate" type="date" value="${todayIso()}" required />
            <span class="field-error" data-error-for="paymentDate"></span>
          </div>
          <div class="form-group">
            <label for="payMethod">Payment Method <span class="req">*</span></label>
            <select id="payMethod" name="paymentMethod">
              <option value="Card">Card</option>
              <option value="Cash">Cash</option>
              <option value="Bank Transfer">Bank Transfer</option>
              <option value="Insurance">Insurance</option>
            </select>
            <span class="field-error" data-error-for="paymentMethod"></span>
          </div>
          <div class="form-group">
            <label for="payRef">Reference / Receipt Note</label>
            <input id="payRef" name="referenceNote" placeholder="e.g. POS Receipt #402" />
          </div>
        </div>
        <div class="modal-footer">
          <button type="button" class="btn btn-secondary" data-close-modal>Cancel</button>
          <button type="submit" class="btn btn-primary">Record Payment</button>
        </div>
      </form>
    `);

    $("payForm").addEventListener("submit", async (e) => {
      e.preventDefault();
      const form = e.currentTarget;
      clearFormErrors(form);
      const amount = Number(form.amount.value || 0);
      if (!(amount > 0)) {
        applyFieldErrors(form, { amount: "Payment amount must be greater than $0.00." });
        return;
      }

      await submitModalForm(form, async () => {
        const res = await api(`/api/billing/${bill.billId}/payments`, {
          method: "POST",
          body: JSON.stringify({
            amount,
            paymentDate: form.paymentDate.value,
            paymentMethod: form.paymentMethod.value,
            referenceNote: form.referenceNote.value.trim()
          })
        });
        showToast(res.message, "success");
        closeModal();
        await fetchAndRenderBilling();
      });
    });
  }

  async function openPaymentHistoryModal(bill) {
    try {
      const txns = await api(`/api/billing/${bill.billId}/payments`);
      openModal(`Payment History — ${bill.invoiceNumber}`, `
        <div class="detail-kv-grid">
          <div><div class="detail-kv-label">Patient</div><div class="detail-kv-val">${esc(bill.patientName)}</div></div>
          <div><div class="detail-kv-label">Status</div><div class="detail-kv-val">${statusBadge(bill.status)}</div></div>
          <div><div class="detail-kv-label">Total Charges / Paid</div><div class="detail-kv-val">${money(bill.serviceCharges)} / ${money(bill.amountPaid)}</div></div>
          <div><div class="detail-kv-label">Outstanding</div><div class="detail-kv-val money-due">${money(bill.outstandingBalance)}</div></div>
        </div>
        ${txns.length === 0 ? `<div class="empty-state">No payments have been recorded for this invoice yet.</div>` : `
          <table>
            <thead><tr><th>Date</th><th>Amount</th><th>Method</th><th>Reference</th><th>Recorded By</th></tr></thead>
            <tbody>
              ${txns.map((t) => `
                <tr>
                  <td>${esc(t.paymentDate)}</td>
                  <td class="money">${money(t.amount)}</td>
                  <td>${esc(t.paymentMethod)}</td>
                  <td>${esc(t.referenceNote || "—")}</td>
                  <td>${esc(t.recordedBy)}</td>
                </tr>`).join("")}
            </tbody>
          </table>`}
        <div class="modal-footer">
          <button type="button" class="btn btn-secondary" data-close-modal>Close</button>
        </div>
      `);
    } catch (err) {
      showToast(err.message, "error");
    }
  }

  // =========================================================================
  // 8. Reports Module
  // =========================================================================

  function renderReports() {
    const r = state.reports;
    if (!r) return;
    const s = r.summary;

    $("mainContent").innerHTML = `
      <div class="tabs-bar no-print">
        <button class="tab-btn ${state.reportTab === "patients" ? "active" : ""}" data-rtab="patients">Patients Report (${r.patients.length})</button>
        <button class="tab-btn ${state.reportTab === "appointments" ? "active" : ""}" data-rtab="appointments">Appointments Report (${r.appointments.length})</button>
        <button class="tab-btn ${state.reportTab === "admissions" ? "active" : ""}" data-rtab="admissions">Admissions Report (${r.admissions.length})</button>
        <button class="tab-btn ${state.reportTab === "billing" ? "active" : ""}" data-rtab="billing">Payments &amp; Billing Report (${r.bills.length})</button>
        <div style="margin-left:auto; display:flex; gap:8px;">
          <button class="btn btn-secondary" id="exportCsvBtn">Export CSV</button>
          <button class="btn btn-primary" id="printReportBtn">Print Report</button>
        </div>
      </div>

      <div id="reportBody"></div>
    `;

    $("mainContent").querySelectorAll("[data-rtab]").forEach((btn) => {
      btn.addEventListener("click", () => {
        state.reportTab = btn.dataset.rtab;
        renderReports();
      });
    });

    $("printReportBtn").addEventListener("click", () => window.print());
    $("exportCsvBtn").addEventListener("click", () => exportCurrentReportCsv(r));

    const body = $("reportBody");
    if (state.reportTab === "patients") {
      body.innerHTML = `
        <div class="dashboard-split">
          <div class="panel">
            <div class="panel-header"><h3>Patients by Gender</h3></div>
            <div class="panel-body">${renderBreakdownBars(r.patientsByGender, r.patients.length)}</div>
          </div>
          <div class="panel">
            <div class="panel-header"><h3>Patients by Blood Group</h3></div>
            <div class="panel-body">${renderBreakdownBars(r.patientsByBloodGroup, r.patients.length)}</div>
          </div>
        </div>
        <div class="panel">
          <div class="panel-header"><h3>Complete Registered Patients List</h3><span class="subtext">${r.patients.length} patient(s)</span></div>
          <div class="table-wrap">
            <table>
              <thead><tr><th>Patient ID</th><th>Name</th><th>DOB (Age)</th><th>Gender</th><th>Blood</th><th>Phone</th><th>Registered</th></tr></thead>
              <tbody>
                ${r.patients.map((p) => `<tr><td>${esc(p.patientCode)}</td><td>${esc(p.fullName)}</td><td>${esc(p.dateOfBirth)} (${p.age})</td><td>${esc(p.gender)}</td><td>${esc(p.bloodGroup)}</td><td>${esc(p.phone)}</td><td>${esc(p.registeredAt)}</td></tr>`).join("")}
              </tbody>
            </table>
          </div>
        </div>
      `;
    } else if (state.reportTab === "appointments") {
      body.innerHTML = `
        <div class="kpi-grid">
          <div class="kpi-card teal"><div class="kpi-label">Total Appointments</div><div class="kpi-value">${r.appointments.length}</div></div>
          <div class="kpi-card blue"><div class="kpi-label">Scheduled</div><div class="kpi-value">${s.scheduledAppointments}</div></div>
          <div class="kpi-card green"><div class="kpi-label">Completed</div><div class="kpi-value">${s.completedAppointments}</div></div>
          <div class="kpi-card amber"><div class="kpi-label">Cancelled</div><div class="kpi-value">${s.cancelledAppointments}</div></div>
        </div>
        <div class="panel">
          <div class="panel-header"><h3>Appointments by Department</h3></div>
          <div class="panel-body">${renderBreakdownBars(r.appointmentsByDepartment, r.appointments.length)}</div>
        </div>
        <div class="panel">
          <div class="panel-header"><h3>Appointments Summary Table</h3></div>
          <div class="table-wrap">
            <table>
              <thead><tr><th>Code</th><th>Date / Time</th><th>Patient</th><th>Doctor</th><th>Department</th><th>Reason</th><th>Status</th></tr></thead>
              <tbody>
                ${r.appointments.map((a) => `<tr><td>${esc(a.appointmentCode)}</td><td>${esc(a.appointmentDate)} ${esc(a.appointmentTime)}</td><td>${esc(a.patientName)}</td><td>${esc(a.doctorName)}</td><td>${esc(a.departmentName)}</td><td>${esc(a.reason)}</td><td>${statusBadge(a.status)}</td></tr>`).join("")}
              </tbody>
            </table>
          </div>
        </div>
      `;
    } else if (state.reportTab === "admissions") {
      body.innerHTML = `
        <div class="kpi-grid">
          <div class="kpi-card teal"><div class="kpi-label">Total Admissions</div><div class="kpi-value">${r.admissions.length}</div></div>
          <div class="kpi-card amber"><div class="kpi-label">Currently Admitted</div><div class="kpi-value">${s.activeAdmissions}</div></div>
          <div class="kpi-card green"><div class="kpi-label">Discharged</div><div class="kpi-value">${s.dischargedAdmissions}</div></div>
          <div class="kpi-card blue"><div class="kpi-label">Departments Involved</div><div class="kpi-value">${r.admissionsByDepartment.filter((x) => x.count > 0).length}</div></div>
        </div>
        <div class="panel">
          <div class="panel-header"><h3>Admissions by Department</h3></div>
          <div class="panel-body">${renderBreakdownBars(r.admissionsByDepartment, r.admissions.length)}</div>
        </div>
        <div class="panel">
          <div class="panel-header"><h3>Admissions &amp; Discharge Log</h3></div>
          <div class="table-wrap">
            <table>
              <thead><tr><th>Code</th><th>Patient</th><th>Doctor</th><th>Ward / Room</th><th>Admitted</th><th>Discharged</th><th>Status</th></tr></thead>
              <tbody>
                ${r.admissions.map((a) => `<tr><td>${esc(a.admissionCode)}</td><td>${esc(a.patientName)}</td><td>${esc(a.doctorName)}</td><td>${esc(a.wardRoom)}</td><td>${esc(a.admissionDate)}</td><td>${esc(a.dischargeDate || "Active")}</td><td>${statusBadge(a.status)}</td></tr>`).join("")}
              </tbody>
            </table>
          </div>
        </div>
      `;
    } else {
      body.innerHTML = `
        <div class="kpi-grid">
          <div class="kpi-card teal"><div class="kpi-label">Total Billed</div><div class="kpi-value">${money(s.totalServiceCharges)}</div></div>
          <div class="kpi-card green"><div class="kpi-label">Total Collected</div><div class="kpi-value">${money(s.totalAmountPaid)}</div></div>
          <div class="kpi-card amber"><div class="kpi-label">Outstanding Balance</div><div class="kpi-value money-due">${money(s.totalOutstandingBalance)}</div></div>
          <div class="kpi-card blue"><div class="kpi-label">Payment Transactions</div><div class="kpi-value">${r.transactions.length}</div></div>
        </div>
        <div class="panel">
          <div class="panel-header"><h3>Invoices Summary</h3></div>
          <div class="table-wrap">
            <table>
              <thead><tr><th>Invoice</th><th>Patient</th><th>Service</th><th>Charges</th><th>Paid</th><th>Balance</th><th>Status</th></tr></thead>
              <tbody>
                ${r.bills.map((b) => `<tr><td>${esc(b.invoiceNumber)}</td><td>${esc(b.patientName)}</td><td>${esc(b.serviceDescription)}</td><td class="money">${money(b.serviceCharges)}</td><td class="money">${money(b.amountPaid)}</td><td class="money money-due">${money(b.outstandingBalance)}</td><td>${statusBadge(b.status)}</td></tr>`).join("")}
              </tbody>
            </table>
          </div>
        </div>
        <div class="panel">
          <div class="panel-header"><h3>Recorded Payment Transactions</h3></div>
          <div class="table-wrap">
            <table>
              <thead><tr><th>Date</th><th>Invoice</th><th>Patient</th><th>Method</th><th>Amount</th><th>Reference</th><th>Recorded By</th></tr></thead>
              <tbody>
                ${r.transactions.map((t) => `<tr><td>${esc(t.paymentDate)}</td><td>${esc(t.invoiceNumber)}</td><td>${esc(t.patientName)}</td><td>${esc(t.paymentMethod)}</td><td class="money">${money(t.amount)}</td><td>${esc(t.referenceNote || "—")}</td><td>${esc(t.recordedBy)}</td></tr>`).join("")}
              </tbody>
            </table>
          </div>
        </div>
      `;
    }
  }

  function renderBreakdownBars(items, total) {
    if (!items || items.length === 0) return `<p class="subtext">No data available.</p>`;
    const denom = Math.max(1, total);
    return `
      <div class="breakdown-list">
        ${items.map((item) => {
          const pct = Math.round((item.count / denom) * 100);
          return `
            <div class="breakdown-row">
              <span>${esc(item.label)}</span>
              <div class="bar-track"><div class="bar-fill" style="width:${pct}%"></div></div>
              <strong>${item.count}</strong>
            </div>
          `;
        }).join("")}
      </div>
    `;
  }

  function exportCurrentReportCsv(r) {
    let headers = [];
    let rows = [];
    let filename = `hms-${state.reportTab}-report.csv`;

    if (state.reportTab === "patients") {
      headers = ["PatientCode", "FullName", "DateOfBirth", "Age", "Gender", "BloodGroup", "Phone", "Email", "Address"];
      rows = r.patients.map((p) => [p.patientCode, p.fullName, p.dateOfBirth, p.age, p.gender, p.bloodGroup, p.phone, p.email, p.address]);
    } else if (state.reportTab === "appointments") {
      headers = ["AppointmentCode", "Date", "Time", "Patient", "Doctor", "Department", "Reason", "Status"];
      rows = r.appointments.map((a) => [a.appointmentCode, a.appointmentDate, a.appointmentTime, a.patientName, a.doctorName, a.departmentName, a.reason, a.status]);
    } else if (state.reportTab === "admissions") {
      headers = ["AdmissionCode", "Patient", "Doctor", "Department", "WardRoom", "AdmissionDate", "DischargeDate", "Diagnosis", "Status"];
      rows = r.admissions.map((a) => [a.admissionCode, a.patientName, a.doctorName, a.departmentName, a.wardRoom, a.admissionDate, a.dischargeDate || "", a.diagnosisSummary, a.status]);
    } else {
      headers = ["InvoiceNumber", "Patient", "ServiceDescription", "ServiceCharges", "AmountPaid", "OutstandingBalance", "PaymentDate", "Method", "Status"];
      rows = r.bills.map((b) => [b.invoiceNumber, b.patientName, b.serviceDescription, b.serviceCharges, b.amountPaid, b.outstandingBalance, b.paymentDate || "", b.paymentMethod, b.status]);
    }

    const csvLine = (arr) => arr.map((v) => `"${String(v ?? "").replace(/"/g, '""')}"`).join(",");
    const csv = [csvLine(headers), ...rows.map(csvLine)].join("\r\n");
    const blob = new Blob([csv], { type: "text/csv;charset=utf-8;" });
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.download = filename;
    document.body.appendChild(link);
    link.click();
    link.remove();
    URL.revokeObjectURL(url);
    showToast(`Exported ${filename}`, "success");
  }

  // =========================================================================
  // Modal, Confirmation & Form Validation Helpers
  // =========================================================================

  function openModal(title, htmlContent) {
    $("modalTitle").textContent = title;
    $("modalAlert").className = "alert hidden";
    $("modalBody").innerHTML = htmlContent;
    $("modalBackdrop").classList.remove("hidden");
    $("modalBody").querySelectorAll("[data-close-modal]").forEach((btn) => {
      btn.addEventListener("click", closeModal);
    });
  }

  function closeModal() {
    $("modalBackdrop").classList.add("hidden");
    $("modalBody").innerHTML = "";
  }

  function confirmDelete(title, message, onConfirm, confirmLabel = "Delete", confirmClass = "btn-danger") {
    openModal(title, `
      <p style="margin-top:0">${esc(message)}</p>
      <div class="modal-footer">
        <button type="button" class="btn btn-secondary" data-close-modal>Back</button>
        <button type="button" class="btn ${confirmClass}" id="confirmActionBtn">${esc(confirmLabel)}</button>
      </div>
    `);

    $("confirmActionBtn").addEventListener("click", async () => {
      const btn = $("confirmActionBtn");
      btn.disabled = true;
      try {
        await onConfirm();
        closeModal();
      } catch (err) {
        const alertEl = $("modalAlert");
        alertEl.textContent = err.message;
        alertEl.className = "alert alert-error";
        showToast(err.message, "error");
        btn.disabled = false;
      }
    });
  }

  async function submitModalForm(form, actionFn) {
    const submitBtn = form.querySelector('button[type="submit"]');
    if (submitBtn) submitBtn.disabled = true;
    $("modalAlert").className = "alert hidden";

    try {
      await actionFn();
    } catch (err) {
      const alertEl = $("modalAlert");
      alertEl.textContent = err.message;
      alertEl.className = "alert alert-error";
      if (err.fieldErrors) {
        applyFieldErrors(form, err.fieldErrors);
      }
    } finally {
      if (submitBtn) submitBtn.disabled = false;
    }
  }

  function clearFormErrors(form) {
    form.querySelectorAll(".invalid").forEach((el) => el.classList.remove("invalid"));
    form.querySelectorAll(".field-error").forEach((el) => { el.textContent = ""; });
  }

  function setFieldError(form, fieldName, message) {
    const input = form.querySelector(`[name="${fieldName}"]`);
    const errEl = form.querySelector(`[data-error-for="${fieldName}"]`);
    if (input) input.classList.add("invalid");
    if (errEl) errEl.textContent = message;
  }

  function applyFieldErrors(form, fieldErrors) {
    Object.entries(fieldErrors).forEach(([field, msg]) => setFieldError(form, field, msg));
  }

  document.addEventListener("DOMContentLoaded", init);
})();

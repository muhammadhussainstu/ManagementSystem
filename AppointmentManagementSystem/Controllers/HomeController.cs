using merge.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Data;
using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;

namespace merge.Controllers
{
    public class HomeController : Controller
    {
        private readonly IConfiguration _configuration;
        private readonly string _connectionString;

        public HomeController(IConfiguration configuration)
        {
            _configuration = configuration;
            _connectionString = configuration.GetConnectionString("DefaultConnection")
                ?? "Server=DESKTOP-NUADMML;Database=Applications;Integrated Security=True;TrustServerCertificate=True;";
        }

        public IActionResult Index()
        {
            string? currentUserName = HttpContext.Session.GetString("UserName");
            string? currentUserEmail = HttpContext.Session.GetString("UserEmail");

            ViewBag.User = currentUserName;
            ViewBag.UserName = currentUserName;
            ViewBag.UserEmail = currentUserEmail;
            ViewBag.IsLoggedIn = !string.IsNullOrWhiteSpace(currentUserEmail);

            string? pendingOtp = HttpContext.Session.GetString("OtpCode");
            string? pendingExpiryStr = HttpContext.Session.GetString("OtpExpiry");
            if (!string.IsNullOrWhiteSpace(pendingOtp) &&
                DateTime.TryParse(pendingExpiryStr, out DateTime expiry) &&
                DateTime.UtcNow < expiry)
            {
                ViewBag.GeneratedOtp = pendingOtp;
                ViewBag.OtpSecondsLeft = (int)Math.Ceiling((expiry - DateTime.UtcNow).TotalSeconds);
            }

            List<Applicant> appointments = !string.IsNullOrWhiteSpace(currentUserEmail)
                ? GetAllApplicants()
                : new List<Applicant>();

            return View(appointments);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Login(string email, string password)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            {
                TempData["Message"] = "Field Cannot be Empty!";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                using SqlConnection con = new SqlConnection(_connectionString);
                con.Open();

                string query = @"
                    SELECT U_ID, U_Name, U_email
                    FROM Users
                    WHERE U_email = @U_email AND U_Password = @U_password";

                using SqlCommand cmd = new SqlCommand(query, con);
                cmd.Parameters.Add("@U_email", SqlDbType.NVarChar, 150).Value = email.Trim();
                cmd.Parameters.Add("@U_password", SqlDbType.NVarChar, 255).Value = password;

                using SqlDataReader reader = cmd.ExecuteReader();
                if (reader.Read())
                {
                    string userName = reader["U_Name"]?.ToString() ?? "User";
                    string userEmail = reader["U_email"]?.ToString() ?? email.Trim();

                    HttpContext.Session.SetInt32("UserId", Convert.ToInt32(reader["U_ID"]));
                    HttpContext.Session.SetString("UserName", userName);
                    HttpContext.Session.SetString("UserEmail", userEmail);

                    TempData["Message"] = "Credentials Confirmed / Login Successful :)";
                }
                else
                {
                    TempData["Message"] = "Incorrect Username/Password!";
                }
            }
            catch (Exception ex)
            {
                TempData["Message"] = "Database Error: " + ex.Message;
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Register(string name, string email, string password)
        {
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            {
                TempData["Message"] = "All fields are required!";
                return RedirectToAction(nameof(Index));
            }

            string cleanEmail = email.Trim();

            try
            {
                using SqlConnection con = new SqlConnection(_connectionString);
                con.Open();

                string checkQuery = "SELECT COUNT(1) FROM Users WHERE U_email = @U_email";
                using (SqlCommand checkCmd = new SqlCommand(checkQuery, con))
                {
                    checkCmd.Parameters.Add("@U_email", SqlDbType.NVarChar, 150).Value = cleanEmail;
                    int exists = Convert.ToInt32(checkCmd.ExecuteScalar());
                    if (exists > 0)
                    {
                        TempData["Message"] = "Email already registered. Please sign in.";
                        return RedirectToAction(nameof(Index));
                    }
                }

                string otp = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
                DateTime expiry = DateTime.UtcNow.AddMinutes(5);

                HttpContext.Session.SetString("PendingRegName", name.Trim());
                HttpContext.Session.SetString("PendingRegEmail", cleanEmail);
                HttpContext.Session.SetString("PendingRegPassword", password);
                HttpContext.Session.SetString("OtpCode", otp);
                HttpContext.Session.SetString("OtpExpiry", expiry.ToString("O"));

                bool sent = TrySendOtpEmail(cleanEmail, name.Trim(), otp, out string smtpError);
                TempData["Message"] = sent
                    ? $"OTP sent to {cleanEmail}. Please verify within 5 minutes."
                    : $"Email failed: {smtpError} | Dev OTP: {otp}";
                TempData["ShowOtpModal"] = "true";
            }
            catch (Exception ex)
            {
                TempData["Message"] = "Database Error: " + ex.Message;
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult VerifyOtp(string otpCode)
        {
            string? pendingName = HttpContext.Session.GetString("PendingRegName");
            string? pendingEmail = HttpContext.Session.GetString("PendingRegEmail");
            string? pendingPassword = HttpContext.Session.GetString("PendingRegPassword");
            string? savedOtp = HttpContext.Session.GetString("OtpCode");
            string? expiryStr = HttpContext.Session.GetString("OtpExpiry");

            if (string.IsNullOrWhiteSpace(pendingEmail) || string.IsNullOrWhiteSpace(savedOtp))
            {
                TempData["Message"] = "No pending registration found. Please register again.";
                return RedirectToAction(nameof(Index));
            }

            if (!DateTime.TryParse(expiryStr, out DateTime expiry) || DateTime.UtcNow > expiry)
            {
                ClearPendingRegistrationSession();
                TempData["Message"] = "OTP expired. Please register again.";
                return RedirectToAction(nameof(Index));
            }

            if (string.IsNullOrWhiteSpace(otpCode) || otpCode.Trim() != savedOtp)
            {
                TempData["Message"] = "Invalid OTP code. Please try again.";
                TempData["ShowOtpModal"] = "true";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                using SqlConnection con = new SqlConnection(_connectionString);
                con.Open();

                string insertQuery = @"
                    INSERT INTO Users (U_Name, U_email, U_Password)
                    OUTPUT INSERTED.U_ID
                    VALUES (@U_Name, @U_email, @U_password)";

                using SqlCommand insertCmd = new SqlCommand(insertQuery, con);
                insertCmd.Parameters.Add("@U_Name", SqlDbType.NVarChar, 100).Value = pendingName ?? "User";
                insertCmd.Parameters.Add("@U_email", SqlDbType.NVarChar, 150).Value = pendingEmail;
                insertCmd.Parameters.Add("@U_password", SqlDbType.NVarChar, 255).Value = pendingPassword ?? "";

                object? insertedId = insertCmd.ExecuteScalar();
                if (insertedId != null && insertedId != DBNull.Value)
                {
                    HttpContext.Session.SetInt32("UserId", Convert.ToInt32(insertedId));
                }

                HttpContext.Session.SetString("UserName", pendingName ?? "User");
                HttpContext.Session.SetString("UserEmail", pendingEmail);
                ClearPendingRegistrationSession();

                TempData["Message"] = "Email verified & account created successfully!";
            }
            catch (Exception ex)
            {
                TempData["Message"] = "Database Error: " + ex.Message;
            }

            return RedirectToAction(nameof(Index));
        }

        public IActionResult Logout()
        {
            HttpContext.Session.Clear();
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Book(
            string name,
            string phone,
            int age,
            string type,
            string doctor,
            string email,
            string purpose,
            DateOnly date,
            string? time,
            string? detail)
        {
            string? currentUserEmail = HttpContext.Session.GetString("UserEmail");
            string applicantEmail = !string.IsNullOrWhiteSpace(email)
                ? email.Trim()
                : (currentUserEmail ?? "");

            int? userId = HttpContext.Session.GetInt32("UserId");

            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(phone) || string.IsNullOrWhiteSpace(purpose))
            {
                TempData["Message"] = "Name, Phone, and Purpose are required!";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                long parsedPhone = long.TryParse(phone.Trim(), out long ph) ? ph : 0L;
                TimeOnly parsedTime = !string.IsNullOrWhiteSpace(time) && TimeOnly.TryParse(time.Trim(), out TimeOnly tm)
                    ? tm
                    : TimeOnly.MinValue;

                using SqlConnection con = new SqlConnection(_connectionString);
                con.Open();

                if (!userId.HasValue && !string.IsNullOrWhiteSpace(applicantEmail))
                {
                    using SqlCommand getUserCmd = new SqlCommand("SELECT TOP 1 U_ID FROM Users WHERE U_email = @U_email", con);
                    getUserCmd.Parameters.Add("@U_email", SqlDbType.NVarChar, 150).Value = applicantEmail;
                    object? foundId = getUserCmd.ExecuteScalar();
                    if (foundId != null && foundId != DBNull.Value)
                    {
                        userId = Convert.ToInt32(foundId);
                    }
                }

                if (!userId.HasValue)
                {
                    TempData["Message"] = "Session expired or user not found. Please log in again.";
                    return RedirectToAction(nameof(Index));
                }

                string query = @"
                    INSERT INTO APPLICANT
                        (U_ID, AP_NAME, AP_AGE, AP_PHONE, AP_PURPOSE, AP_DATE, AP_TIME, AP_DOC, AP_TYPE, U_email, AP_DETAIL)
                    VALUES
                        (@U_ID, @AP_NAME, @AP_AGE, @AP_PHONE, @AP_PURPOSE, @AP_DATE, @AP_TIME, @AP_DOC, @AP_TYPE, @U_email, @AP_DETAIL)";

                using SqlCommand cmd = new SqlCommand(query, con);
                cmd.Parameters.Add("@U_ID", SqlDbType.Int).Value = userId.Value;
                cmd.Parameters.Add("@AP_NAME", SqlDbType.NVarChar, 100).Value = name.Trim();
                cmd.Parameters.Add("@AP_AGE", SqlDbType.Int).Value = age;
                cmd.Parameters.Add("@AP_PHONE", SqlDbType.BigInt).Value = parsedPhone;
                cmd.Parameters.Add("@AP_PURPOSE", SqlDbType.NVarChar, 200).Value = purpose.Trim();
                cmd.Parameters.Add("@AP_DATE", SqlDbType.Date).Value = date.ToDateTime(TimeOnly.MinValue);
                cmd.Parameters.Add("@AP_TIME", SqlDbType.Time).Value = parsedTime.ToTimeSpan();
                cmd.Parameters.Add("@AP_DOC", SqlDbType.NVarChar, 100).Value = string.IsNullOrWhiteSpace(doctor) ? "" : doctor.Trim();
                cmd.Parameters.Add("@AP_TYPE", SqlDbType.NVarChar, 50).Value = string.IsNullOrWhiteSpace(type) ? "In-Person" : type.Trim();
                cmd.Parameters.Add("@U_email", SqlDbType.NVarChar, 150).Value = applicantEmail;
                cmd.Parameters.Add("@AP_DETAIL", SqlDbType.NVarChar, 500).Value = string.IsNullOrWhiteSpace(detail) ? "" : detail.Trim();

                cmd.ExecuteNonQuery();
                TempData["Message"] = "Appointment booked successfully!";
            }
            catch (Exception ex)
            {
                TempData["Message"] = "Database Error: " + ex.Message;
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Delete(string? doctorName, int? appointmentId)
        {
            if (string.IsNullOrWhiteSpace(doctorName) && (!appointmentId.HasValue || appointmentId.Value <= 0))
            {
                TempData["Message"] = "Please enter Doctor Name or Appointment ID.";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                using SqlConnection con = new SqlConnection(_connectionString);
                con.Open();

                string query;
                using SqlCommand cmd = new SqlCommand();
                cmd.Connection = con;

                if (appointmentId.HasValue && appointmentId.Value > 0)
                {
                    query = "DELETE FROM APPLICANT WHERE AP_ID = @AP_ID";
                    cmd.CommandText = query;
                    cmd.Parameters.Add("@AP_ID", SqlDbType.Int).Value = appointmentId.Value;
                }
                else
                {
                    query = "DELETE FROM APPLICANT WHERE AP_DOC = @AP_DOC";
                    cmd.CommandText = query;
                    cmd.Parameters.Add("@AP_DOC", SqlDbType.NVarChar, 100).Value = doctorName!.Trim();
                }

                int rows = cmd.ExecuteNonQuery();
                TempData["Message"] = rows > 0
                    ? "Appointment deleted successfully!"
                    : "No matching appointment found.";
            }
            catch (Exception ex)
            {
                TempData["Message"] = "Database Error: " + ex.Message;
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SendOtp(string? name, string? email, string? password)
        {
            string regName = !string.IsNullOrWhiteSpace(name)
                ? name.Trim()
                : (HttpContext.Session.GetString("PendingRegName") ?? "User");

            string regEmail = !string.IsNullOrWhiteSpace(email)
                ? email.Trim()
                : (HttpContext.Session.GetString("PendingRegEmail") ?? "");

            string regPassword = !string.IsNullOrWhiteSpace(password)
                ? password
                : (HttpContext.Session.GetString("PendingRegPassword") ?? "");

            if (string.IsNullOrWhiteSpace(regEmail))
            {
                TempData["Message"] = "Please enter your email address to receive OTP.";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                using SqlConnection con = new SqlConnection(_connectionString);
                con.Open();

                string checkQuery = "SELECT COUNT(1) FROM Users WHERE U_email = @U_email";
                using (SqlCommand checkCmd = new SqlCommand(checkQuery, con))
                {
                    checkCmd.Parameters.Add("@U_email", SqlDbType.NVarChar, 150).Value = regEmail;
                    int exists = Convert.ToInt32(checkCmd.ExecuteScalar());
                    if (exists > 0)
                    {
                        TempData["Message"] = "Email already registered. Please sign in.";
                        return RedirectToAction(nameof(Index));
                    }
                }

                string otp = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
                DateTime expiry = DateTime.UtcNow.AddMinutes(5);

                HttpContext.Session.SetString("PendingRegName", regName);
                HttpContext.Session.SetString("PendingRegEmail", regEmail);
                if (!string.IsNullOrWhiteSpace(regPassword))
                {
                    HttpContext.Session.SetString("PendingRegPassword", regPassword);
                }
                HttpContext.Session.SetString("OtpCode", otp);
                HttpContext.Session.SetString("OtpExpiry", expiry.ToString("O"));

                bool sent = TrySendOtpEmail(regEmail, regName, otp, out string smtpError);
                TempData["Message"] = sent
                    ? $"OTP sent to {regEmail}. Please verify within 5 minutes."
                    : $"Email failed: {smtpError} | Dev OTP: {otp}";
                TempData["ShowOtpModal"] = "true";
            }
            catch (Exception ex)
            {
                TempData["Message"] = "Database Error: " + ex.Message;
            }

            return RedirectToAction(nameof(Index));
        }

        private void ClearPendingRegistrationSession()
        {
            HttpContext.Session.Remove("PendingRegName");
            HttpContext.Session.Remove("PendingRegEmail");
            HttpContext.Session.Remove("PendingRegPassword");
            HttpContext.Session.Remove("OtpCode");
            HttpContext.Session.Remove("OtpExpiry");
        }

        private bool TrySendOtpEmail(string toEmail, string userName, string otp, out string errorReason)
        {
            errorReason = string.Empty;
            try
            {
                string? host = _configuration["SmtpSettings:Host"];
                int port = int.TryParse(_configuration["SmtpSettings:Port"], out int p) ? p : 587;
                bool enableSsl = bool.TryParse(_configuration["SmtpSettings:EnableSsl"], out bool ssl) ? ssl : true;
                string? senderEmail = _configuration["SmtpSettings:SenderEmail"];
                string senderName = _configuration["SmtpSettings:SenderName"] ?? "AMS";
                string? appPassword = _configuration["SmtpSettings:AppPassword"]?.Replace(" ", "");

                if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(senderEmail) || string.IsNullOrWhiteSpace(appPassword))
                {
                    errorReason = "SmtpSettings incomplete in appsettings.json.";
                    return false;
                }

                using var mail = new MailMessage
                {
                    From = new MailAddress(senderEmail, senderName),
                    Subject = "Your Registration OTP Code",
                    Body = $"Hello {userName},\n\nYour 6-digit OTP code is: {otp}\nThis code will expire in 5 minutes.",
                    IsBodyHtml = false
                };
                mail.To.Add(toEmail);

                using var smtp = new SmtpClient(host, port)
                {
                    Credentials = new NetworkCredential(senderEmail, appPassword),
                    EnableSsl = enableSsl,
                    Timeout = 15000
                };
                smtp.Send(mail);
                return true;
            }
            catch (Exception ex)
            {
                errorReason = ex.Message;
                return false;
            }
        }

        private List<Applicant> GetAllApplicants()
        {
            var list = new List<Applicant>();

            using SqlConnection con = new SqlConnection(_connectionString);
            con.Open();

            string query = "SELECT * FROM APPLICANT";
            using SqlCommand cmd = new SqlCommand(query, con);
            using SqlDataReader reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                list.Add(new Applicant
                {
                    AP_ID = reader["AP_ID"] != DBNull.Value ? Convert.ToInt32(reader["AP_ID"]) : 0,
                    AP_NAME = reader["AP_NAME"]?.ToString() ?? "",
                    AP_AGE = reader["AP_AGE"] != DBNull.Value ? Convert.ToInt32(reader["AP_AGE"]) : 0,
                    AP_PHONE = ParsePhoneLong(reader["AP_PHONE"]),
                    AP_PURPOSE = reader["AP_PURPOSE"]?.ToString() ?? "",
                    AP_DATE = ParseDateOnly(reader["AP_DATE"]),
                    AP_TIME = ParseTimeOnly(reader["AP_TIME"]),
                    AP_DOC = reader["AP_DOC"]?.ToString() ?? "",
                    AP_TYPE = reader["AP_TYPE"]?.ToString() ?? "",
                    U_email = reader["U_email"]?.ToString() ?? "",
                    AP_DETAIL = reader["AP_DETAIL"]?.ToString() ?? ""
                });
            }

            return list;
        }

        private static long ParsePhoneLong(object value)
        {
            if (value == null || value == DBNull.Value) return 0L;
            if (value is long l) return l;
            if (value is int i) return i;
            return long.TryParse(value.ToString(), out long parsed) ? parsed : 0L;
        }

        private static DateOnly ParseDateOnly(object value)
        {
            if (value == null || value == DBNull.Value) return DateOnly.MinValue;
            if (value is DateOnly d) return d;
            if (value is DateTime dt) return DateOnly.FromDateTime(dt);
            return DateOnly.TryParse(value.ToString(), out DateOnly parsed) ? parsed : DateOnly.MinValue;
        }

        private static TimeOnly ParseTimeOnly(object value)
        {
            if (value == null || value == DBNull.Value) return TimeOnly.MinValue;
            if (value is TimeOnly t) return t;
            if (value is DateTime dt) return TimeOnly.FromDateTime(dt);
            if (value is TimeSpan ts) return TimeOnly.FromTimeSpan(ts);
            return TimeOnly.TryParse(value.ToString(), out TimeOnly parsed) ? parsed : TimeOnly.MinValue;
        }
    }
}
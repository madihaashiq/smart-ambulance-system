using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using AmbulanceRush.Data;
using AmbulanceRush.Helpers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace AmbulanceRush.Controllers;

public class AccountController : Controller
{
    private const int OtpMinutes = 5;      // OTP validity: how long a code works
    private const int MaxTries = 5;         // wrong tries allowed before the code is cancelled
    private const int MaxLoginFails = 5;    // wrong passwords allowed before the account is locked
    private const int LockMinutes = 5;      // how long the account stays locked

    private readonly Db _db;
    private readonly ILogger<AccountController> _log;
    public AccountController(Db db, ILogger<AccountController> log) { _db = db; _log = log; }

    [HttpGet] public IActionResult Login() => View();
    [HttpGet] public IActionResult Register() { LoadHospitals(); return View(); }

    // hospitals for the "Hospital Staff" tab of the sign-up page
    private void LoadHospitals() =>
        ViewBag.Hospitals = _db.Query("SELECT HospitalId, Name FROM Hospitals ORDER BY Name",
            r => (Id: r.GetInt32(0), Name: r.GetString(1)));

    [HttpGet]
    public IActionResult VerifyOtp() =>
        TempData.Peek("UserId") == null ? RedirectToAction("Login") : View();

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(string Email, string Password, bool RememberMe, string? ReturnUrl)
    {
        var user = _db.Query(
            @"SELECT UserId, FullName, PasswordHash, Role, IsVerified,
                     CASE WHEN LockoutUntil > SYSDATETIME() THEN DATEDIFF(MINUTE, SYSDATETIME(), LockoutUntil) + 1 ELSE 0 END
              FROM Users WHERE Email = @email",
            r => new
            {
                Id = r.GetInt32(0),
                Name = r.GetString(1),
                Hash = r.GetString(2),
                Role = r.GetString(3),
                Verified = r.GetBoolean(4),
                LockMinutes = r.GetInt32(5)
            },
            new SqlParameter("@email", Email ?? "")).FirstOrDefault();

        // account is locked after too many wrong passwords
        if (user != null && user.LockMinutes > 0)
        {
            _log.LogWarning("Login blocked: user {UserId} is locked for {Minutes} more minute(s)", user.Id, user.LockMinutes);
            ViewBag.Error = $"Too many wrong passwords. Try again in {user.LockMinutes} minute(s).";
            return View();
        }

        if (user == null || !PasswordHelper.Verify(Password ?? "", user.Hash))
        {
            if (user != null)
            {
                // count the wrong password; at MaxLoginFails the account is locked for LockMinutes
                _db.Execute(
                    @"UPDATE Users
                      SET FailedLogins = CASE WHEN FailedLogins + 1 >= @max THEN 0 ELSE FailedLogins + 1 END,
                          LockoutUntil = CASE WHEN FailedLogins + 1 >= @max THEN DATEADD(MINUTE, @mins, SYSDATETIME()) ELSE LockoutUntil END
                      WHERE UserId = @id",
                    new SqlParameter("@max", MaxLoginFails), new SqlParameter("@mins", LockMinutes),
                    new SqlParameter("@id", user.Id));
                _log.LogWarning("Wrong password for user {UserId}", user.Id);
            }
            else
            {
                _log.LogWarning("Login with an email that has no account");
            }
            ViewBag.Error = "Wrong email or password.";
            return View();
        }

        // correct password: clear the failed-login counter
        _db.Execute("UPDATE Users SET FailedLogins = 0, LockoutUntil = NULL WHERE UserId = @id AND (FailedLogins > 0 OR LockoutUntil IS NOT NULL)",
            new SqlParameter("@id", user.Id));

        if (!user.Verified)
        {
            SendOtp(user.Id);
            return RedirectToAction("VerifyOtp");
        }

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.Name),
            new Claim(ClaimTypes.Role, user.Role)
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);

        await HttpContext.SignInAsync(new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = RememberMe });
        if (!string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl)) return LocalRedirect(ReturnUrl);
        // the User class (Patient / HospitalStaff / Admin) knows its own first page
        var home = AmbulanceRush.Models.User.HomeFor(user.Role);
        return RedirectToAction(home.Action, home.Controller);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Register(string FullName, string Email, string Phone, string Password, string ConfirmPassword, string? AccountType, int? HospitalId)
    {
        LoadHospitals();
        bool staff = AccountType == "Staff";
        if (staff && HospitalId == null)
        {
            ViewBag.Error = "Please choose your hospital.";
            return View();
        }
        if (string.IsNullOrWhiteSpace(FullName) || string.IsNullOrWhiteSpace(Email) ||
            Password == null || Password.Length < 8)
        {
            ViewBag.Error = "Fill all fields. Password needs at least 8 characters.";
            return View();
        }
        if (Password != ConfirmPassword)
        {
            ViewBag.Error = "Passwords do not match.";
            return View();
        }

        var exists = (int)_db.Scalar("SELECT COUNT(*) FROM Users WHERE Email = @email",
            new SqlParameter("@email", Email))!;
        if (exists > 0)
        {
            ViewBag.Error = "This email already has an account. Please login.";
            return View();
        }

        var userId = (int)_db.Scalar(
            @"INSERT INTO Users (FullName, Email, PasswordHash, Phone, Role)
              OUTPUT INSERTED.UserId
              VALUES (@name, @email, @hash, @phone, @role)",
            new SqlParameter("@name", FullName),
            new SqlParameter("@email", Email),
            new SqlParameter("@hash", PasswordHelper.Hash(Password)),
            new SqlParameter("@phone", (object?)Phone ?? DBNull.Value),
            new SqlParameter("@role", staff ? "HospitalStaff" : "Patient"))!;

        // Staff sign-up: link the new account to the chosen hospital
        if (staff)
            _db.Execute("INSERT INTO HospitalStaff (UserId, HospitalId) VALUES (@u, @h)",
                new SqlParameter("@u", userId), new SqlParameter("@h", HospitalId!.Value));

        _log.LogInformation("New {Role} account registered: user {UserId}", staff ? "HospitalStaff" : "Patient", userId);
        SendOtp(userId);
        return RedirectToAction("VerifyOtp");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult VerifyOtp(string Code)
    {
        if (TempData.Peek("UserId") is not int userId) return RedirectToAction("Login");

        // correct code, not used, not expired and not locked by too many wrong tries
        var rows = _db.Execute(
            @"UPDATE OtpCodes SET IsUsed = 1
              WHERE UserId = @id AND Code = @code AND IsUsed = 0 AND ExpiresAt > SYSDATETIME() AND Attempts < @max",
            new SqlParameter("@id", userId),
            new SqlParameter("@code", HashOtp(userId, Code ?? "")),
            new SqlParameter("@max", MaxTries));

        if (rows == 0)
        {
            // count the wrong try; at MaxTries the code is cancelled
            _db.Execute("UPDATE OtpCodes SET Attempts = Attempts + 1 WHERE UserId = @id AND IsUsed = 0",
                new SqlParameter("@id", userId));
            _db.Execute("UPDATE OtpCodes SET IsUsed = 1 WHERE UserId = @id AND IsUsed = 0 AND Attempts >= @max",
                new SqlParameter("@id", userId), new SqlParameter("@max", MaxTries));

            var used = _db.Scalar("SELECT ISNULL(MAX(Attempts), 0) FROM OtpCodes WHERE UserId = @id AND IsUsed = 0",
                new SqlParameter("@id", userId));
            var left = MaxTries - Convert.ToInt32(used);
            ViewBag.Error = (used == null || left >= MaxTries)
                ? "Too many wrong tries, or the code expired. Login again to get a new code."
                : $"Wrong code. {left} tries left.";
            _log.LogWarning("Wrong OTP for user {UserId}", userId);
            return View();
        }

        _db.Execute("UPDATE Users SET IsVerified = 1 WHERE UserId = @id", new SqlParameter("@id", userId));
        TempData.Clear();
        return RedirectToAction("Login");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync();
        return RedirectToAction("Login");
    }

    public IActionResult AccessDenied() => Content("Access denied: you do not have permission to open this page.");

    // The database keeps only a HASH of the code (SHA-256 of "userId:code"), never the code itself.
    private static string HashOtp(int userId, string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{userId}:{code}")));

    // 6-digit code; it expires after OtpMinutes minutes
    private void SendOtp(int userId)
    {
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

        _db.Execute("UPDATE OtpCodes SET IsUsed = 1 WHERE UserId = @id", new SqlParameter("@id", userId));
        _db.Execute(
            "INSERT INTO OtpCodes (UserId, Code, ExpiresAt) VALUES (@id, @code, DATEADD(MINUTE, @mins, SYSDATETIME()))",
            new SqlParameter("@id", userId),
            new SqlParameter("@code", HashOtp(userId, code)),   // store the hash, not the code
            new SqlParameter("@mins", OtpMinutes));

        TempData["UserId"] = userId;
        var email = (string)_db.Scalar("SELECT Email FROM Users WHERE UserId = @id",
            new SqlParameter("@id", userId))!;
        var sent = EmailSender.SendOtp(
            HttpContext.RequestServices.GetRequiredService<IConfiguration>(), email, code);
        if (!sent) _log.LogError("OTP email could not be sent to user {UserId}", userId);
        TempData["DemoOtp"] = sent ? null : code;   // email fail ho to screen par
    }

    [HttpGet] public IActionResult ForgotPassword() => View();

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult ForgotPassword(string Email)
    {
        TempData.Clear();
        var userId = _db.Scalar("SELECT UserId FROM Users WHERE Email = @email",
            new SqlParameter("@email", Email ?? ""));
        if (userId != null) SendOtp((int)userId);
        return RedirectToAction("ResetPassword");
    }

    [HttpGet] public IActionResult ResetPassword() => View();

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult ResetPassword(string Code, string Password, string ConfirmPassword)
    {
        if (Password == null || Password.Length < 8 || Password != ConfirmPassword)
        {
            ViewBag.Error = "Passwords must match and have at least 8 characters.";
            return View();
        }

        var code = (Code ?? "").Trim();          // spaces from copy-paste are removed
        if (TempData.Peek("UserId") is not int userId)
        {
            ViewBag.Error = "Session expired. Please click Forgot password again to get a new code.";
            return View();
        }

        var rows = _db.Execute(
            @"UPDATE OtpCodes SET IsUsed = 1
              WHERE UserId = @id AND Code = @code AND IsUsed = 0 AND ExpiresAt > SYSDATETIME() AND Attempts < @max",
            new SqlParameter("@id", userId),
            new SqlParameter("@code", HashOtp(userId, code)),
            new SqlParameter("@max", MaxTries));

        if (rows != 1)
        {
            // count the wrong try; at MaxTries the code is cancelled
            _db.Execute("UPDATE OtpCodes SET Attempts = Attempts + 1 WHERE UserId = @id AND IsUsed = 0",
                new SqlParameter("@id", userId));
            _db.Execute("UPDATE OtpCodes SET IsUsed = 1 WHERE UserId = @id AND IsUsed = 0 AND Attempts >= @max",
                new SqlParameter("@id", userId), new SqlParameter("@max", MaxTries));
            ViewBag.Error = "Wrong or expired code. Check the newest email, or click Forgot password again.";
            return View();
        }

        _db.Execute("UPDATE Users SET PasswordHash = @hash, IsVerified = 1 WHERE UserId = @id",
            new SqlParameter("@hash", PasswordHelper.Hash(Password)),
            new SqlParameter("@id", userId));

        TempData.Clear();
        return RedirectToAction("Login");
    }
}
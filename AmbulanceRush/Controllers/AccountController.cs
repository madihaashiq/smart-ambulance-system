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

    private readonly Db _db;
    public AccountController(Db db) => _db = db;

    [HttpGet] public IActionResult Login() => View();
    [HttpGet] public IActionResult Register() => View();

    [HttpGet]
    public IActionResult VerifyOtp() =>
        TempData.Peek("UserId") == null ? RedirectToAction("Login") : View();

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(string Email, string Password, bool RememberMe, string? ReturnUrl)
    {
        var user = _db.Query(
            "SELECT UserId, FullName, PasswordHash, Role, IsVerified FROM Users WHERE Email = @email",
            r => new
            {
                Id = r.GetInt32(0),
                Name = r.GetString(1),
                Hash = r.GetString(2),
                Role = r.GetString(3),
                Verified = r.GetBoolean(4)
            },
            new SqlParameter("@email", Email ?? "")).FirstOrDefault();

        if (user == null || !PasswordHelper.Verify(Password ?? "", user.Hash))
        {
            ViewBag.Error = "Wrong email or password.";
            return View();
        }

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
        if (user.Role == "HospitalStaff" || user.Role == "Admin") return RedirectToAction("Index", "StaffRequests");
        return RedirectToAction("Emergency", "Home");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Register(string FullName, string Email, string Phone, string Password, string ConfirmPassword)
    {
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
              VALUES (@name, @email, @hash, @phone, 'Patient')",
            new SqlParameter("@name", FullName),
            new SqlParameter("@email", Email),
            new SqlParameter("@hash", PasswordHelper.Hash(Password)),
            new SqlParameter("@phone", (object?)Phone ?? DBNull.Value))!;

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

        var rows = 0;
        if (TempData.Peek("UserId") is int userId)
        {
            rows = _db.Execute(
                @"UPDATE OtpCodes SET IsUsed = 1
                  WHERE UserId = @id AND Code = @code AND IsUsed = 0 AND ExpiresAt > SYSDATETIME()",
                new SqlParameter("@id", userId), new SqlParameter("@code", HashOtp(userId, Code ?? "")));

            if (rows == 1)
            {
                _db.Execute("UPDATE Users SET PasswordHash = @hash, IsVerified = 1 WHERE UserId = @id",
                    new SqlParameter("@hash", PasswordHelper.Hash(Password)),
                    new SqlParameter("@id", userId));
            }
            else
            {
                // one wrong try cancels the code, so nobody can keep guessing
                _db.Execute("UPDATE OtpCodes SET IsUsed = 1 WHERE UserId = @id", new SqlParameter("@id", userId));
            }
        }

        if (rows != 1)
        {
            ViewBag.Error = "Wrong or expired code. Please request a new one.";
            return View();
        }

        TempData.Clear();
        return RedirectToAction("Login");
    }
}
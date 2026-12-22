using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using HemInventory.Common;
using HemInventory.Data;
using HemInventory.Models.Auth;
using HemInventory.Services.Auth;
using HemInventory.Services.Security;

namespace HemInventory.Controllers
{
    [AllowAnonymous]
    public class AccountController : Controller
    {
        private readonly AppDbContext _db;
        private readonly CaptchaService _captcha;
        private readonly IMemoryCache _cache;

        public AccountController(AppDbContext db, CaptchaService captcha, IMemoryCache cache)
        {
            _db = db;
            _captcha = captcha;
            _cache = cache;
        }

        public class LoginModel
        {
            public string? Login { get; set; }
            public string? Password { get; set; }
            public string? CaptchaToken { get; set; }
            public string? CaptchaCode { get; set; }
            public string? ReturnUrl { get; set; }
        }

        [HttpGet]
        public async Task<IActionResult> Login(string? returnUrl)
        {
            if (User.Identity?.IsAuthenticated == true) return Redirect(SafeReturn(returnUrl));
            if (!await _db.Users.AnyAsync()) return RedirectToAction(nameof(Setup));
            return View(new LoginModel { ReturnUrl = returnUrl });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginModel m)
        {
            string login = (m.Login ?? "").Trim();
            if (login.Length == 0 || string.IsNullOrEmpty(m.Password))
                return LoginError(m, "Please enter your email / mobile and password.");

            string key = "login-fail:" + login.ToLowerInvariant();
            if (_cache.TryGetValue(key, out int fails) && fails >= 5)
                return LoginError(m, "Too many wrong tries. Please wait 15 minutes and try again.");

            if (_captcha.Enabled && !_captcha.Verify(m.CaptchaToken, m.CaptchaCode, out var why))
                return LoginError(m, why);

            string lower = login.ToLowerInvariant();
            string? mobile = InputRules.NormalizeMobile(login);
            var user = await _db.Users.Include(u => u.Role)
                .FirstOrDefaultAsync(u => u.Email == lower || (mobile != null && u.Mobile == mobile));

            if (user == null || !Passwords.Verify(user, m.Password!, out bool rehash))
            {
                _cache.Set(key, fails + 1, TimeSpan.FromMinutes(15));
                return LoginError(m, "Wrong email / mobile or password.");
            }
            if (!user.IsActive) return LoginError(m, "Your account is turned off. Please contact the admin.");
            if (user.Role == null || !user.Role.IsActive) return LoginError(m, "Your role is turned off. Please contact the admin.");

            _cache.Remove(key);
            if (rehash) user.PasswordHash = Passwords.Hash(user, m.Password!);
            user.LastLoginAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            await SignInAsync(HttpContext, user);
            return Redirect(SafeReturn(m.ReturnUrl));
        }

        private IActionResult LoginError(LoginModel m, string message)
        {
            ViewData["Error"] = message;
            m.Password = null;
            m.CaptchaCode = null;
            return View("Login", m);
        }

        private string SafeReturn(string? url) =>
            !string.IsNullOrEmpty(url) && Url.IsLocalUrl(url) && !url.StartsWith("/Account", StringComparison.OrdinalIgnoreCase) ? url : "/";

        public static async Task SignInAsync(HttpContext http, AppUser user)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new(ClaimTypes.Name, user.FullName),
                new(ClaimTypes.Email, user.Email),
                new(ClaimTypes.Role, user.Role?.Name ?? ""),
                new(Me.RoleIdClaim, user.RoleId.ToString()),
                new(Me.AdminClaim, user.Role?.IsAdmin == true ? "true" : "false"),
                new(Me.StampClaim, user.SecurityStamp),
            };
            var id = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(id),
                new AuthenticationProperties { IsPersistent = false });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction(nameof(Login));
        }

        // ---------------------------------------------------------------
        // First admin (only while there is no user at all)
        // ---------------------------------------------------------------
        public class SetupModel
        {
            public string? FullName { get; set; }
            public string? Email { get; set; }
            public string? Mobile { get; set; }
            public string? Password { get; set; }
            public string? ConfirmPassword { get; set; }
        }

        [HttpGet]
        public async Task<IActionResult> Setup()
        {
            if (await _db.Users.AnyAsync()) return RedirectToAction(nameof(Login));
            return View(new SetupModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Setup(SetupModel m)
        {
            if (await _db.Users.AnyAsync()) return RedirectToAction(nameof(Login));

            string name = (m.FullName ?? "").Trim();
            string email = (m.Email ?? "").Trim().ToLowerInvariant();
            string? mobile = string.IsNullOrWhiteSpace(m.Mobile) ? null : InputRules.NormalizeMobile(m.Mobile);
            string error =
                !InputRules.IsPersonName(name) ? "Please enter a valid name (letters only)." :
                !InputRules.IsEmail(email) ? "Please enter a valid email." :
                !string.IsNullOrWhiteSpace(m.Mobile) && mobile == null ? "Please enter a valid 10 digit mobile number." :
                Passwords.Check(m.Password) is { Length: > 0 } p ? p :
                m.Password != m.ConfirmPassword ? "The two passwords are not the same." : "";
            if (error.Length > 0)
            {
                ViewData["Error"] = error;
                m.Password = m.ConfirmPassword = null;
                return View(m);
            }

            var role = await _db.Roles.FirstAsync(r => r.IsAdmin);
            var user = new AppUser { FullName = name, Email = email, Mobile = mobile, RoleId = role.Id, CreatedBy = "setup" };
            user.PasswordHash = Passwords.Hash(user, m.Password!);
            _db.Users.Add(user);
            await _db.SaveChangesAsync();
            user.Role = role;
            await SignInAsync(HttpContext, user);
            return Redirect("/");
        }

        [HttpGet]
        public IActionResult Denied() => View("~/Views/Shared/NoAccess.cshtml");
    }
}

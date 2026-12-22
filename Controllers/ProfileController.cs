using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using HemInventory.Common;
using HemInventory.Data;
using HemInventory.Services.Auth;

namespace HemInventory.Controllers
{
    /// <summary>Every user's own profile: details, photo and password.</summary>
    [Authorize]
    public class ProfileController : Controller
    {
        private readonly AppDbContext _db;
        private readonly IWebHostEnvironment _env;

        public ProfileController(AppDbContext db, IWebHostEnvironment env)
        {
            _db = db;
            _env = env;
        }

        public async Task<IActionResult> Index()
        {
            var user = await _db.Users.Include(u => u.Role).AsNoTracking().FirstOrDefaultAsync(u => u.Id == User.Id());
            if (user == null) return RedirectToAction("Login", "Account");
            return View(user);
        }

        public class ProfileModel
        {
            public string? FullName { get; set; }
            public string? Mobile { get; set; }
            public string? Gender { get; set; }
            public string? Designation { get; set; }
            public string? Address { get; set; }
            public string? City { get; set; }
            public string? State { get; set; }
            public string? Pincode { get; set; }
            public IFormFile? Photo { get; set; }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(ProfileModel m)
        {
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == User.Id());
            if (user == null) return RedirectToAction("Login", "Account");

            string name = (m.FullName ?? "").Trim();
            string? mobile = string.IsNullOrWhiteSpace(m.Mobile) ? null : InputRules.NormalizeMobile(m.Mobile);
            string error =
                !InputRules.IsPersonName(name) ? "Please enter a valid name (letters only)." :
                !string.IsNullOrWhiteSpace(m.Mobile) && mobile == null ? "Please enter a valid 10 digit mobile number." :
                !string.IsNullOrWhiteSpace(m.Pincode) && !InputRules.IsPincode(m.Pincode.Trim()) ? "PIN code must be 6 digits." :
                !string.IsNullOrWhiteSpace(m.City) && !InputRules.IsPlace(m.City.Trim()) ? "Please enter a valid city." :
                !string.IsNullOrWhiteSpace(m.State) && !InputRules.IsPlace(m.State.Trim()) ? "Please enter a valid state." :
                !InputRules.IsSafeText(m.Address) || !InputRules.IsSafeText(m.Designation, 100) ? "Please remove < and > from the text." : "";
            if (error.Length == 0 && mobile != null && await _db.Users.AnyAsync(u => u.Id != user.Id && u.Mobile == mobile))
                error = "This mobile number is already used by another user.";

            string? photo = null;
            if (error.Length == 0 && m.Photo != null && m.Photo.Length > 0)
            {
                (photo, error) = await SavePhotoAsync(m.Photo);
            }
            if (error.Length > 0)
            {
                TempData["Error"] = error;
                return RedirectToAction(nameof(Index));
            }

            user.FullName = name;
            user.Mobile = mobile;
            user.Gender = Clean(m.Gender, 20);
            user.Designation = Clean(m.Designation, 100);
            user.Address = Clean(m.Address, 300);
            user.City = Clean(m.City, 80);
            user.State = Clean(m.State, 80);
            user.Pincode = Clean(m.Pincode, 6);
            if (photo != null) user.PhotoUrl = photo;
            user.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            // the name in the header comes from the login cookie
            await _db.Entry(user).Reference(u => u.Role).LoadAsync();
            await AccountController.SignInAsync(HttpContext, user);
            TempData["Ok"] = "Profile saved.";
            return RedirectToAction(nameof(Index));
        }

        public class PasswordModel
        {
            public string? CurrentPassword { get; set; }
            public string? NewPassword { get; set; }
            public string? ConfirmPassword { get; set; }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Password(PasswordModel m)
        {
            var user = await _db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == User.Id());
            if (user == null) return RedirectToAction("Login", "Account");

            string error =
                !Passwords.Verify(user, m.CurrentPassword ?? "", out _) ? "The current password is wrong." :
                Passwords.Check(m.NewPassword) is { Length: > 0 } p ? p :
                m.NewPassword != m.ConfirmPassword ? "The two new passwords are not the same." : "";
            if (error.Length > 0)
            {
                TempData["Error"] = error;
                return RedirectToAction(nameof(Index));
            }

            user.PasswordHash = Passwords.Hash(user, m.NewPassword!);
            user.SecurityStamp = Guid.NewGuid().ToString("N");   // other logins of this user end
            user.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
            await AccountController.SignInAsync(HttpContext, user);
            TempData["Ok"] = "Password changed.";
            return RedirectToAction(nameof(Index));
        }

        private static string? Clean(string? v, int max)
        {
            var s = (v ?? "").Trim();
            return s.Length == 0 ? null : s.Length > max ? s[..max] : s;
        }

        private async Task<(string? Url, string Error)> SavePhotoAsync(IFormFile file)
        {
            string ext = System.IO.Path.GetExtension(file.FileName ?? "").ToLowerInvariant();
            if (ext is not (".jpg" or ".jpeg" or ".png" or ".webp")) return (null, "The photo must be a JPG, PNG or WEBP image.");
            if (file.Length > 5 * 1024 * 1024) return (null, "The photo must be 5 MB or smaller.");

            var head = new byte[12];
            await using (var s = file.OpenReadStream()) { _ = await s.ReadAsync(head); }
            bool real = ext switch
            {
                ".png" => head[0] == 0x89 && head[1] == 0x50,
                ".webp" => head[0] == 0x52 && head[1] == 0x49 && head[8] == 0x57,
                _ => head[0] == 0xFF && head[1] == 0xD8
            };
            if (!real) return (null, "The photo does not look like a real image.");

            string dir = System.IO.Path.Combine(_env.WebRootPath, "uploads", "profiles");
            Directory.CreateDirectory(dir);
            string name = Guid.NewGuid().ToString("N") + ext;
            await using (var fs = new FileStream(System.IO.Path.Combine(dir, name), FileMode.CreateNew))
                await file.CopyToAsync(fs);
            return ("/uploads/profiles/" + name, "");
        }
    }
}

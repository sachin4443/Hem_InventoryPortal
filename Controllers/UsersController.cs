using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using HemInventory.Common;
using HemInventory.Data;
using HemInventory.Filters;
using HemInventory.Models.Auth;
using HemInventory.Services.Auth;

namespace HemInventory.Controllers
{
    /// <summary>Admin adds users, gives them a role, turns them on / off and resets passwords.</summary>
    [Right("users")]
    public class UsersController : Controller
    {
        private readonly AppDbContext _db;
        private readonly Microsoft.Extensions.Caching.Memory.IMemoryCache _cache;
        public UsersController(AppDbContext db, Microsoft.Extensions.Caching.Memory.IMemoryCache cache)
        {
            _db = db;
            _cache = cache;
        }

        public async Task<IActionResult> Index(string? q, int? roleId, string? status)
        {
            var query = _db.Users.Include(u => u.Role).AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(q))
            {
                var s = q.Trim().ToLower();
                query = query.Where(u => u.FullName.ToLower().Contains(s) || u.Email.Contains(s) || (u.Mobile != null && u.Mobile.Contains(s)));
            }
            if (roleId > 0) query = query.Where(u => u.RoleId == roleId);
            if (status == "active") query = query.Where(u => u.IsActive);
            if (status == "off") query = query.Where(u => !u.IsActive);

            ViewData["Roles"] = await _db.Roles.AsNoTracking().OrderBy(r => r.Name).ToListAsync();
            ViewData["Q"] = q; ViewData["RoleId"] = roleId; ViewData["Status"] = status;
            ViewData["Rights"] = (await HttpContext.RequestServices.GetRequiredService<RightsService>().ForAsync(User))["users"];
            return View(await query.OrderBy(u => u.FullName).ToListAsync());
        }

        public class UserModel
        {
            public int Id { get; set; }
            public string? FullName { get; set; }
            public string? Email { get; set; }
            public string? Mobile { get; set; }
            public string? Designation { get; set; }
            public int RoleId { get; set; }
            public bool IsActive { get; set; } = true;
            public string? Password { get; set; }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(UserModel m)
        {
            var rights = await HttpContext.RequestServices.GetRequiredService<RightsService>().ForAsync(User);
            bool isNew = m.Id <= 0;
            if (!rights["users"].Allows(isNew ? RightAction.Add : RightAction.Edit))
                return Back("You do not have the " + (isNew ? "add" : "edit") + " right for users.");

            string name = (m.FullName ?? "").Trim();
            string email = (m.Email ?? "").Trim().ToLowerInvariant();
            string? mobile = string.IsNullOrWhiteSpace(m.Mobile) ? null : InputRules.NormalizeMobile(m.Mobile);
            var role = await _db.Roles.FirstOrDefaultAsync(r => r.Id == m.RoleId);

            string error =
                !InputRules.IsPersonName(name) ? "Please enter a valid name (letters only)." :
                !InputRules.IsEmail(email) ? "Please enter a valid email." :
                !string.IsNullOrWhiteSpace(m.Mobile) && mobile == null ? "Please enter a valid 10 digit mobile number." :
                role == null ? "Please choose a role." :
                !InputRules.IsSafeText(m.Designation, 100) ? "Please remove < and > from the designation." :
                (isNew || !string.IsNullOrEmpty(m.Password)) && Passwords.Check(m.Password) is { Length: > 0 } p ? p : "";
            if (error.Length == 0 && await _db.Users.AnyAsync(u => u.Id != m.Id && u.Email == email))
                error = "This email is already used by another user.";
            if (error.Length == 0 && mobile != null && await _db.Users.AnyAsync(u => u.Id != m.Id && u.Mobile == mobile))
                error = "This mobile number is already used by another user.";
            if (error.Length > 0) return Back(error);

            AppUser user;
            if (isNew)
            {
                user = new AppUser { CreatedBy = User.Email() };
                _db.Users.Add(user);
            }
            else
            {
                var found = await _db.Users.FirstOrDefaultAsync(u => u.Id == m.Id);
                if (found == null) return Back("User not found.");
                user = found;
                if (user.Id == User.Id() && (!m.IsActive || user.RoleId != m.RoleId))
                    return Back("You cannot turn off or change the role of your own account.");
                if (!m.IsActive || user.RoleId != m.RoleId || !string.IsNullOrEmpty(m.Password))
                    user.SecurityStamp = Guid.NewGuid().ToString("N");   // the user logs in again
                user.UpdatedAt = DateTime.UtcNow;
            }

            user.FullName = name;
            user.Email = email;
            user.Mobile = mobile;
            user.Designation = string.IsNullOrWhiteSpace(m.Designation) ? null : m.Designation.Trim();
            user.RoleId = role!.Id;
            user.IsActive = m.IsActive;
            if (!string.IsNullOrEmpty(m.Password)) user.PasswordHash = Passwords.Hash(user, m.Password);

            if (!user.IsActive && role.IsAdmin && !await OtherActiveAdminAsync(user.Id))
                return Back("At least one active admin is needed.");

            await _db.SaveChangesAsync();
            _cache.Remove("stamp:" + user.Id);   // the change counts at once
            TempData["Ok"] = isNew ? $"User {name} added." : $"User {name} saved.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Right("users", RightAction.Edit)]
        public async Task<IActionResult> Toggle(int id)
        {
            var user = await _db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == id);
            if (user == null) return Back("User not found.");
            if (user.Id == User.Id()) return Back("You cannot turn off your own account.");
            if (user.IsActive && user.Role?.IsAdmin == true && !await OtherActiveAdminAsync(user.Id))
                return Back("At least one active admin is needed.");
            user.IsActive = !user.IsActive;
            user.SecurityStamp = Guid.NewGuid().ToString("N");
            user.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
            _cache.Remove("stamp:" + user.Id);
            TempData["Ok"] = user.IsActive ? $"{user.FullName} turned on." : $"{user.FullName} turned off.";
            return RedirectToAction(nameof(Index));
        }

        private Task<bool> OtherActiveAdminAsync(int exceptId) =>
            _db.Users.AnyAsync(u => u.Id != exceptId && u.IsActive && u.Role!.IsAdmin);

        private IActionResult Back(string error)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Index));
        }
    }
}

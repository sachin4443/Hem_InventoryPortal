using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using HemInventory.Common;
using HemInventory.Data;
using HemInventory.Filters;
using HemInventory.Models.Auth;
using HemInventory.Services.Auth;

namespace HemInventory.Controllers
{
    /// <summary>Roles and the rights of each role on every menu.</summary>
    [Right("roles")]
    public class RolesController : Controller
    {
        private readonly AppDbContext _db;
        private readonly Microsoft.Extensions.Caching.Memory.IMemoryCache _cache;
        public RolesController(AppDbContext db, Microsoft.Extensions.Caching.Memory.IMemoryCache cache)
        {
            _db = db;
            _cache = cache;
        }

        public async Task<IActionResult> Index()
        {
            var roles = await _db.Roles.AsNoTracking().OrderByDescending(r => r.IsAdmin).ThenBy(r => r.Name).ToListAsync();
            ViewData["Counts"] = await _db.Users.GroupBy(u => u.RoleId).Select(g => new { g.Key, n = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.n);
            ViewData["Rights"] = (await HttpContext.RequestServices.GetRequiredService<RightsService>().ForAsync(User))["roles"];
            return View(roles);
        }

        public class RoleModel
        {
            public int Id { get; set; }
            public string? Name { get; set; }
            public string? Description { get; set; }
            public bool IsActive { get; set; } = true;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(RoleModel m)
        {
            var rights = await HttpContext.RequestServices.GetRequiredService<RightsService>().ForAsync(User);
            bool isNew = m.Id <= 0;
            if (!rights["roles"].Allows(isNew ? RightAction.Add : RightAction.Edit))
                return Back("You do not have the " + (isNew ? "add" : "edit") + " right for roles.");

            string name = (m.Name ?? "").Trim();
            if (!InputRules.IsOrgName(name, 60) || name.Length < 2)
                return Back("Please enter a role name (letters, numbers and spaces).");
            if (!InputRules.IsSafeText(m.Description, 250)) return Back("Please remove < and > from the description.");
            if (await _db.Roles.AnyAsync(r => r.Id != m.Id && r.Name.ToLower() == name.ToLower()))
                return Back("A role with this name already exists.");

            AppRole role;
            if (isNew)
            {
                role = new AppRole();
                _db.Roles.Add(role);
            }
            else
            {
                var found = await _db.Roles.FirstOrDefaultAsync(r => r.Id == m.Id);
                if (found == null) return Back("Role not found.");
                role = found;
                if (role.IsAdmin && !m.IsActive) return Back("The Admin role cannot be turned off.");
            }
            role.Name = name;
            role.Description = string.IsNullOrWhiteSpace(m.Description) ? null : m.Description.Trim();
            role.IsActive = m.IsActive;
            await _db.SaveChangesAsync();
            RightsService.Clear();
            if (!isNew)
                foreach (var uid in await _db.Users.Where(u => u.RoleId == role.Id).Select(u => u.Id).ToListAsync())
                    _cache.Remove("stamp:" + uid);   // a role turned off counts at once
            TempData["Ok"] = isNew ? $"Role {name} added. Now give it rights." : $"Role {name} saved.";
            return isNew ? RedirectToAction(nameof(Rights), new { id = role.Id }) : RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Right("roles", RightAction.Delete)]
        public async Task<IActionResult> Delete(int id)
        {
            var role = await _db.Roles.FirstOrDefaultAsync(r => r.Id == id);
            if (role == null) return Back("Role not found.");
            if (role.IsAdmin) return Back("The Admin role cannot be deleted.");
            if (await _db.Users.AnyAsync(u => u.RoleId == id)) return Back("Users still have this role. Give them another role first.");
            _db.Roles.Remove(role);
            await _db.SaveChangesAsync();
            RightsService.Clear();
            TempData["Ok"] = $"Role {role.Name} deleted.";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Rights(int id)
        {
            var role = await _db.Roles.Include(r => r.Rights).AsNoTracking().FirstOrDefaultAsync(r => r.Id == id);
            if (role == null) return Back("Role not found.");
            ViewData["Menus"] = await _db.Menus.AsNoTracking().Where(m => m.IsActive).OrderBy(m => m.SortOrder).ToListAsync();
            ViewData["CanEdit"] = (await HttpContext.RequestServices.GetRequiredService<RightsService>().ForAsync(User))["roles"].Allows(RightAction.Edit);
            return View(role);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Right("roles", RightAction.Edit)]
        public async Task<IActionResult> Rights(int id, IFormCollection form)
        {
            var role = await _db.Roles.Include(r => r.Rights).FirstOrDefaultAsync(r => r.Id == id);
            if (role == null) return Back("Role not found.");
            if (role.IsAdmin) return Back("The Admin role always has every right.");

            var menus = await _db.Menus.Where(m => m.IsActive).ToListAsync();
            foreach (var menu in menus)
            {
                bool Has(string what) => form.ContainsKey($"r_{menu.Id}_{what}");
                var r = role.Rights.FirstOrDefault(x => x.MenuId == menu.Id);
                bool any = Has("view") || Has("add") || Has("edit") || Has("delete") || Has("export") || Has("print");
                if (!any) { if (r != null) _db.RoleRights.Remove(r); continue; }
                if (r == null) { r = new AppRoleRight { RoleId = role.Id, MenuId = menu.Id }; _db.RoleRights.Add(r); }
                r.CanView = Has("view") || any;     // any right needs View
                r.CanAdd = Has("add");
                r.CanEdit = Has("edit");
                r.CanDelete = Has("delete");
                r.CanExport = Has("export");
                r.CanPrint = Has("print");
            }
            await _db.SaveChangesAsync();
            RightsService.Clear();
            TempData["Ok"] = $"Rights of {role.Name} saved.";
            return RedirectToAction(nameof(Rights), new { id });
        }

        private IActionResult Back(string error)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Index));
        }
    }
}

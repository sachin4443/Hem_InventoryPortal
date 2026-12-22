using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using HemInventory.Data;

namespace HemInventory.Services.Auth
{
    public enum RightAction { View, Add, Edit, Delete, Export, Print }

    /// <summary>What one role may do on one menu.</summary>
    public class MenuRight
    {
        public bool View { get; set; }
        public bool Add { get; set; }
        public bool Edit { get; set; }
        public bool Delete { get; set; }
        public bool Export { get; set; }
        public bool Print { get; set; }

        public static MenuRight All => new() { View = true, Add = true, Edit = true, Delete = true, Export = true, Print = true };

        public bool Allows(RightAction a) => View && a switch
        {
            RightAction.View => true,
            RightAction.Add => Add,
            RightAction.Edit => Edit,
            RightAction.Delete => Delete,
            RightAction.Export => Export,
            RightAction.Print => Print,
            _ => false
        };
    }

    /// <summary>Claims of the logged-in user.</summary>
    public static class Me
    {
        public const string RoleIdClaim = "portal:role_id";
        public const string AdminClaim = "portal:is_admin";
        public const string StampClaim = "portal:stamp";

        public static int Id(this ClaimsPrincipal u) => int.TryParse(u.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
        public static int RoleId(this ClaimsPrincipal u) => int.TryParse(u.FindFirstValue(RoleIdClaim), out var id) ? id : 0;
        public static bool IsAdmin(this ClaimsPrincipal u) => u.FindFirstValue(AdminClaim) == "true";
        public static string DisplayName(this ClaimsPrincipal u) => u.FindFirstValue(ClaimTypes.Name) ?? u.FindFirstValue(ClaimTypes.Email) ?? "";
        public static string? Email(this ClaimsPrincipal u) => u.FindFirstValue(ClaimTypes.Email);
    }

    /// <summary>Rights of a role on every menu (cached for a minute; cleared when rights are saved).</summary>
    public class RightsService
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly IMemoryCache _cache;
        private static int _version;

        public RightsService(IServiceScopeFactory scopes, IMemoryCache cache)
        {
            _scopes = scopes;
            _cache = cache;
        }

        public static void Clear() => Interlocked.Increment(ref _version);

        /// <summary>menu key → right, for the logged-in user.</summary>
        public async Task<Dictionary<string, MenuRight>> ForAsync(ClaimsPrincipal user)
        {
            if (user.Identity?.IsAuthenticated != true) return new(StringComparer.OrdinalIgnoreCase);
            var all = await MenusAsync();
            if (user.IsAdmin()) return all.ToDictionary(m => m.Key, _ => MenuRight.All, StringComparer.OrdinalIgnoreCase);

            int roleId = user.RoleId();
            var rights = await _cache.GetOrCreateAsync($"rights:{_version}:{roleId}", async e =>
            {
                e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
                using var scope = _scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                return await db.RoleRights.AsNoTracking()
                    .Where(r => r.RoleId == roleId && r.Menu!.IsActive)
                    .Select(r => new { r.Menu!.Key, r.CanView, r.CanAdd, r.CanEdit, r.CanDelete, r.CanExport, r.CanPrint })
                    .ToListAsync();
            }) ?? new();

            var map = all.ToDictionary(m => m.Key, _ => new MenuRight(), StringComparer.OrdinalIgnoreCase);
            foreach (var r in rights)
                if (map.ContainsKey(r.Key))
                    map[r.Key] = new MenuRight { View = r.CanView, Add = r.CanAdd, Edit = r.CanEdit, Delete = r.CanDelete, Export = r.CanExport, Print = r.CanPrint };
            return map;
        }

        public async Task<bool> CanAsync(ClaimsPrincipal user, string menuKey, RightAction action)
        {
            var map = await ForAsync(user);
            return map.TryGetValue(menuKey, out var r) && r.Allows(action);
        }

        public record MenuItem(string Key, string Title, string? Url, string? Icon, string? Group, int SortOrder);

        public async Task<List<MenuItem>> MenusAsync()
        {
            return await _cache.GetOrCreateAsync($"menus:{_version}", async e =>
            {
                e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
                using var scope = _scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                return await db.Menus.AsNoTracking().Where(m => m.IsActive).OrderBy(m => m.SortOrder)
                    .Select(m => new MenuItem(m.Key, m.Title, m.Url, m.Icon, m.Group, m.SortOrder)).ToListAsync();
            }) ?? new();
        }

        /// <summary>Side menu of the logged-in user: menus with the View right, in order.</summary>
        public async Task<List<MenuItem>> SideMenuAsync(ClaimsPrincipal user)
        {
            var map = await ForAsync(user);
            return (await MenusAsync()).Where(m => !string.IsNullOrEmpty(m.Url) && map.TryGetValue(m.Key, out var r) && r.View).ToList();
        }
    }
}

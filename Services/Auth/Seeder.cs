using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using HemInventory.Data;
using HemInventory.Models.Auth;

namespace HemInventory.Services.Auth
{
    public record MenuSeed(string Key, string Title, string Url, string Icon, string Group, int SortOrder);

    /// <summary>
    /// On start: applies the database migrations (creates the database the first time),
    /// adds the menus of this portal, the Admin role and – when Seed:AdminEmail and
    /// Seed:AdminPassword are set – the first admin. Without those settings the first admin
    /// is made on the /Account/Setup page, which works only while there is no user.
    /// </summary>
    public static class Seeder
    {
        public static IEnumerable<MenuSeed> ShellMenus => new[]
        {
            new MenuSeed("users", "Users", "/Users", "bi-people", "Administration", 900),
            new MenuSeed("roles", "Roles & Rights", "/Roles", "bi-shield-lock", "Administration", 910),
        };

        public static async Task RunAsync(IServiceProvider services)
        {
            using var scope = services.CreateScope();
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<AppDbContext>();
            var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Seeder");
            var config = sp.GetRequiredService<IConfiguration>();

            await db.Database.MigrateAsync();

            // menus (added or updated by key; a menu turned off by hand stays off)
            var seeds = ModuleInfo.Menus.Concat(ShellMenus).ToList();
            var menus = await db.Menus.ToListAsync();
            foreach (var s in seeds)
            {
                var m = menus.FirstOrDefault(x => x.Key == s.Key);
                if (m == null) db.Menus.Add(new AppMenu { Key = s.Key, Title = s.Title, Url = s.Url, Icon = s.Icon, Group = s.Group, SortOrder = s.SortOrder });
                else { m.Title = s.Title; m.Url = s.Url; m.Icon = s.Icon; m.Group = s.Group; m.SortOrder = s.SortOrder; }
            }
            await db.SaveChangesAsync();

            var admin = await db.Roles.FirstOrDefaultAsync(r => r.IsAdmin);
            if (admin == null)
            {
                admin = new AppRole { Name = "Admin", Description = "Full rights on everything", IsAdmin = true };
                db.Roles.Add(admin);
                await db.SaveChangesAsync();
            }

            if (!await db.Users.AnyAsync())
            {
                string? email = config["Seed:AdminEmail"]?.Trim().ToLowerInvariant();
                string? password = config["Seed:AdminPassword"];
                if (!string.IsNullOrEmpty(email) && !string.IsNullOrEmpty(password))
                {
                    var u = new AppUser { FullName = config["Seed:AdminName"] ?? "Admin", Email = email, RoleId = admin.Id, CreatedBy = "setup" };
                    u.PasswordHash = new PasswordHasher<AppUser>().HashPassword(u, password);
                    db.Users.Add(u);
                    await db.SaveChangesAsync();
                    log.LogInformation("First admin {Email} created from settings.", email);
                }
                else
                {
                    log.LogWarning("No user yet. Open /Account/Setup to create the first admin.");
                }
            }
        }
    }

    public static class Passwords
    {
        private static readonly PasswordHasher<AppUser> Hasher = new();

        public static string Hash(AppUser u, string password) => Hasher.HashPassword(u, password);

        public static bool Verify(AppUser u, string password, out bool rehash)
        {
            rehash = false;
            if (string.IsNullOrEmpty(u.PasswordHash)) return false;
            var r = Hasher.VerifyHashedPassword(u, u.PasswordHash, password);
            rehash = r == PasswordVerificationResult.SuccessRehashNeeded;
            return r != PasswordVerificationResult.Failed;
        }

        /// <summary>'' when fine, otherwise the reason.</summary>
        public static string Check(string? password)
        {
            if (string.IsNullOrEmpty(password) || password.Length < 8) return "The password must have at least 8 characters.";
            if (password.Length > 100) return "The password is too long.";
            if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit)) return "The password must have letters and numbers.";
            return "";
        }
    }
}

using HemInventory.Services.Auth;

namespace HemInventory.Services.Inventory
{
    /// <summary>The rights one user has on one inventory page (from Roles &amp; Rights).</summary>
    public class InvRight
    {
        public bool View { get; set; }
        public bool Add { get; set; }
        public bool Edit { get; set; }
        public bool Delete { get; set; }
        public bool Export { get; set; }
        public bool Print { get; set; }

        public static InvRight All => new() { View = true, Add = true, Edit = true, Delete = true, Export = true, Print = true };
    }

    public enum InvAction { View, Add, Edit, Delete, Export, Print }

    /// <summary>
    /// Who is using the inventory pages and what they may do there: the rights of the user's role
    /// on each inventory menu (Roles &amp; Rights page). The Admin role may do everything.
    /// </summary>
    public class InventoryAccess
    {
        /// <summary>Page key → menu key in Roles &amp; Rights.</summary>
        public static readonly IReadOnlyList<string> Pages = new[]
        {
            "dashboard", "items", "purchases", "inward", "issue", "returns", "pending", "damage",
            "assets", "transfers", "adjustments", "lowstock", "reports", "masters"
        };

        public static string MenuKey(string page) => "inv-" + page.ToLowerInvariant();

        private readonly RightsService _rights;
        public InventoryAccess(RightsService rights) => _rights = rights;

        public static bool IsAdmin(HttpContext http) => http.User.Identity?.IsAuthenticated == true;

        public static string UserName(HttpContext http)
        {
            var name = http.User.DisplayName();
            return string.IsNullOrWhiteSpace(name) ? "User " + http.User.Id() : name.Trim();
        }

        /// <summary>Rights on every inventory page for the logged-in user (empty when not logged in).</summary>
        public async Task<Dictionary<string, InvRight>> RightsAsync(HttpContext http)
        {
            var result = Pages.ToDictionary(k => k, _ => new InvRight(), StringComparer.OrdinalIgnoreCase);
            if (!IsAdmin(http)) return result;
            var map = await _rights.ForAsync(http.User);
            foreach (var page in Pages)
                if (map.TryGetValue(MenuKey(page), out var r) && r.View)
                    result[page] = new InvRight { View = r.View, Add = r.Add, Edit = r.Edit, Delete = r.Delete, Export = r.Export, Print = r.Print };
            return result;
        }

        public async Task<bool> CanAsync(HttpContext http, string page, InvAction action)
        {
            var all = await RightsAsync(http);
            if (!all.TryGetValue(page, out var r)) return false;
            return action switch
            {
                InvAction.View => r.View,
                InvAction.Add => r.View && r.Add,
                InvAction.Edit => r.View && r.Edit,
                InvAction.Delete => r.View && r.Delete,
                InvAction.Export => r.View && r.Export,
                InvAction.Print => r.View && r.Print,
                _ => false
            };
        }
    }

    /// <summary>A mistake in what the user entered; the message is shown to them as it is.</summary>
    public class InvError : Exception
    {
        public InvError(string message) : base(message) { }
    }

    /// <summary>Saves bills and photos under wwwroot/uploads/inventory/…</summary>
    public class InventoryFiles
    {
        private static readonly Dictionary<string, byte[][]> Magic = new()
        {
            [".jpg"] = new[] { new byte[] { 0xFF, 0xD8, 0xFF } },
            [".jpeg"] = new[] { new byte[] { 0xFF, 0xD8, 0xFF } },
            [".png"] = new[] { new byte[] { 0x89, 0x50, 0x4E, 0x47 } },
            [".webp"] = new[] { new byte[] { 0x52, 0x49, 0x46, 0x46 } },
            [".pdf"] = new[] { new byte[] { 0x25, 0x50, 0x44, 0x46 } },
        };

        private readonly IWebHostEnvironment _env;
        public InventoryFiles(IWebHostEnvironment env) { _env = env; }

        /// <summary>Saves the file and returns its web address, or null when no file was sent.</summary>
        public async Task<string?> SaveAsync(IFormFile? file, string folder, bool allowPdf)
        {
            if (file == null || file.Length == 0) return null;
            string ext = Path.GetExtension(file.FileName ?? "").ToLowerInvariant();
            bool allowed = ext is ".jpg" or ".jpeg" or ".png" or ".webp" || (allowPdf && ext == ".pdf");
            if (!allowed) throw new InvError(allowPdf ? "Please upload a PDF, JPG or PNG file." : "Please upload a JPG or PNG photo.");
            if (file.Length > 10 * 1024 * 1024) throw new InvError("File is too large (10 MB at most).");

            var head = new byte[8];
            await using (var s = file.OpenReadStream())
            {
                int n = await s.ReadAsync(head.AsMemory(0, head.Length));
                if (n < 4 || !Magic[ext].Any(m => head.Take(m.Length).SequenceEqual(m)))
                    throw new InvError("The file does not look like a real " + ext.TrimStart('.').ToUpperInvariant() + " file.");
            }

            string month = DateTime.UtcNow.AddMinutes(330).ToString("yyyyMM");
            string dir = Path.Combine(_env.WebRootPath, "uploads", "inventory", folder, month);
            Directory.CreateDirectory(dir);
            string name = Guid.NewGuid().ToString("N") + ext;
            await using (var fs = new FileStream(Path.Combine(dir, name), FileMode.CreateNew))
                await file.CopyToAsync(fs);
            return $"/uploads/inventory/{folder}/{month}/{name}";
        }
    }
}

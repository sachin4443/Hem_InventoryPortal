using HemInventory.Controllers;
using HemInventory.Services.Auth;
using HemInventory.Services.Inventory;

namespace HemInventory
{
    /// <summary>What makes this portal the Inventory portal: name, colours, menus, services.</summary>
    public static class ModuleInfo
    {
        public const string AppName = "HEM Inventory";
        public const string AppTagline = "Stock, issues & assets";
        public const string AppIcon = "bi-box-seam";
        public const string BrandColor = "#4b2c73";
        public const string BrandSoft = "#efe8f8";
        public const string CookieName = "hem_inventory_auth";
        public const string HomeUrl = "/Inventory/Dashboard";

        /// <summary>One menu per inventory page (rights are given per page).</summary>
        public static IEnumerable<MenuSeed> Menus =>
            InventoryController.PageList.Select((p, i) =>
                new MenuSeed(InventoryAccess.MenuKey(p.Key), MenuTitle(p), "/Inventory/" + p.View, p.Icon, "Inventory", 10 + i * 10));

        private static string MenuTitle(InventoryController.PageInfo p) => p.Key switch
        {
            "dashboard" => "Dashboard",
            "items" => "Items",
            "purchases" => "Purchases",
            "inward" => "Stock Inward",
            "issue" => "Issue / Outward",
            "returns" => "Returns",
            "pending" => "Pending Items",
            "damage" => "Damaged / Lost",
            "assets" => "Assets",
            "transfers" => "Transfers",
            "adjustments" => "Adjustments",
            "lowstock" => "Low Stock",
            "reports" => "Reports",
            "masters" => "Vendors & Locations",
            _ => p.Title
        };

        public static void AddServices(IServiceCollection services)
        {
            services.AddSingleton<InventoryService>();
            services.AddSingleton<InventoryReports>();
            services.AddSingleton<InventoryAccess>();
            services.AddSingleton<InventoryFiles>();
        }
    }
}

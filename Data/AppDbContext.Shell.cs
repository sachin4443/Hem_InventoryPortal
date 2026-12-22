using Microsoft.EntityFrameworkCore;
using HemInventory.Models.Auth;

namespace HemInventory.Data
{
    public partial class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        public DbSet<AppUser> Users => Set<AppUser>();
        public DbSet<AppRole> Roles => Set<AppRole>();
        public DbSet<AppMenu> Menus => Set<AppMenu>();
        public DbSet<AppRoleRight> RoleRights => Set<AppRoleRight>();

        protected override void OnModelCreating(ModelBuilder b)
        {
            b.Entity<AppUser>().HasIndex(u => u.Email).IsUnique();
            b.Entity<AppUser>().HasOne(u => u.Role).WithMany().HasForeignKey(u => u.RoleId).OnDelete(DeleteBehavior.Restrict);
            b.Entity<AppRole>().HasIndex(r => r.Name).IsUnique();
            b.Entity<AppMenu>().HasIndex(m => m.Key).IsUnique();
            b.Entity<AppRoleRight>().HasIndex(r => new { r.RoleId, r.MenuId }).IsUnique();
            b.Entity<AppRoleRight>().HasOne<AppRole>().WithMany(r => r.Rights).HasForeignKey(r => r.RoleId).OnDelete(DeleteBehavior.Cascade);
            b.Entity<AppRoleRight>().HasOne(r => r.Menu).WithMany().HasForeignKey(r => r.MenuId).OnDelete(DeleteBehavior.Cascade);
            ModuleModel(b);
        }

        /// <summary>Tables of the module (Congratulations / Inventory).</summary>
        partial void ModuleModel(ModelBuilder b);
    }
}

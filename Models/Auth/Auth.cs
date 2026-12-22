using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HemInventory.Models.Auth
{
    /// <summary>A person who can log in to this portal.</summary>
    [Table("app_users")]
    public class AppUser
    {
        [Key, Column("id")] public int Id { get; set; }
        [Column("full_name"), MaxLength(120)] public string FullName { get; set; } = "";
        [Column("email"), MaxLength(150)] public string Email { get; set; } = "";
        [Column("mobile"), MaxLength(15)] public string? Mobile { get; set; }
        [Column("password_hash")] public string PasswordHash { get; set; } = "";
        [Column("role_id")] public int RoleId { get; set; }
        [Column("is_active")] public bool IsActive { get; set; } = true;
        [Column("gender"), MaxLength(20)] public string? Gender { get; set; }
        [Column("designation"), MaxLength(100)] public string? Designation { get; set; }
        [Column("address"), MaxLength(300)] public string? Address { get; set; }
        [Column("city"), MaxLength(80)] public string? City { get; set; }
        [Column("state"), MaxLength(80)] public string? State { get; set; }
        [Column("pincode"), MaxLength(6)] public string? Pincode { get; set; }
        [Column("photo_url"), MaxLength(300)] public string? PhotoUrl { get; set; }
        /// <summary>Changes on password change / deactivation; old logins stop working.</summary>
        [Column("security_stamp"), MaxLength(40)] public string SecurityStamp { get; set; } = Guid.NewGuid().ToString("N");
        [Column("created_at")] public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        [Column("created_by"), MaxLength(150)] public string? CreatedBy { get; set; }
        [Column("updated_at")] public DateTime? UpdatedAt { get; set; }
        [Column("last_login_at")] public DateTime? LastLoginAt { get; set; }

        public AppRole? Role { get; set; }
    }

    /// <summary>A role. Rights on each menu are kept in <see cref="AppRoleRight"/>.</summary>
    [Table("app_roles")]
    public class AppRole
    {
        [Key, Column("id")] public int Id { get; set; }
        [Column("name"), MaxLength(60)] public string Name { get; set; } = "";
        [Column("description"), MaxLength(250)] public string? Description { get; set; }
        /// <summary>Full rights on everything; cannot be deleted (the Admin role).</summary>
        [Column("is_admin")] public bool IsAdmin { get; set; }
        [Column("is_active")] public bool IsActive { get; set; } = true;
        [Column("created_at")] public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public List<AppRoleRight> Rights { get; set; } = new();
    }

    /// <summary>A page in the side menu. Seeded by the app; rights are given per menu.</summary>
    [Table("app_menus")]
    public class AppMenu
    {
        [Key, Column("id")] public int Id { get; set; }
        [Column("menu_key"), MaxLength(60)] public string Key { get; set; } = "";
        [Column("title"), MaxLength(80)] public string Title { get; set; } = "";
        [Column("url"), MaxLength(200)] public string? Url { get; set; }
        [Column("icon"), MaxLength(60)] public string? Icon { get; set; }
        [Column("group_name"), MaxLength(60)] public string? Group { get; set; }
        [Column("sort_order")] public int SortOrder { get; set; }
        [Column("is_active")] public bool IsActive { get; set; } = true;
    }

    [Table("app_role_rights")]
    public class AppRoleRight
    {
        [Key, Column("id")] public int Id { get; set; }
        [Column("role_id")] public int RoleId { get; set; }
        [Column("menu_id")] public int MenuId { get; set; }
        [Column("can_view")] public bool CanView { get; set; }
        [Column("can_add")] public bool CanAdd { get; set; }
        [Column("can_edit")] public bool CanEdit { get; set; }
        [Column("can_delete")] public bool CanDelete { get; set; }
        [Column("can_export")] public bool CanExport { get; set; }
        [Column("can_print")] public bool CanPrint { get; set; }

        public AppMenu? Menu { get; set; }
    }
}

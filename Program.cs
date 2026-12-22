using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using HemInventory;
using HemInventory.Data;
using HemInventory.Services.Auth;
using HemInventory.Services.Security;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddMemoryCache();
builder.Services.AddHttpClient();
builder.Services.AddSingleton<CaptchaService>();
builder.Services.AddSingleton<RightsService>();
ModuleInfo.AddServices(builder.Services);

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = ModuleInfo.CookieName;
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.LoginPath = "/Account/Login";
        o.AccessDeniedPath = "/Account/Denied";
        o.ExpireTimeSpan = TimeSpan.FromHours(10);
        o.SlidingExpiration = true;
        o.Events.OnRedirectToLogin = ctx =>
        {
            if (ctx.Request.Path.StartsWithSegments("/api")) { ctx.Response.StatusCode = 401; return Task.CompletedTask; }
            ctx.Response.Redirect(ctx.RedirectUri);
            return Task.CompletedTask;
        };
        // A user turned off, given another role or with a new password must log in again.
        o.Events.OnValidatePrincipal = async ctx =>
        {
            var user = ctx.Principal;
            if (user == null) return;
            var cache = ctx.HttpContext.RequestServices.GetRequiredService<IMemoryCache>();
            int id = user.Id();
            string? stamp = user.FindFirst(Me.StampClaim)?.Value;
            var key = "stamp:" + id;
            if (!cache.TryGetValue<(bool active, string stamp)>(key, out var now))
            {
                var db = ctx.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                var row = await db.Users.AsNoTracking().Where(u => u.Id == id)
                    .Select(u => new { u.IsActive, RoleOn = u.Role!.IsActive, u.SecurityStamp }).FirstOrDefaultAsync();
                now = (row != null && row.IsActive && row.RoleOn, row?.SecurityStamp ?? "");
                cache.Set(key, now, TimeSpan.FromSeconds(30));
            }
            if (!now.active || now.stamp != stamp)
            {
                ctx.RejectPrincipal();
                await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        };
    });
builder.Services.AddAuthorization();

builder.Services.AddControllersWithViews();

var app = builder.Build();

// Creates the database and its tables the first time, then applies new migrations.
await Seeder.RunAsync(app.Services);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.Use(async (ctx, next) =>
{
    ctx.Response.Headers.XContentTypeOptions = "nosniff";
    ctx.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
    ctx.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    await next();
});

app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();

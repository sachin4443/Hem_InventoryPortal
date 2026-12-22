using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using HemInventory.Services.Auth;

namespace HemInventory.Filters
{
    /// <summary>
    /// Needs the given right on the given menu (Roles → Rights). Without an action the HTTP method decides:
    /// GET = View, POST/PUT = Add or Edit, DELETE = Delete. API calls (under /api) get a JSON error;
    /// pages go to the login page or the "no access" page.
    /// A state-changing API call must also carry the X-Requested-With header (a cross-site form cannot send it).
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
    public class RightAttribute : Attribute, IAsyncActionFilter, IOrderedFilter
    {
        public string Menu { get; }
        public RightAction? Action { get; }
        public int Order => 0;

        public RightAttribute(string menu) { Menu = menu; }
        public RightAttribute(string menu, RightAction action) { Menu = menu; Action = action; }

        public async Task OnActionExecutionAsync(ActionExecutingContext ctx, ActionExecutionDelegate next)
        {
            // a method-level attribute wins over the class-level one
            var mine = ctx.ActionDescriptor.FilterDescriptors.Select(f => f.Filter).OfType<RightAttribute>().LastOrDefault();
            if (mine != null && !ReferenceEquals(mine, this)) { await next(); return; }

            var http = ctx.HttpContext;
            bool api = http.Request.Path.StartsWithSegments("/api");
            var user = http.User;

            if (user.Identity?.IsAuthenticated != true)
            {
                ctx.Result = api
                    ? new JsonResult(new { success = false, message = "Your session has expired. Please log in again." }) { StatusCode = 401 }
                    : new RedirectToActionResult("Login", "Account", new { returnUrl = http.Request.Path + http.Request.QueryString });
                return;
            }

            string method = http.Request.Method;
            if (api && !HttpMethods.IsGet(method) && !http.Request.Headers.ContainsKey("X-Requested-With"))
            {
                ctx.Result = new JsonResult(new { success = false, message = "Invalid request." }) { StatusCode = 400 };
                return;
            }

            var rights = http.RequestServices.GetRequiredService<RightsService>();
            var map = await rights.ForAsync(user);
            map.TryGetValue(Menu, out var r);
            r ??= new MenuRight();

            bool ok = Action != null ? r.Allows(Action.Value)
                : HttpMethods.IsGet(method) || HttpMethods.IsHead(method) ? r.View
                : HttpMethods.IsDelete(method) ? r.Allows(RightAction.Delete)
                : r.Allows(RightAction.Add) || r.Allows(RightAction.Edit);

            if (!ok)
            {
                string what = (Action ?? (HttpMethods.IsGet(method) ? RightAction.View : HttpMethods.IsDelete(method) ? RightAction.Delete : RightAction.Edit)).ToString().ToLowerInvariant();
                ctx.Result = api
                    ? new JsonResult(new { success = false, message = $"You do not have the {what} right for this page. Ask the admin to give it in Roles → Rights." }) { StatusCode = 403 }
                    : new ViewResult { ViewName = "~/Views/Shared/NoAccess.cshtml" };
                return;
            }
            await next();
        }
    }
}

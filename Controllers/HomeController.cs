using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HemInventory.Services.Auth;

namespace HemInventory.Controllers
{
    public class HomeController : Controller
    {
        /// <summary>Opens the first page the user may see.</summary>
        [Authorize]
        [HttpGet("/")]
        public async Task<IActionResult> Index([FromServices] RightsService rights)
        {
            var menu = await rights.SideMenuAsync(User);
            var first = menu.FirstOrDefault(m => m.Url == ModuleInfo.HomeUrl) ?? menu.FirstOrDefault();
            return first != null ? Redirect(first.Url!) : RedirectToAction(nameof(Profile));
        }

        [Authorize]
        [HttpGet("/Home/Profile")]
        public IActionResult Profile() => RedirectToAction("Index", "Profile");

        [AllowAnonymous]
        [HttpGet("/Home/Error")]
        public IActionResult Error() => View();
    }
}

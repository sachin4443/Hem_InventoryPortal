using Microsoft.AspNetCore.Mvc;
using HemInventory.Services.Security;

namespace HemInventory.Controllers
{
    /// <summary>New picture code for the login form.</summary>
    [Route("api/captcha")]
    [ApiController]
    public class CaptchaApiController : ControllerBase
    {
        private readonly CaptchaService _captcha;
        public CaptchaApiController(CaptchaService captcha) => _captcha = captcha;

        [HttpGet]
        public IActionResult Get()
        {
            Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
            Response.Headers.Pragma = "no-cache";
            if (!_captcha.Enabled) return Ok(new { success = true, enabled = false });
            var (token, image) = _captcha.Create();
            return Ok(new { success = true, enabled = true, token, image });
        }
    }
}

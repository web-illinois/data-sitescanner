using IllinoisSiteScannerWeb.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;

namespace WebsiteArchive.Controllers {
    [ApiController]
    [Route("api/[controller]")]
    public class ScannerController : ControllerBase {
        [AllowAnonymous]
        [DisableCors]
        public async Task<IActionResult> Index(string url) {
            var result = await WebsiteManager.Load(url);
            return new JsonResult(result);
        }
    }
}


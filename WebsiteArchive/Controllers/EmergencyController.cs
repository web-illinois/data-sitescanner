using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using WebsiteArchive.Data.Emergency;

namespace WebsiteArchive.Controllers {
    [ApiController]
    [DisableCors]
    [Route("api/[controller]")]
    public class EmergencyController(EmergencyContainer container) : ControllerBase {
        [HttpGet]
        [AllowAnonymous]
        [DisableCors]
        public IActionResult Get() {
            var alert = container.Get();
            return string.IsNullOrWhiteSpace(alert.Title) && string.IsNullOrWhiteSpace(alert.Description)
                ? new JsonResult("")
                : new JsonResult(alert);
        }

        [HttpGet("full")]
        [AllowAnonymous]
        [DisableCors]
        public IActionResult Time() => new JsonResult(container.Get());


        [HttpGet("test")]
        [AllowAnonymous]
        [DisableCors]
        public IActionResult Test() =>
            new JsonResult("");

        [HttpGet("example")]
        [AllowAnonymous]
        [DisableCors]
        public IActionResult Example() =>
            new JsonResult(new Alert {
                Title = "Illini-Alert. TEST ALERT. Do not cross Wright Street at Daniel or Chalmers during the dinosaur stampede.",
                Description = "Illini-Alert. TEST ALERT.  Do not cross Wright Street at Daniel or Chalmers while dinosaurs attack. Pedestrians may cross Wright Street at Green, John or Armory. Want more ways to be notified by Illini - Alert? Follow us on Twitter at http://twitter.com/illinialert and facebook at http://www.facebook.com/illinialert."
            });

    }
}


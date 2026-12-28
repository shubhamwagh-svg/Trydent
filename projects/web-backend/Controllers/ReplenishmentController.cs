using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using SlitsWebApi.Models;
using System.Threading.Tasks;

namespace SlitsWebApi.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class ReplenishmentController : ControllerBase
    {
        private readonly SlitsDbContext _db;

        public ReplenishmentController(SlitsDbContext db)
        {
            _db = db;
        }

        [HttpGet]
        public async Task<IActionResult> GetAlerts()
        {
            var alerts = await _db.ReplenishmentAlerts.ToListAsync();
            return Ok(alerts);
        }

        [HttpPost("{id}/resolve")]
        public async Task<IActionResult> ResolveAlert(int id)
        {
            var alert = await _db.ReplenishmentAlerts.FindAsync(id);
            if (alert == null) return NotFound(new { Message = "Alert not found" });

            alert.IsResolved = true;
            await _db.SaveChangesAsync();

            return Ok(new { Message = "Alert marked as resolved", Alert = alert });
        }
    }
}

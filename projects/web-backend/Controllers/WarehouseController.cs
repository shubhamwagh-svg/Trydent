using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using SlitsWebApi.Models;
using SlitsWebApi.Helpers;
using System;
using System.Threading.Tasks;

namespace SlitsWebApi.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class WarehouseController : ControllerBase
    {
        private readonly SlitsDbContext _db;

        public WarehouseController(SlitsDbContext db)
        {
            _db = db;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var locations = await _db.WarehouseLocations.ToListAsync();
            return Ok(locations);
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(int id)
        {
            var location = await _db.WarehouseLocations.FindAsync(id);
            if (location == null) return NotFound(new { Message = "Location not found" });
            return Ok(location);
        }

        [HttpPost]
        public async Task<IActionResult> Save([FromBody] WarehouseLocation location)
        {
            if (location == null || string.IsNullOrEmpty(location.LocationCode) || string.IsNullOrEmpty(location.RfidEpc))
                return BadRequest(new { Message = "LocationCode and RfidEpc are required" });

            var exists = await _db.WarehouseLocations.AnyAsync(l => l.LocationCode == location.LocationCode || l.RfidEpc == location.RfidEpc);
            if (exists)
                return BadRequest(new { Message = "Location Code or RFID EPC already registered to another location" });

            location.CreatedAt = DateTime.UtcNow;
            _db.WarehouseLocations.Add(location);

            // Register RFID tag in RfidTags registry
            var rfidTag = await _db.RfidTags.FindAsync(location.RfidEpc);
            if (rfidTag == null)
            {
                _db.RfidTags.Add(new RfidTag
                {
                    Epc = location.RfidEpc,
                    TagType = "ShelfLocation",
                    Status = "Assigned",
                    ActivationDate = DateTime.UtcNow,
                    Remarks = $"Assigned to location {location.LocationCode}"
                });
            }
            else
            {
                rfidTag.Status = "Assigned";
                rfidTag.TagType = "ShelfLocation";
            }

            await _db.SaveChangesAsync();

            string email = User.Identity?.Name ?? "Anonymous";
            await AuditHelper.LogAsync(_db, email, "Save", "WarehouseLocations", "", $"Created location {location.LocationCode}", "Warehouse Setup Screen");

            return Ok(new { Message = "Location created successfully", Location = location });
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(int id, [FromBody] WarehouseLocation updated)
        {
            var location = await _db.WarehouseLocations.FindAsync(id);
            if (location == null) return NotFound(new { Message = "Location not found" });

            string oldVal = $"Code: {location.LocationCode}, Epc: {location.RfidEpc}";

            location.LocationCode = updated.LocationCode;
            location.Warehouse = updated.Warehouse;
            location.Aisle = updated.Aisle;
            location.Row = updated.Row;
            location.Shelf = updated.Shelf;
            location.Compartment = updated.Compartment;
            location.RfidEpc = updated.RfidEpc;

            await _db.SaveChangesAsync();

            string email = User.Identity?.Name ?? "Anonymous";
            await AuditHelper.LogAsync(_db, email, "Update", "WarehouseLocations", oldVal, $"Code: {location.LocationCode}, Epc: {location.RfidEpc}", "Warehouse Setup Screen");

            return Ok(new { Message = "Location updated successfully", Location = location });
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            var location = await _db.WarehouseLocations.FindAsync(id);
            if (location == null) return NotFound(new { Message = "Location not found" });

            _db.WarehouseLocations.Remove(location);
            await _db.SaveChangesAsync();

            string email = User.Identity?.Name ?? "Anonymous";
            await AuditHelper.LogAsync(_db, email, "Delete", "WarehouseLocations", $"LocationId: {id}", "", "Warehouse Setup Screen");

            return Ok(new { Message = "Location deleted successfully" });
        }

        [HttpGet("validate/{codeOrEpc}")]
        public async Task<IActionResult> ValidateLocation(string codeOrEpc)
        {
            if (string.IsNullOrEmpty(codeOrEpc))
                return BadRequest(new { Message = "Code or EPC is required" });

            var location = await _db.WarehouseLocations
                .FirstOrDefaultAsync(l => l.RfidEpc == codeOrEpc || l.LocationCode == codeOrEpc);

            if (location == null)
            {
                return NotFound(new { Message = "Location not found" });
            }

            return Ok(new { 
                LocationCode = location.LocationCode, 
                RfidEpc = location.RfidEpc 
            });
        }
    }
}

using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SlitsWebApi.Models;
using SlitsWebApi.Helpers;
using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;

namespace SlitsWebApi.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class RfidMasterController : ControllerBase
    {
        private readonly SlitsDbContext _db;

        public RfidMasterController(SlitsDbContext db)
        {
            _db = db;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var tags = await _db.RfidTags.ToListAsync();
            return Ok(tags);
        }

        [HttpGet("{epc}")]
        public async Task<IActionResult> GetByEpc(string epc)
        {
            var tag = await _db.RfidTags.FindAsync(epc);
            if (tag == null) return NotFound(new { Message = "RFID tag not found" });
            return Ok(tag);
        }

        [HttpPost]
        public async Task<IActionResult> Save([FromBody] RfidTag tag)
        {
            if (tag == null || string.IsNullOrEmpty(tag.Epc))
                return BadRequest(new { Message = "Invalid tag payload" });

            var exists = await _db.RfidTags.AnyAsync(t => t.Epc == tag.Epc);
            if (exists)
                return BadRequest(new { Message = "RFID Tag EPC already registered" });

            tag.CreatedAt = DateTime.UtcNow;
            _db.RfidTags.Add(tag);
            await _db.SaveChangesAsync();

            string email = User.Identity?.Name ?? "Anonymous";
            await AuditHelper.LogAsync(_db, email, "Save", "RfidTags", "", $"Registered tag {tag.Epc} of type {tag.TagType}", "RFID Registration Screen");

            return Ok(new { Message = "RFID tag saved successfully", Tag = tag });
        }

        [HttpPut("{epc}")]
        public async Task<IActionResult> Update(string epc, [FromBody] RfidTag updated)
        {
            var tag = await _db.RfidTags.FindAsync(epc);
            if (tag == null) return NotFound(new { Message = "RFID tag not found" });

            string oldVal = $"Status: {tag.Status}, Remarks: {tag.Remarks}";
            
            tag.TagType = updated.TagType;
            tag.Manufacturer = updated.Manufacturer;
            tag.Vendor = updated.Vendor;
            tag.MemoryBank = updated.MemoryBank;
            tag.Status = updated.Status;
            tag.Remarks = updated.Remarks;

            await _db.SaveChangesAsync();

            string email = User.Identity?.Name ?? "Anonymous";
            await AuditHelper.LogAsync(_db, email, "Update", "RfidTags", oldVal, $"Status: {tag.Status}, Remarks: {tag.Remarks}", "RFID Registration Screen");

            return Ok(new { Message = "RFID tag updated successfully", Tag = tag });
        }

        [HttpDelete("{epc}")]
        public async Task<IActionResult> Deactivate(string epc)
        {
            var tag = await _db.RfidTags.FindAsync(epc);
            if (tag == null) return NotFound(new { Message = "RFID tag not found" });

            string oldStatus = tag.Status;
            tag.Status = "Retired";
            await _db.SaveChangesAsync();

            string email = User.Identity?.Name ?? "Anonymous";
            await AuditHelper.LogAsync(_db, email, "Deactivate", "RfidTags", $"Status: {oldStatus}", "Status: Retired", "RFID Registration Screen");

            return Ok(new { Message = "RFID tag retired successfully", Tag = tag });
        }
    }
}

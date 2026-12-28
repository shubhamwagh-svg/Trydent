using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;
using SlitsWebApi.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SlitsWebApi.Controllers
{
    [ApiController]
    [Route("api/fixed-reader")]
    public class FixedReaderController : ControllerBase
    {
        private readonly SlitsDbContext _db;

        public FixedReaderController(SlitsDbContext db)
        {
            _db = db;
        }

        public class FixedReaderEventDto
        {
            public Guid ScanId { get; set; }
            public string Epc { get; set; } = string.Empty;
            public double Rssi { get; set; }
            public DateTime Timestamp { get; set; }
            public string Type { get; set; } = "Reader";
        }

        public class FixedReaderPayload
        {
            public string DeviceId { get; set; } = string.Empty;
            public string ReaderId { get; set; } = string.Empty; // Antenna ID / Reader ID
            public string SiteId { get; set; } = string.Empty;
            public List<FixedReaderEventDto> Events { get; set; } = new List<FixedReaderEventDto>();
        }

        // Endpoint to receive raw reader scans (AllowAnonymous for ease of hardware integration)
        [AllowAnonymous]
        [HttpPost("scans")]
        public async Task<IActionResult> ReceiveScans([FromBody] FixedReaderPayload payload)
        {
            if (payload == null || payload.Events == null || payload.Events.Count == 0)
                return BadRequest(new { Message = "Payload events cannot be empty" });

            // Parse or lookup SiteId
            int siteId = 1; // Default
            if (int.TryParse(payload.SiteId, out int parsedId))
            {
                siteId = parsedId;
            }
            else if (!string.IsNullOrEmpty(payload.SiteId))
            {
                var site = await _db.Sites.FirstOrDefaultAsync(s => s.Name.ToLower() == payload.SiteId.ToLower());
                if (site != null) siteId = site.Id;
            }

            var scansAdded = new List<RawReaderScan>();

            foreach (var evt in payload.Events)
            {
                var rawScan = new RawReaderScan
                {
                    DeviceId = payload.DeviceId,
                    ReaderId = payload.ReaderId,
                    SiteId = siteId,
                    ScanId = evt.ScanId == Guid.Empty ? Guid.NewGuid() : evt.ScanId,
                    Epc = evt.Epc,
                    Rssi = evt.Rssi,
                    ScanTimestamp = evt.Timestamp == default ? DateTime.UtcNow : evt.Timestamp,
                    Type = string.IsNullOrEmpty(evt.Type) ? "Reader" : evt.Type,
                    IsProcessed = false,
                    CreatedAt = DateTime.UtcNow
                };

                _db.RawReaderScans.Add(rawScan);
                scansAdded.Add(rawScan);
            }

            await _db.SaveChangesAsync();

            return Ok(new
            {
                Message = "Raw reader scans queued for processing successfully",
                Count = scansAdded.Count
            });
        }

        // CRUD Endpoints for managing fixed reader mappings (Requires Authorization)
        [Authorize]
        [HttpGet("mappings")]
        public async Task<IActionResult> GetMappings()
        {
            var siteIdClaim = User.FindFirst("SiteId")?.Value;
            if (!int.TryParse(siteIdClaim, out int siteId))
            {
                return Unauthorized(new { Message = "SiteId claim is missing or invalid in JWT token." });
            }

            var mappings = await _db.FixedReaderMappings
                .Where(m => m.SiteId == siteId)
                .ToListAsync();

            return Ok(mappings);
        }

        [Authorize]
        [HttpPost("mappings")]
        public async Task<IActionResult> CreateOrUpdateMapping([FromBody] FixedReaderMapping model)
        {
            if (model == null || string.IsNullOrEmpty(model.DeviceId))
                return BadRequest(new { Message = "DeviceId is a required field." });

            if (model.ReaderType == "Fixed" && (string.IsNullOrEmpty(model.ReaderId) || string.IsNullOrEmpty(model.LocationCode)))
                return BadRequest(new { Message = "ReaderId and LocationCode are required fields for Fixed Readers." });

            var siteIdClaim = User.FindFirst("SiteId")?.Value;
            if (!int.TryParse(siteIdClaim, out int siteId))
            {
                return Unauthorized(new { Message = "SiteId claim is missing or invalid in JWT token." });
            }

            if (model.ReaderType == "Fixed")
            {
                // Verify location exists
                var locationExists = await _db.WarehouseLocations.AnyAsync(l => l.LocationCode == model.LocationCode && l.SiteId == siteId);
                if (!locationExists)
                {
                    return BadRequest(new { Message = $"Location code '{model.LocationCode}' does not exist at this site." });
                }
            }
            else
            {
                model.LocationCode = string.Empty;
                model.ReaderId = string.Empty;
            }

            // Check if mapping already exists
            var existing = await _db.FixedReaderMappings
                .FirstOrDefaultAsync(m => m.DeviceId == model.DeviceId && m.ReaderId == model.ReaderId && m.SiteId == siteId);

            if (existing != null)
            {
                existing.LocationCode = model.LocationCode;
                existing.ReaderType = model.ReaderType;
                existing.Description = model.Description;
                _db.FixedReaderMappings.Update(existing);
            }
            else
            {
                model.SiteId = siteId;
                _db.FixedReaderMappings.Add(model);
            }

            await _db.SaveChangesAsync();
            return Ok(new { Message = "Fixed reader mapping saved successfully" });
        }

        [Authorize]
        [HttpDelete("mappings/{id}")]
        public async Task<IActionResult> DeleteMapping(int id)
        {
            var siteIdClaim = User.FindFirst("SiteId")?.Value;
            if (!int.TryParse(siteIdClaim, out int siteId))
            {
                return Unauthorized(new { Message = "SiteId claim is missing or invalid in JWT token." });
            }

            var mapping = await _db.FixedReaderMappings
                .FirstOrDefaultAsync(m => m.Id == id && m.SiteId == siteId);

            if (mapping == null)
                return NotFound(new { Message = "Fixed reader mapping not found" });

            _db.FixedReaderMappings.Remove(mapping);
            await _db.SaveChangesAsync();

            return Ok(new { Message = "Fixed reader mapping deleted successfully" });
        }
    }
}

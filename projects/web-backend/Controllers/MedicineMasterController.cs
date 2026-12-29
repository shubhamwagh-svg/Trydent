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
    public class MedicineMasterController : ControllerBase
    {
        private readonly SlitsDbContext _db;

        public MedicineMasterController(SlitsDbContext db)
        {
            _db = db;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var medicines = await _db.MedicineMasters.ToListAsync();
            return Ok(medicines);
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(int id)
        {
            var medicine = await _db.MedicineMasters.FindAsync(id);
            if (medicine == null) return NotFound(new { Message = "Medicine not found" });
            return Ok(medicine);
        }

        [HttpPost]
        public async Task<IActionResult> Save([FromBody] MedicineMaster medicine)
        {
            if (medicine == null || string.IsNullOrEmpty(medicine.Name) || string.IsNullOrEmpty(medicine.SKU))
                return BadRequest(new { Message = "Name and SKU are required" });

            medicine.CreatedAt = DateTime.UtcNow;
            _db.MedicineMasters.Add(medicine);
            await _db.SaveChangesAsync();

            string email = User.Identity?.Name ?? "Anonymous";
            await AuditHelper.LogAsync(_db, email, "Save", "MedicineMaster", "", $"Registered medicine {medicine.Name} SKU {medicine.SKU}", "Medicine Registration Screen");

            return Ok(new { Message = "Medicine registered successfully", Medicine = medicine });
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(int id, [FromBody] MedicineMaster updated)
        {
            var medicine = await _db.MedicineMasters.FindAsync(id);
            if (medicine == null) return NotFound(new { Message = "Medicine not found" });

            string oldVal = $"Name: {medicine.Name}, MRP: {medicine.MRP}";

            medicine.Name = updated.Name;
            medicine.SKU = updated.SKU;
            medicine.BatchNumber = updated.BatchNumber;
            medicine.LotNumber = updated.LotNumber;
            medicine.ExpiryDate = updated.ExpiryDate;
            medicine.Manufacturer = updated.Manufacturer;
            medicine.MRP = updated.MRP;
            medicine.Description = updated.Description;

            await _db.SaveChangesAsync();

            string email = User.Identity?.Name ?? "Anonymous";
            await AuditHelper.LogAsync(_db, email, "Update", "MedicineMaster", oldVal, $"Name: {medicine.Name}, MRP: {medicine.MRP}", "Medicine Registration Screen");

            return Ok(new { Message = "Medicine updated successfully", Medicine = medicine });
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            var medicine = await _db.MedicineMasters.FindAsync(id);
            if (medicine == null) return NotFound(new { Message = "Medicine not found" });

            _db.MedicineMasters.Remove(medicine);
            await _db.SaveChangesAsync();

            string email = User.Identity?.Name ?? "Anonymous";
            await AuditHelper.LogAsync(_db, email, "Delete", "MedicineMaster", $"MedicineId: {id}", "", "Medicine Registration Screen");

            return Ok(new { Message = "Medicine deleted successfully" });
        }
    }
}

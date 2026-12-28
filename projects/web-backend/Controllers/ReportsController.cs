using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using SlitsWebApi.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SlitsWebApi.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class ReportsController : ControllerBase
    {
        private readonly SlitsDbContext _db;

        public ReportsController(SlitsDbContext db)
        {
            _db = db;
        }

        private FileResult GenerateCsvFile(string csvContent, string fileName)
        {
            var bytes = Encoding.UTF8.GetBytes(csvContent);
            return File(bytes, "text/csv", fileName);
        }

        [HttpGet("inventory")]
        public async Task<IActionResult> GetInventoryReport([FromQuery] string format = "csv")
        {
            var data = await _db.StripInventories
                .Include(s => s.Medicine)
                .ToListAsync();

            var sb = new StringBuilder();
            sb.AppendLine("Strip EPC,Medicine Name,SKU,Batch No,Lot No,Expiry Date,Status,Current Location,Last Updated");

            foreach (var item in data)
            {
                sb.AppendLine($"\"{item.StripEpc}\",\"{item.Medicine?.Name}\",\"{item.Medicine?.SKU}\",\"{item.BatchNo}\",\"{item.LotNo}\",\"{item.ExpiryDate:yyyy-MM-dd}\",\"{item.Status}\",\"{(item.Status == "Sold" ? "Sold" : item.CurrentLocationId)}\",\"{item.UpdatedAt:yyyy-MM-dd HH:mm:ss}\"");
            }

            string filename = $"InventoryReport_{DateTime.UtcNow:yyyyMMdd}.csv";
            return GenerateCsvFile(sb.ToString(), filename);
        }

        [HttpGet("batch")]
        public async Task<IActionResult> GetBatchReport([FromQuery] string format = "csv")
        {
            var strips = await _db.StripInventories
                .Include(s => s.Medicine)
                .ToListAsync();

            var grouped = strips
                .GroupBy(s => new { s.BatchNo, MedicineName = s.Medicine?.Name, SKU = s.Medicine?.SKU })
                .Select(g => new
                {
                    g.Key.BatchNo,
                    g.Key.MedicineName,
                    g.Key.SKU,
                    Total = g.Count(),
                    Produced = g.Count(x => x.Status == "Produced"),
                    Stored = g.Count(x => x.Status == "Stored"),
                    Sold = g.Count(x => x.Status == "Sold"),
                    Damaged = g.Count(x => x.Status == "Damaged")
                });

            var sb = new StringBuilder();
            sb.AppendLine("Batch No,Medicine Name,SKU,Total Quantity,Produced,Stored,Sold,Damaged");

            foreach (var item in grouped)
            {
                sb.AppendLine($"\"{item.BatchNo}\",\"{item.MedicineName}\",\"{item.SKU}\",{item.Total},{item.Produced},{item.Stored},{item.Sold},{item.Damaged}");
            }

            string filename = $"BatchReport_{DateTime.UtcNow:yyyyMMdd}.csv";
            return GenerateCsvFile(sb.ToString(), filename);
        }

        [HttpGet("expiry")]
        public async Task<IActionResult> GetExpiryReport([FromQuery] string format = "csv")
        {
            var data = await _db.StripInventories
                .Include(s => s.Medicine)
                .ToListAsync();

            var sb = new StringBuilder();
            sb.AppendLine("Strip EPC,Medicine Name,SKU,Batch No,Expiry Date,Days to Expiry,Status");

            foreach (var item in data)
            {
                int daysRemaining = (item.ExpiryDate.Date - DateTime.UtcNow.Date).Days;
                sb.AppendLine($"\"{item.StripEpc}\",\"{item.Medicine?.Name}\",\"{item.Medicine?.SKU}\",\"{item.BatchNo}\",\"{item.ExpiryDate:yyyy-MM-dd}\",{daysRemaining},\"{item.Status}\"");
            }

            string filename = $"ExpiryReport_{DateTime.UtcNow:yyyyMMdd}.csv";
            return GenerateCsvFile(sb.ToString(), filename);
        }

        [HttpGet("location")]
        public async Task<IActionResult> GetLocationReport([FromQuery] string format = "csv")
        {
            var locations = await _db.WarehouseLocations.ToListAsync();
            var strips = await _db.StripInventories.ToListAsync();

            var sb = new StringBuilder();
            sb.AppendLine("Location Code,Warehouse,Aisle,Row,Shelf,Compartment,RFID EPC,Total Items Stored");

            foreach (var loc in locations)
            {
                int count = strips.Count(s => s.CurrentLocationId == loc.LocationCode && s.Status != "Sold");
                sb.AppendLine($"\"{loc.LocationCode}\",\"{loc.Warehouse}\",\"{loc.Aisle}\",\"{loc.Row}\",\"{loc.Shelf}\",\"{loc.Compartment}\",\"{loc.RfidEpc}\",{count}");
            }

            string filename = $"LocationReport_{DateTime.UtcNow:yyyyMMdd}.csv";
            return GenerateCsvFile(sb.ToString(), filename);
        }

        [HttpGet("sales")]
        public async Task<IActionResult> GetSalesReport([FromQuery] string format = "csv")
        {
            var data = await _db.SalesTransactions.ToListAsync();

            var sb = new StringBuilder();
            sb.AppendLine("Transaction ID,Strip EPC,Price,Sold At,Cashier Email");

            foreach (var item in data)
            {
                sb.AppendLine($"{item.Id},\"{item.StripEpc}\",{item.Price},\"{item.SoldAt:yyyy-MM-dd HH:mm:ss}\",\"{item.CashierEmail}\"");
            }

            string filename = $"SalesReport_{DateTime.UtcNow:yyyyMMdd}.csv";
            return GenerateCsvFile(sb.ToString(), filename);
        }

        [HttpGet("gate-movement")]
        public async Task<IActionResult> GetGateMovementReport([FromQuery] string format = "csv")
        {
            var data = await _db.GateTransactions.ToListAsync();

            var sb = new StringBuilder();
            sb.AppendLine("Transaction ID,Device ID,Site ID,Direction,Status,Timestamp,EPC Scanned");

            foreach (var item in data)
            {
                sb.AppendLine($"{item.Id},\"{item.DeviceId}\",\"{item.SiteId}\",\"{item.Direction}\",\"{item.Status}\",\"{item.Timestamp:yyyy-MM-dd HH:mm:ss}\",\"{item.EpcList}\"");
            }

            string filename = $"GateMovementReport_{DateTime.UtcNow:yyyyMMdd}.csv";
            return GenerateCsvFile(sb.ToString(), filename);
        }

        [HttpGet("rfid-utilization")]
        public async Task<IActionResult> GetRfidUtilizationReport([FromQuery] string format = "csv")
        {
            var tags = await _db.RfidTags.ToListAsync();

            var grouped = tags
                .GroupBy(t => t.TagType)
                .Select(g => new
                {
                    TagType = g.Key,
                    Total = g.Count(),
                    Available = g.Count(x => x.Status == "Available"),
                    Assigned = g.Count(x => x.Status == "Assigned"),
                    Damaged = g.Count(x => x.Status == "Damaged"),
                    Retired = g.Count(x => x.Status == "Retired")
                });

            var sb = new StringBuilder();
            sb.AppendLine("Tag Type,Total Registered,Available,Assigned,Damaged,Retired");

            foreach (var item in grouped)
            {
                sb.AppendLine($"\"{item.TagType}\",{item.Total},{item.Available},{item.Assigned},{item.Damaged},{item.Retired}");
            }

            string filename = $"RfidUtilizationReport_{DateTime.UtcNow:yyyyMMdd}.csv";
            return GenerateCsvFile(sb.ToString(), filename);
        }
    }
}

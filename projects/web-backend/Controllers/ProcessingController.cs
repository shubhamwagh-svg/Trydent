using Microsoft.AspNetCore.Mvc;
using SlitsWebApi.Models;
using SlitsWebApi.Services;
using System;
using System.Linq;

namespace SlitsWebApi.Controllers
{
    [ApiController]
    [Route("api/trident/processing")]
    public class ProcessingController : ControllerBase
    {
        private readonly TridentDataStore _store;

        public ProcessingController(TridentDataStore store)
        {
            _store = store;
        }

        [HttpGet("overview")]
        public IActionResult GetOverview()
        {
            return _store.LockExec(() => Ok(new
            {
                intakeBatches = _store.IntakeBatches.OrderByDescending(b => b.ReceivedAt).ToList(),
                packingLines = _store.PackingLines,
                packingOrders = _store.PackingOrders.OrderByDescending(o => o.CreatedAt).ToList(),
                summary = new
                {
                    totalIntakeKg = _store.IntakeBatches.Sum(b => b.NetWeightKg),
                    activeLines = _store.PackingLines.Count(l => l.Status == "Running"),
                    totalThroughputMtHr = Math.Round(_store.PackingLines.Sum(l => l.ThroughputMtHr), 1),
                    palletsPackedToday = _store.PackingLines.Sum(l => l.PalletsPackedToday),
                    boxesPackedToday = _store.PackingLines.Sum(l => l.BoxesPackedToday),
                    avgYieldPct = Math.Round(_store.PackingLines.Average(l => l.YieldPct), 1)
                }
            }));
        }

        [HttpPost("intake")]
        public IActionResult CreateIntake([FromBody] IntakeBatch batch)
        {
            return _store.LockExec(() =>
            {
                batch.Id = _store.NextId();
                if (string.IsNullOrWhiteSpace(batch.BatchCode))
                    batch.BatchCode = $"BATCH-2026-{batch.Id}";
                batch.ReceivedAt = DateTime.UtcNow;
                _store.IntakeBatches.Insert(0, batch);
                return Ok(batch);
            });
        }

        [HttpPost("intake/{id}/advance")]
        public IActionResult AdvanceStage(int id, [FromBody] string? grade = null)
        {
            return _store.LockExec(() =>
            {
                var b = _store.IntakeBatches.FirstOrDefault(x => x.Id == id);
                if (b == null) return NotFound();
                b.Stage = b.Stage switch
                {
                    "Intake" => "Grading",
                    "Grading" => "Packing",
                    "Packing" => "Palletized",
                    "Palletized" => "Released",
                    _ => "Released"
                };
                if (!string.IsNullOrWhiteSpace(grade)) b.GradeAssigned = grade;
                else if (b.Stage == "Grading" && b.GradeAssigned == "Pending") b.GradeAssigned = "Grade A (Export)";
                return Ok(b);
            });
        }
    }
}

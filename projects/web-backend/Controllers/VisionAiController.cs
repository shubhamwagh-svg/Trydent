using Microsoft.AspNetCore.Mvc;
using SlitsWebApi.Models;
using SlitsWebApi.Services;
using System;
using System.Linq;

namespace SlitsWebApi.Controllers
{
    [ApiController]
    [Route("api/trident/vision-ai")]
    public class VisionAiController : ControllerBase
    {
        private readonly TridentDataStore _store;

        public VisionAiController(TridentDataStore store)
        {
            _store = store;
        }

        [HttpGet("overview")]
        public IActionResult GetOverview()
        {
            return _store.LockExec(() => Ok(new
            {
                tasks = _store.ForkliftTasks.OrderByDescending(t => t.AssignedAt).ToList(),
                events = _store.VisionEvents.OrderByDescending(e => e.CapturedAt).ToList(),
                forklifts = _store.Forklifts,
                summary = new
                {
                    activeForklifts = _store.Forklifts.Count(f => f.Status == "Active"),
                    totalMovesToday = _store.Forklifts.Sum(f => f.MovesToday),
                    completedTasks = _store.ForkliftTasks.Count(t => t.Status == "Completed"),
                    inProgressTasks = _store.ForkliftTasks.Count(t => t.Status == "In Progress"),
                    avgConfidencePct = Math.Round(_store.VisionEvents.Average(e => e.ConfidencePct), 1),
                    manualScanReductionPct = 87.5
                }
            }));
        }

        [HttpPost("tasks")]
        public IActionResult CreateTask([FromBody] ForkliftTask task)
        {
            return _store.LockExec(() =>
            {
                task.Id = _store.NextId();
                if (string.IsNullOrWhiteSpace(task.TaskCode))
                    task.TaskCode = $"MV-2026-{task.Id}";
                task.CurrentStep = 1;
                task.StepLabel = "Task Assigned";
                task.Status = "Assigned";
                task.AssignedAt = DateTime.UtcNow;
                _store.ForkliftTasks.Insert(0, task);
                return Ok(task);
            });
        }

        [HttpPost("tasks/{id}/advance")]
        public IActionResult AdvanceTask(int id)
        {
            return _store.LockExec(() =>
            {
                var task = _store.ForkliftTasks.FirstOrDefault(t => t.Id == id);
                if (task == null) return NotFound();

                if (task.CurrentStep < 5) task.CurrentStep++;
                task.StepLabel = task.CurrentStep switch
                {
                    1 => "Task Assigned",
                    2 => "Pallet / Load Identification",
                    3 => "Pickup Verification",
                    4 => "Putaway / Staging Verification",
                    5 => "Inventory Updated",
                    _ => "Inventory Updated"
                };
                task.AiConfidencePct = task.AiConfidencePct == 0 ? 98.4 : Math.Min(99.8, Math.Round(task.AiConfidencePct + 0.2, 1));
                task.Status = task.CurrentStep >= 5 ? "Completed" : "In Progress";

                if (task.CurrentStep >= 2)
                {
                    _store.VisionEvents.Insert(0, new VisionDetectionEvent
                    {
                        Id = _store.NextId(),
                        CameraId = $"CAM-{task.ForkliftId.Replace("-", "")}-FRONT",
                        ForkliftId = task.ForkliftId,
                        PalletId = task.PalletId,
                        ProductName = task.ProductName,
                        BoxCount = task.BoxQty,
                        DetectedLocation = task.CurrentStep >= 4 ? task.ToLocation : task.FromLocation,
                        EventType = task.StepLabel,
                        ConfidencePct = task.AiConfidencePct,
                        DepthVerified = true,
                        BarcodeMatched = true,
                        CapturedAt = DateTime.UtcNow
                    });
                }

                if (task.CurrentStep == 5)
                {
                    task.CompletedAt = DateTime.UtcNow;
                    var stock = _store.Stocks.FirstOrDefault(s => s.PalletId == task.PalletId);
                    if (stock != null) stock.BinName = task.ToLocation;
                    var fl = _store.Forklifts.FirstOrDefault(f => f.ForkliftId == task.ForkliftId);
                    if (fl != null) fl.MovesToday++;
                }

                return Ok(task);
            });
        }
    }
}

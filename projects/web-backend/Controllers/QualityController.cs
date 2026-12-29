using Microsoft.AspNetCore.Mvc;
using SlitsWebApi.Models;
using SlitsWebApi.Services;
using System;
using System.Linq;

namespace SlitsWebApi.Controllers
{
    [ApiController]
    [Route("api/trident/quality")]
    public class QualityController : ControllerBase
    {
        private readonly TridentDataStore _store;

        public QualityController(TridentDataStore store)
        {
            _store = store;
        }

        [HttpGet("overview")]
        public IActionResult GetOverview()
        {
            return _store.LockExec(() => Ok(new
            {
                inspections = _store.QcInspections.OrderByDescending(q => q.InspectedAt).ToList(),
                labTests = _store.LabTests.OrderByDescending(l => l.TestedAt).ToList(),
                complianceDocs = _store.ComplianceDocs,
                summary = new
                {
                    totalInspections = _store.QcInspections.Count,
                    approvedCount = _store.QcInspections.Count(q => q.Decision == "Approved"),
                    holdCount = _store.QcInspections.Count(q => q.Decision == "Hold"),
                    rejectedCount = _store.QcInspections.Count(q => q.Decision == "Rejected"),
                    passRatePct = _store.QcInspections.Count > 0
                        ? Math.Round((double)_store.QcInspections.Count(q => q.Decision == "Approved") / _store.QcInspections.Count * 100, 1) : 100,
                    labPassCount = _store.LabTests.Count(t => t.Result == "Pass"),
                    labFailCount = _store.LabTests.Count(t => t.Result == "Fail")
                }
            }));
        }

        [HttpPost("inspections")]
        public IActionResult CreateInspection([FromBody] QcInspection inspection)
        {
            return _store.LockExec(() =>
            {
                inspection.Id = _store.NextId();
                if (string.IsNullOrWhiteSpace(inspection.InspectionCode))
                    inspection.InspectionCode = $"QC-{inspection.Id}";
                inspection.InspectedAt = DateTime.UtcNow;
                _store.QcInspections.Insert(0, inspection);
                if (inspection.Decision == "Hold")
                {
                    _store.Alerts.Insert(0, new ColdChainAlert
                    {
                        Id = _store.NextId(),
                        AlertCode = $"ALT-{_store.NextId()}",
                        Category = "QC Hold",
                        Severity = "Critical",
                        Source = $"Batch {inspection.BatchCode}",
                        Message = $"QC Hold placed on {inspection.ProductName}: {inspection.Remarks}",
                        IsResolved = false,
                        CreatedAt = DateTime.UtcNow
                    });
                }
                return Ok(inspection);
            });
        }

        [HttpPost("inspections/{id}/decision")]
        public IActionResult UpdateDecision(int id, [FromBody] string decision)
        {
            return _store.LockExec(() =>
            {
                var q = _store.QcInspections.FirstOrDefault(x => x.Id == id);
                if (q == null) return NotFound();
                q.Decision = decision;
                return Ok(q);
            });
        }

        [HttpPost("lab-tests")]
        public IActionResult CreateLabTest([FromBody] LabTestReport report)
        {
            return _store.LockExec(() =>
            {
                report.Id = _store.NextId();
                if (string.IsNullOrWhiteSpace(report.SampleId))
                    report.SampleId = $"LAB-2026-{report.Id}";
                report.TestedAt = DateTime.UtcNow;
                _store.LabTests.Insert(0, report);
                return Ok(report);
            });
        }
    }
}

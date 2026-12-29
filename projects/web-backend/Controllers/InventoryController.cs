using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.SignalR;
using SlitsWebApi.Models;
using SlitsWebApi.Hubs;
using SlitsWebApi.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SlitsWebApi.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class InventoryController : ControllerBase
    {
        private readonly SlitsDbContext _db;
        private readonly IHubContext<NotificationHub> _hub;

        public InventoryController(SlitsDbContext db, IHubContext<NotificationHub> hub)
        {
            _db = db;
            _hub = hub;
        }

        public class StripBindingRequest
        {
            public string StripEpc { get; set; } = string.Empty;
            public int MedicineId { get; set; }
            public int Amount { get; set; }
            public string BatchNo { get; set; } = string.Empty;
            public string LotNo { get; set; } = string.Empty;
            public DateTime ExpiryDate { get; set; }
            
            public string? MedicineName { get; set; }
            public string? MedicineSKU { get; set; }
            public string? MedicineManufacturer { get; set; }
            public string? MedicineDescription { get; set; }
        }

        [HttpPost("strip-binding")]
        public async Task<IActionResult> BindStrip([FromBody] StripBindingRequest request)
        {
            if (string.IsNullOrEmpty(request.StripEpc))
                return BadRequest(new { Message = "Strip EPC is required" });

            var siteIdClaim = User.FindFirst("SiteId")?.Value;
            int siteId = 1;
            if (!string.IsNullOrEmpty(siteIdClaim) && int.TryParse(siteIdClaim, out int parsedSiteId))
            {
                siteId = parsedSiteId;
            }

            MedicineMaster? med = null;

            if (request.MedicineId > 0)
            {
                med = await _db.MedicineMasters.FindAsync(request.MedicineId);
                if (med == null)
                    return BadRequest(new { Message = "Invalid Medicine ID" });
            }
            else
            {
                if (string.IsNullOrEmpty(request.MedicineName) || string.IsNullOrEmpty(request.MedicineSKU))
                {
                    return BadRequest(new { Message = "Medicine Name and SKU are required for new medicine" });
                }

                // Npgsql requires UTC datetimes — Android sends DateTimeKind.Unspecified, so we force UTC
                var expiryUtc = DateTime.SpecifyKind(request.ExpiryDate, DateTimeKind.Utc);

                med = new MedicineMaster
                {
                    Name = request.MedicineName,
                    SKU = request.MedicineSKU,
                    BatchNumber = request.BatchNo,
                    LotNumber = request.LotNo,
                    ExpiryDate = expiryUtc,
                    Manufacturer = request.MedicineManufacturer ?? string.Empty,
                    Description = request.MedicineDescription ?? string.Empty,
                    CreatedAt = DateTime.UtcNow,
                    SiteId = siteId
                };
                _db.MedicineMasters.Add(med);
                await _db.SaveChangesAsync(); // Auto-populates med.Id with the new ID
            }

            // Ensure Tag exists in Master Tag Registry
            var rfidTag = await _db.RfidTags.FindAsync(request.StripEpc);
            if (rfidTag == null)
            {
                rfidTag = new RfidTag
                {
                    Epc = request.StripEpc,
                    TagType = "MedicineStrip",
                    Status = "Assigned",
                    ActivationDate = DateTime.UtcNow,
                    Remarks = "Auto-registered on Strip Binding",
                    SiteId = siteId
                };
                _db.RfidTags.Add(rfidTag);
            }
            else
            {
                rfidTag.Status = "Assigned";
            }

            // Create or update strip inventory
            // Force UTC on ExpiryDate — Android sends DateTimeKind.Unspecified which Npgsql rejects
            var invExpiryUtc = DateTime.SpecifyKind(request.ExpiryDate, DateTimeKind.Utc);
            var existingInventory = await _db.StripInventories.FirstOrDefaultAsync(s => s.StripEpc == request.StripEpc);
            if (existingInventory != null)
            {
                existingInventory.MedicineId = med.Id;
                existingInventory.Amount = request.Amount;
                existingInventory.BatchNo = request.BatchNo;
                existingInventory.LotNo = request.LotNo;
                existingInventory.ExpiryDate = invExpiryUtc;
                existingInventory.Status = "Produced";
                existingInventory.UpdatedAt = DateTime.UtcNow;
            }
            else
            {
                var newInv = new StripInventory
                {
                    StripEpc = request.StripEpc,
                    MedicineId = med.Id,
                    Amount = request.Amount,
                    BatchNo = request.BatchNo,
                    LotNo = request.LotNo,
                    ExpiryDate = invExpiryUtc,
                    Status = "Produced",
                    UpdatedAt = DateTime.UtcNow,
                    SiteId = siteId
                };
                _db.StripInventories.Add(newInv);
            }

            await _db.SaveChangesAsync();

            // Fire-and-forget: audit log and WebSocket are non-critical — do not block the response
            string email = User.Identity?.Name ?? "Anonymous";
            _ = AuditHelper.LogAsync(_db, email, "StripBinding", "strip_inventory", "", $"Bound strip {request.StripEpc} to medicine {med.Name}", "Handheld Strip Binding");
            _ = _hub.Clients.All.SendAsync("ReceiveNotification", "inventory.updated", new
            {
                Event = "inventory.updated",
                Epc = request.StripEpc,
                Status = "Produced",
                Message = $"Strip {request.StripEpc} bound to {med.Name}"
            });

            return Ok(new { Message = "Strip bound successfully", Epc = request.StripEpc });
        }

        public class MatingValidationRequest
        {
            public List<string> Epcs { get; set; } = new List<string>();
            public string ExpectedType { get; set; } = string.Empty;
        }

        public class MatingChildDto
        {
            public string Epc { get; set; } = string.Empty;
            public string DisplayName { get; set; } = string.Empty;
        }

        [HttpPost("bulk-validate-mating")]
        public async Task<IActionResult> BulkValidateMating([FromBody] MatingValidationRequest request)
        {
            if (request.Epcs == null || !request.Epcs.Any() || string.IsNullOrEmpty(request.ExpectedType))
                return BadRequest(new { Message = "EPCs and ExpectedType are required" });

            var result = new List<MatingChildDto>();

            // Find all registered tags for the given EPCs
            var registeredTags = await _db.RfidTags
                .Where(t => request.Epcs.Contains(t.Epc))
                .ToListAsync();
            var registeredDict = registeredTags.ToDictionary(t => t.Epc, t => t.TagType, StringComparer.OrdinalIgnoreCase);

            // Find existing strips if expected type is MedicineStrip
            var existingStrips = new Dictionary<string, StripInventory>();
            if (request.ExpectedType == "MedicineStrip")
            {
                var strips = await _db.StripInventories
                    .Include(s => s.Medicine)
                    .Where(s => request.Epcs.Contains(s.StripEpc))
                    .ToListAsync();
                existingStrips = strips.ToDictionary(s => s.StripEpc, s => s, StringComparer.OrdinalIgnoreCase);
            }

            // Find already mated children to filter them out
            var matedEpcs = await _db.InventoryHierarchies
                .Where(h => request.Epcs.Contains(h.ChildEpc))
                .Select(h => h.ChildEpc)
                .ToListAsync();
            var matedSet = new HashSet<string>(matedEpcs, StringComparer.OrdinalIgnoreCase);

            foreach (var epc in request.Epcs)
            {
                if (request.ExpectedType == "MedicineStrip")
                {
                    // Medicine strips must exist in the database (registered as MedicineStrip) AND not be already mated
                    if (registeredDict.TryGetValue(epc, out var registeredType) &&
                        registeredType.Equals("MedicineStrip", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!matedSet.Contains(epc))
                        {
                            if (existingStrips.TryGetValue(epc, out var strip))
                            {
                                result.Add(new MatingChildDto
                                {
                                    Epc = epc,
                                    DisplayName = strip.Medicine?.Name ?? "Medicine Strip"
                                });
                            }
                            else
                            {
                                result.Add(new MatingChildDto
                                {
                                    Epc = epc,
                                    DisplayName = "Unbound Medicine Strip"
                                });
                            }
                        }
                    }
                }
                else if (request.ExpectedType == "InnerBox")
                {
                    // Inner boxes must exist in the database (registered as InnerBox) AND not be already mated
                    if (registeredDict.TryGetValue(epc, out var registeredType) &&
                        registeredType.Equals("InnerBox", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!matedSet.Contains(epc))
                        {
                            var tag = registeredTags.First(t => t.Epc.Equals(epc, StringComparison.OrdinalIgnoreCase));
                            string name = tag.Epc;
                            if (!string.IsNullOrEmpty(tag.Remarks) && tag.Remarks.Contains("BoxName:"))
                            {
                                var parts = tag.Remarks.Split(new[] { "BoxName:" }, StringSplitOptions.None);
                                if (parts.Length > 1) name = parts[1].Split('.')[0].Trim();
                            }
                            result.Add(new MatingChildDto
                            {
                                Epc = epc,
                                DisplayName = name
                            });
                        }
                    }
                }
                else
                {
                    // Existing logic for other expected types (if any)
                    if (registeredDict.TryGetValue(epc, out var registeredType))
                    {
                        if (registeredType.Equals(request.ExpectedType, StringComparison.OrdinalIgnoreCase))
                        {
                            var tag = registeredTags.First(t => t.Epc.Equals(epc, StringComparison.OrdinalIgnoreCase));
                            string name = tag.Epc;
                            if (!string.IsNullOrEmpty(tag.Remarks) && tag.Remarks.Contains("BoxName:"))
                            {
                                var parts = tag.Remarks.Split(new[] { "BoxName:" }, StringSplitOptions.None);
                                if (parts.Length > 1) name = parts[1].Split('.')[0].Trim();
                            }
                            result.Add(new MatingChildDto
                            {
                                Epc = epc,
                                DisplayName = name
                            });
                        }
                    }
                    else
                    {
                        // Tag is unregistered. Check prefix to make sure it's not a location, carton, or box
                        string upper = epc.ToUpper().Trim();
                        if (!upper.StartsWith("BOX-") && !upper.StartsWith("CARTON-") && !upper.StartsWith("LOC-"))
                        {
                            result.Add(new MatingChildDto
                            {
                                Epc = epc,
                                DisplayName = "Unregistered Tag"
                            });
                        }
                    }
                }
            }

            return Ok(result);
        }

        public class MatingRequest
        {
            public string ParentEpc { get; set; } = string.Empty;
            public List<string> ChildEpcs { get; set; } = new List<string>();
        }

        [HttpPost("box-mating")]
        public async Task<IActionResult> BoxMating([FromBody] MatingRequest request)
        {
            if (string.IsNullOrEmpty(request.ParentEpc) || request.ChildEpcs == null || request.ChildEpcs.Count == 0)
                return BadRequest(new { Message = "Parent EPC and Child EPCs are required" });

            // Validate child tags are not registered with incorrect type (e.g. location, carton, inner box)
            var invalidTags = await _db.RfidTags
                .Where(t => request.ChildEpcs.Contains(t.Epc) && t.TagType != "MedicineStrip")
                .ToListAsync();
            if (invalidTags.Any())
            {
                var invalidEpcs = invalidTags.Select(t => $"{t.Epc} ({t.TagType})");
                return BadRequest(new { Message = $"Only MedicineStrips can be mated as children under a box. Invalid tags found: {string.Join(", ", invalidEpcs)}" });
            }

            // Ensure Box Tag is registered
            var boxTag = await _db.RfidTags.FindAsync(request.ParentEpc);
            if (boxTag == null)
            {
                boxTag = new RfidTag
                {
                    Epc = request.ParentEpc,
                    TagType = "InnerBox",
                    Status = "Assigned",
                    ActivationDate = DateTime.UtcNow,
                    Remarks = "Auto-registered on Box Mating"
                };
                _db.RfidTags.Add(boxTag);
            }
            else
            {
                boxTag.Status = "Assigned";
            }

            // Remove any old mappings for these children just in case
            var existingChildren = await _db.InventoryHierarchies
                .Where(h => request.ChildEpcs.Contains(h.ChildEpc))
                .ToListAsync();
            if (existingChildren.Any())
            {
                _db.InventoryHierarchies.RemoveRange(existingChildren);
            }

            // Register hierarchy mappings
            foreach (var child in request.ChildEpcs)
            {
                _db.InventoryHierarchies.Add(new InventoryHierarchy
                {
                    ParentEpc = request.ParentEpc,
                    ChildEpc = child,
                    Level = "STRIP"
                });

                // Update child strip status to Stored
                var strip = await _db.StripInventories.FirstOrDefaultAsync(s => s.StripEpc == child);
                if (strip != null)
                {
                    strip.Status = "Stored";
                    strip.UpdatedAt = DateTime.UtcNow;
                }
            }

            await _db.SaveChangesAsync();

            string email = User.Identity?.Name ?? "Anonymous";
            await AuditHelper.LogAsync(_db, email, "BoxMating", "inventory_hierarchy", "", $"Mated {request.ChildEpcs.Count} strips under Box {request.ParentEpc}", "Handheld Box Mating");

            await _hub.Clients.All.SendAsync("ReceiveNotification", "inventory.updated", new
            {
                Event = "inventory.updated",
                Epc = request.ParentEpc,
                Message = $"Mated {request.ChildEpcs.Count} strips into Box {request.ParentEpc}"
            });

            return Ok(new { Message = "Box mating hierarchy registered successfully", Count = request.ChildEpcs.Count });
        }

        [HttpPost("carton-mating")]
        public async Task<IActionResult> CartonMating([FromBody] MatingRequest request)
        {
            if (string.IsNullOrEmpty(request.ParentEpc) || request.ChildEpcs == null || request.ChildEpcs.Count == 0)
                return BadRequest(new { Message = "Parent EPC and Child EPCs are required" });

            // Validate child tags are not registered with incorrect type (e.g. location, carton, medicine strip)
            var invalidTags = await _db.RfidTags
                .Where(t => request.ChildEpcs.Contains(t.Epc) && t.TagType != "InnerBox")
                .ToListAsync();
            if (invalidTags.Any())
            {
                var invalidEpcs = invalidTags.Select(t => $"{t.Epc} ({t.TagType})");
                return BadRequest(new { Message = $"Only InnerBoxes can be mated as children under a carton. Invalid tags found: {string.Join(", ", invalidEpcs)}" });
            }

            // Ensure Carton Tag is registered
            var cartonTag = await _db.RfidTags.FindAsync(request.ParentEpc);
            if (cartonTag == null)
            {
                cartonTag = new RfidTag
                {
                    Epc = request.ParentEpc,
                    TagType = "MasterCarton",
                    Status = "Assigned",
                    ActivationDate = DateTime.UtcNow,
                    Remarks = "Auto-registered on Carton Mating"
                };
                _db.RfidTags.Add(cartonTag);
            }
            else
            {
                cartonTag.Status = "Assigned";
            }

            // Remove any old mappings for these children
            var existingChildren = await _db.InventoryHierarchies
                .Where(h => request.ChildEpcs.Contains(h.ChildEpc))
                .ToListAsync();
            if (existingChildren.Any())
            {
                _db.InventoryHierarchies.RemoveRange(existingChildren);
            }

            // Add carton-to-box mappings
            foreach (var child in request.ChildEpcs)
            {
                _db.InventoryHierarchies.Add(new InventoryHierarchy
                {
                    ParentEpc = request.ParentEpc,
                    ChildEpc = child,
                    Level = "BOX"
                });
            }

            await _db.SaveChangesAsync();

            // Calculate details
            // Find all boxes under this carton, then find all strips under those boxes
            var boxEpcs = request.ChildEpcs;
            var stripCount = await _db.InventoryHierarchies
                .Where(h => boxEpcs.Contains(h.ParentEpc) && h.Level == "STRIP")
                .CountAsync();

            double defaultWeightPerStripKg = 0.015; // 15 grams
            double boxTareWeightKg = 0.2; // 200g
            double cartonTareWeightKg = 1.5; // 1.5kg
            double calculatedWeight = (stripCount * defaultWeightPerStripKg) + (boxEpcs.Count * boxTareWeightKg) + cartonTareWeightKg;

            string email = User.Identity?.Name ?? "Anonymous";
            await AuditHelper.LogAsync(_db, email, "CartonMating", "inventory_hierarchy", "", $"Mated {boxEpcs.Count} boxes under Carton {request.ParentEpc}. Total strips: {stripCount}", "Handheld Carton Mating");

            await _hub.Clients.All.SendAsync("ReceiveNotification", "inventory.updated", new
            {
                Event = "inventory.updated",
                Epc = request.ParentEpc,
                Message = $"Carton {request.ParentEpc} mated. Boxes: {boxEpcs.Count}, Strips: {stripCount}, Est. Weight: {calculatedWeight:F2}kg"
            });

            return Ok(new
            {
                Message = "Carton mating successful",
                TotalBoxes = boxEpcs.Count,
                TotalStrips = stripCount,
                TotalQuantity = stripCount,
                TotalWeight = calculatedWeight
            });
        }

        public class LocationMappingRequest
        {
            public string LocationEpc { get; set; } = string.Empty;
            public string? ItemEpc { get; set; }
            public List<string> ItemEpcs { get; set; } = new List<string>();
        }

        [HttpPost("location-mapping")]
        public async Task<IActionResult> LocationMapping([FromBody] LocationMappingRequest request)
        {
            if (string.IsNullOrEmpty(request.LocationEpc))
                return BadRequest(new { Message = "Location EPC is required" });

            // Find Location
            var location = await _db.WarehouseLocations.FirstOrDefaultAsync(l => l.RfidEpc == request.LocationEpc);
            if (location == null)
            {
                // Fallback check: is the input code a location code rather than tag EPC?
                location = await _db.WarehouseLocations.FirstOrDefaultAsync(l => l.LocationCode == request.LocationEpc);
                if (location == null)
                    return BadRequest(new { Message = $"Warehouse location with tag or code '{request.LocationEpc}' not found" });
            }

            var itemEpcsToProcess = new List<string>();
            if (!string.IsNullOrEmpty(request.ItemEpc))
            {
                itemEpcsToProcess.Add(request.ItemEpc);
            }
            if (request.ItemEpcs != null && request.ItemEpcs.Any())
            {
                foreach (var epc in request.ItemEpcs)
                {
                    if (!string.IsNullOrEmpty(epc) && !itemEpcsToProcess.Contains(epc))
                    {
                        itemEpcsToProcess.Add(epc);
                    }
                }
            }

            if (!itemEpcsToProcess.Any())
            {
                return BadRequest(new { Message = "At least one Item EPC is required" });
            }

            var allStripsToUpdate = new List<StripInventory>();

            foreach (var itemEpc in itemEpcsToProcess)
            {
                var tag = await _db.RfidTags.FindAsync(itemEpc);
                if (tag != null)
                {
                    tag.CurrentLocationId = location.LocationCode;
                }

                // Propagate location. Find all children recursively.
                var affectedStrips = new List<string>();
                await ResolveStripsRecursivelyAsync(itemEpc, affectedStrips);

                // Update strip locations
                var stripsToUpdate = await _db.StripInventories
                    .Where(s => affectedStrips.Contains(s.StripEpc))
                    .ToListAsync();

                // Also check if the ItemEpc itself is directly in StripInventories (not nested)
                var directStrip = await _db.StripInventories.FirstOrDefaultAsync(s => s.StripEpc == itemEpc);
                if (directStrip != null && !stripsToUpdate.Any(s => s.StripEpc == itemEpc))
                {
                    stripsToUpdate.Add(directStrip);
                }

                foreach (var strip in stripsToUpdate)
                {
                    if (!allStripsToUpdate.Any(s => s.StripEpc == strip.StripEpc))
                    {
                        allStripsToUpdate.Add(strip);
                    }
                }
            }

            // Update strip locations excluding sold-out items
            var updatedCount = 0;
            foreach (var strip in allStripsToUpdate)
            {
                if (strip.Status != "Sold")
                {
                    strip.CurrentLocationId = location.LocationCode;
                    strip.UpdatedAt = DateTime.UtcNow;
                    updatedCount++;
                }
            }

            await _db.SaveChangesAsync();

            string email = User.Identity?.Name ?? "Anonymous";
            string itemsLogged = string.Join(", ", itemEpcsToProcess);
            await AuditHelper.LogAsync(_db, email, "LocationMapping", "strip_inventory", "", $"Mapped items [{itemsLogged}] to location {location.LocationCode}. Propagated to {updatedCount} strips (excluding sold-out).", "Location Mapping");

            await _hub.Clients.All.SendAsync("ReceiveNotification", "location.changed", new
            {
                Event = "location.changed",
                Location = location.LocationCode,
                ItemEpcs = itemEpcsToProcess,
                StripsUpdated = updatedCount
            });

            return Ok(new
            {
                Message = $"Mapped successfully to {location.LocationCode}",
                LocationCode = location.LocationCode,
                StripsUpdatedCount = updatedCount
            });
        }

        public class LocationReplacementRequest
        {
            public string OldEpc { get; set; } = string.Empty;
            public string LocationCode { get; set; } = string.Empty;
            public string NewEpc { get; set; } = string.Empty;
        }

        [HttpPost("location-replacement")]
        public async Task<IActionResult> ReplaceLocationTag([FromBody] LocationReplacementRequest request)
        {
            if (string.IsNullOrEmpty(request.NewEpc))
                return BadRequest(new { Message = "New EPC tag is required" });

            WarehouseLocation? location = null;
            if (!string.IsNullOrEmpty(request.OldEpc))
            {
                location = await _db.WarehouseLocations.FirstOrDefaultAsync(l => l.RfidEpc == request.OldEpc);
            }

            if (location == null && !string.IsNullOrEmpty(request.LocationCode))
            {
                location = await _db.WarehouseLocations.FirstOrDefaultAsync(l => l.LocationCode == request.LocationCode);
            }

            if (location == null)
                return BadRequest(new { Message = "Could not locate the warehouse location by old EPC or code" });

            string oldEpc = location.RfidEpc;
            location.RfidEpc = request.NewEpc;

            // Log history
            var history = new LocationTagHistory
            {
                LocationId = location.Id,
                LocationCode = location.LocationCode,
                OldEpc = oldEpc,
                NewEpc = request.NewEpc,
                ReplacedBy = User.Identity?.Name ?? "Anonymous",
                ReplacedAt = DateTime.UtcNow
            };
            _db.LocationTagHistories.Add(history);

            // Register the new RFID Tag as a Location tag if not already done
            var newTag = await _db.RfidTags.FindAsync(request.NewEpc);
            if (newTag == null)
            {
                newTag = new RfidTag
                {
                    Epc = request.NewEpc,
                    TagType = "ShelfLocation",
                    Status = "Assigned",
                    ActivationDate = DateTime.UtcNow,
                    Remarks = $"Assigned to replace tag for {location.LocationCode}"
                };
                _db.RfidTags.Add(newTag);
            }
            else
            {
                newTag.Status = "Assigned";
                newTag.TagType = "ShelfLocation";
            }

            await _db.SaveChangesAsync();

            string email = User.Identity?.Name ?? "Anonymous";
            await AuditHelper.LogAsync(_db, email, "LocationTagReplacement", "warehouse_locations", $"Old EPC: {oldEpc}", $"New EPC: {request.NewEpc}", "Handheld Tag Replacement");

            return Ok(new { Message = "Location RFID Tag replaced successfully", LocationCode = location.LocationCode, OldEpc = oldEpc, NewEpc = request.NewEpc });
        }

        [HttpGet("locate")]
        public async Task<IActionResult> LocateInventory([FromQuery] string query)
        {
            var siteIdClaim = User.FindFirst("SiteId")?.Value;
            if (!int.TryParse(siteIdClaim, out int siteId))
            {
                return Unauthorized(new { Message = "SiteId claim is missing or invalid in JWT token." });
            }

            bool getAll = string.IsNullOrEmpty(query) || query.ToLower().Trim() == "all";
            query = (query ?? "").ToLower().Trim();

            // Load warehouse locations for site to enrich results with full details
            var locations = await _db.WarehouseLocations.Where(l => l.SiteId == siteId).ToListAsync();
            var locDict = locations.ToDictionary(l => l.LocationCode, l => l, StringComparer.OrdinalIgnoreCase);

            object GetLocationDetails(string locationCode)
            {
                if (string.IsNullOrEmpty(locationCode))
                {
                    return new { LocationCode = "", Warehouse = "", Aisle = "", Row = "", Shelf = "", Compartment = "", RfidEpc = "" };
                }
                if (locDict.TryGetValue(locationCode, out var loc))
                {
                    return new
                    {
                        LocationCode = loc.LocationCode,
                        Warehouse = loc.Warehouse,
                        Aisle = loc.Aisle,
                        Row = loc.Row,
                        Shelf = loc.Shelf,
                        Compartment = loc.Compartment,
                        RfidEpc = loc.RfidEpc
                    };
                }
                return new
                {
                    LocationCode = locationCode,
                    Warehouse = "",
                    Aisle = "",
                    Row = "",
                    Shelf = "",
                    Compartment = "",
                    RfidEpc = ""
                };
            }

            // 1. Search StripInventories directly
            List<StripInventory> directStrips;
            if (getAll)
            {
                directStrips = await _db.StripInventories
                    .Include(s => s.Medicine)
                    .Where(s => s.SiteId == siteId && !string.IsNullOrEmpty(s.CurrentLocationId))
                    .ToListAsync();
            }
            else
            {
                DateTime? parsedDate = null;
                if (DateTime.TryParse(query, out var dateVal))
                {
                    parsedDate = DateTime.SpecifyKind(dateVal, DateTimeKind.Utc);
                }

                int? queryInt = null;
                if (int.TryParse(query, out int intVal))
                {
                    queryInt = intVal;
                }

                directStrips = await _db.StripInventories
                    .Include(s => s.Medicine)
                    .Where(s => s.SiteId == siteId && 
                                (s.StripEpc.ToLower().Contains(query) ||
                                 (s.Medicine != null && s.Medicine.Name.ToLower().Contains(query)) ||
                                 s.BatchNo.ToLower().Contains(query) ||
                                 s.LotNo.ToLower().Contains(query) ||
                                 (parsedDate.HasValue && (s.ExpiryDate.Date == parsedDate.Value.Date || (s.Medicine != null && s.Medicine.ExpiryDate.Date == parsedDate.Value.Date))) ||
                                 (queryInt.HasValue && (s.ExpiryDate.Year == queryInt.Value || s.ExpiryDate.Month == queryInt.Value || s.ExpiryDate.Day == queryInt.Value ||
                                                        (s.Medicine != null && (s.Medicine.ExpiryDate.Year == queryInt.Value || s.Medicine.ExpiryDate.Month == queryInt.Value || s.Medicine.ExpiryDate.Day == queryInt.Value))))))
                    .ToListAsync();
            }

            var results = new System.Collections.Generic.List<object>();

            foreach (var strip in directStrips)
            {
                var locCode = strip.Status == "Sold" ? "Sold" : strip.CurrentLocationId;
                results.Add(new
                {
                    Epc = strip.StripEpc,
                    Type = "MedicineStrip",
                    Name = strip.Medicine?.Name ?? "Medicine Strip",
                    BatchNo = strip.BatchNo,
                    LotNo = strip.LotNo,
                    Location = locCode,
                    LocationDetails = GetLocationDetails(locCode),
                    Status = strip.Status
                });
            }

            // 2. Search RfidTags (for Carton and Box names)
            List<RfidTag> tags;
            if (getAll)
            {
                tags = await _db.RfidTags
                    .Where(t => t.SiteId == siteId && 
                                (t.TagType == "InnerBox" || t.TagType == "MasterCarton") && 
                                !string.IsNullOrEmpty(t.CurrentLocationId))
                    .ToListAsync();
            }
            else
            {
                tags = await _db.RfidTags
                    .Where(t => t.SiteId == siteId &&
                                (t.TagType == "InnerBox" || t.TagType == "MasterCarton") &&
                                (t.Epc.ToLower().Contains(query) || t.Remarks.ToLower().Contains(query)))
                    .ToListAsync();
            }

            foreach (var tag in tags)
            {
                string name = tag.Epc;
                if (!string.IsNullOrEmpty(tag.Remarks) && tag.Remarks.Contains("BoxName:"))
                {
                    var parts = tag.Remarks.Split(new[] { "BoxName:" }, StringSplitOptions.None);
                    if (parts.Length > 1) name = parts[1].Split('.')[0].Trim();
                }
                else if (!string.IsNullOrEmpty(tag.Remarks))
                {
                    name = tag.Remarks;
                }

                var childStrips = new System.Collections.Generic.List<string>();
                await ResolveStripsRecursivelyAsync(tag.Epc, childStrips);

                string location = "Unknown";
                string status = tag.Status;

                if (!string.IsNullOrEmpty(tag.CurrentLocationId))
                {
                    location = tag.CurrentLocationId;
                }
                else if (childStrips.Any())
                {
                    var firstActiveStrip = await _db.StripInventories
                        .FirstOrDefaultAsync(s => childStrips.Contains(s.StripEpc) && s.Status != "Sold");
                    if (firstActiveStrip != null)
                    {
                        location = firstActiveStrip.CurrentLocationId;
                        if (tag.Status != "Sold")
                        {
                            status = firstActiveStrip.Status;
                        }
                    }
                    else
                    {
                        var fallbackStrip = await _db.StripInventories
                            .FirstOrDefaultAsync(s => childStrips.Contains(s.StripEpc));
                        if (fallbackStrip != null)
                        {
                            if (tag.Status == "Sold")
                            {
                                location = "Sold";
                                status = "Sold";
                            }
                            else
                            {
                                location = fallbackStrip.CurrentLocationId;
                                status = tag.Status;
                            }
                        }
                    }
                }

                results.Add(new
                {
                    Epc = tag.Epc,
                    Type = tag.TagType,
                    Name = name,
                    BatchNo = "N/A",
                    LotNo = "N/A",
                    Location = location,
                    LocationDetails = GetLocationDetails(location),
                    Status = status
                });
            }

            return Ok(results);
        }

        private async Task ResolveStripsRecursivelyAsync(string parentEpc, List<string> stripEpcs)
        {
            // Find children in hierarchy
            var children = await _db.InventoryHierarchies
                .Where(h => h.ParentEpc == parentEpc)
                .ToListAsync();

            foreach (var child in children)
            {
                if (child.Level == "STRIP")
                {
                    if (!stripEpcs.Contains(child.ChildEpc))
                        stripEpcs.Add(child.ChildEpc);
                }
                else if (child.Level == "BOX")
                {
                    // Recursively resolve box strips
                    await ResolveStripsRecursivelyAsync(child.ChildEpc, stripEpcs);
                }
            }
        }

        public class ResolvedAssetDto
        {
            public string Epc { get; set; } = string.Empty;
            public string Type { get; set; } = string.Empty;
            public string Name { get; set; } = string.Empty;
        }

        [HttpGet("resolve-assets/{epc}")]
        public async Task<IActionResult> ResolveAssets(string epc)
        {
            if (string.IsNullOrEmpty(epc))
                return BadRequest(new { Message = "EPC is required" });

            var result = new List<ResolvedAssetDto>();

            // 1. Get the tag itself
            var rfidTag = await _db.RfidTags.FindAsync(epc);
            if (rfidTag == null)
            {
                // Check if it's a strip
                var strip = await _db.StripInventories.Include(s => s.Medicine).FirstOrDefaultAsync(s => s.StripEpc == epc);
                if (strip != null)
                {
                    result.Add(new ResolvedAssetDto
                    {
                        Epc = epc,
                        Type = "MedicineStrip",
                        Name = strip.Medicine?.Name ?? "Medicine Strip"
                    });
                    return Ok(result);
                }
                
                // Return fallback unknown tag
                result.Add(new ResolvedAssetDto
                {
                    Epc = epc,
                    Type = "Unknown",
                    Name = "Unknown Tag"
                });
                return Ok(result);
            }

            if (rfidTag.TagType == "MedicineStrip")
            {
                var strip = await _db.StripInventories.Include(s => s.Medicine).FirstOrDefaultAsync(s => s.StripEpc == epc);
                result.Add(new ResolvedAssetDto
                {
                    Epc = epc,
                    Type = "MedicineStrip",
                    Name = strip?.Medicine?.Name ?? "Medicine Strip"
                });
            }
            else if (rfidTag.TagType == "InnerBox")
            {
                string boxName = rfidTag.Epc;
                if (!string.IsNullOrEmpty(rfidTag.Remarks) && rfidTag.Remarks.Contains("BoxName:"))
                {
                    var parts = rfidTag.Remarks.Split(new[] { "BoxName:" }, StringSplitOptions.None);
                    if (parts.Length > 1) boxName = parts[1].Split('.')[0].Trim();
                }
                else if (!string.IsNullOrEmpty(rfidTag.Remarks))
                {
                    boxName = rfidTag.Remarks;
                }

                result.Add(new ResolvedAssetDto
                {
                    Epc = epc,
                    Type = "InnerBox",
                    Name = boxName
                });

                var childStrips = await _db.InventoryHierarchies
                    .Where(h => h.ParentEpc == epc && h.Level == "STRIP")
                    .Select(h => h.ChildEpc)
                    .ToListAsync();

                if (childStrips.Any())
                {
                    var strips = await _db.StripInventories.Include(s => s.Medicine)
                        .Where(s => childStrips.Contains(s.StripEpc))
                        .ToListAsync();

                    foreach (var s in strips)
                    {
                        result.Add(new ResolvedAssetDto
                        {
                            Epc = s.StripEpc,
                            Type = "MedicineStrip",
                            Name = s.Medicine?.Name ?? "Medicine Strip"
                        });
                    }
                }
            }
            else if (rfidTag.TagType == "MasterCarton")
            {
                string cartonName = rfidTag.Remarks ?? rfidTag.Epc;
                result.Add(new ResolvedAssetDto
                {
                    Epc = epc,
                    Type = "MasterCarton",
                    Name = cartonName
                });

                var boxEpcs = await _db.InventoryHierarchies
                    .Where(h => h.ParentEpc == epc && h.Level == "BOX")
                    .Select(h => h.ChildEpc)
                    .ToListAsync();

                foreach (var boxEpc in boxEpcs)
                {
                    var boxTag = await _db.RfidTags.FindAsync(boxEpc);
                    string boxName = boxEpc;
                    if (boxTag != null)
                    {
                        if (!string.IsNullOrEmpty(boxTag.Remarks) && boxTag.Remarks.Contains("BoxName:"))
                        {
                            var parts = boxTag.Remarks.Split(new[] { "BoxName:" }, StringSplitOptions.None);
                            if (parts.Length > 1) boxName = parts[1].Split('.')[0].Trim();
                        }
                        else if (!string.IsNullOrEmpty(boxTag.Remarks))
                        {
                            boxName = boxTag.Remarks;
                        }
                    }

                    result.Add(new ResolvedAssetDto
                    {
                        Epc = boxEpc,
                        Type = "InnerBox",
                        Name = boxName
                    });

                    var stripEpcs = await _db.InventoryHierarchies
                        .Where(h => h.ParentEpc == boxEpc && h.Level == "STRIP")
                        .Select(h => h.ChildEpc)
                        .ToListAsync();

                    if (stripEpcs.Any())
                    {
                        var strips = await _db.StripInventories.Include(s => s.Medicine)
                            .Where(s => stripEpcs.Contains(s.StripEpc))
                            .ToListAsync();

                        foreach (var s in strips)
                        {
                            result.Add(new ResolvedAssetDto
                            {
                                Epc = s.StripEpc,
                               Type = "MedicineStrip",
                                Name = s.Medicine?.Name ?? "Medicine Strip"
                            });
                        }
                    }
                }
            }
            else
            {
                result.Add(new ResolvedAssetDto
                {
                    Epc = epc,
                    Type = rfidTag.TagType,
                    Name = rfidTag.Remarks ?? rfidTag.Epc
                });
            }

            return Ok(result);
        }

        public class BulkImportRowDto
        {
            public string Epc { get; set; } = string.Empty;
            public string TagType { get; set; } = string.Empty;
            public string Status { get; set; } = "Available";
            public string Remarks { get; set; } = string.Empty;
            public string Manufacturer { get; set; } = string.Empty;
            public string Vendor { get; set; } = string.Empty;
            public string MemoryBank { get; set; } = string.Empty;
            // Medicine Fields
            public string MedicineName { get; set; } = string.Empty;
            public string Sku { get; set; } = string.Empty;
            public string BatchNumber { get; set; } = string.Empty;
            public string LotNumber { get; set; } = string.Empty;
            public string ExpiryDate { get; set; } = string.Empty;
            public decimal Mrp { get; set; }
            public string Description { get; set; } = string.Empty;
            public int Amount { get; set; }
            // Location Fields
            public string LocationCode { get; set; } = string.Empty;
            public string Warehouse { get; set; } = string.Empty;
            public string Aisle { get; set; } = string.Empty;
            public string Row { get; set; } = string.Empty;
            public string Shelf { get; set; } = string.Empty;
            public string Compartment { get; set; } = string.Empty;
        }

        [HttpPost("bulk-import")]
        public async Task<IActionResult> BulkImport([FromBody] List<BulkImportRowDto> rows)
        {
            var siteIdClaim = User.FindFirst("SiteId")?.Value;
            if (!int.TryParse(siteIdClaim, out int siteId))
            {
                return Unauthorized(new { Message = "SiteId claim is missing or invalid in JWT token." });
            }

            if (rows == null || rows.Count == 0)
            {
                return BadRequest(new { Message = "No data rows provided for import." });
            }

            int tagsCreated = 0;
            int medicinesCreated = 0;
            int stripsCreated = 0;
            int locationsCreated = 0;
            var errors = new List<string>();

            using (var transaction = await _db.Database.BeginTransactionAsync())
            {
                try
                {
                    foreach (var row in rows)
                    {
                        if (string.IsNullOrEmpty(row.Epc))
                        {
                            errors.Add("Row skipped: EPC tag is empty.");
                            continue;
                        }
                        if (string.IsNullOrEmpty(row.TagType))
                        {
                            errors.Add($"Row '{row.Epc}' skipped: TagType is empty.");
                            continue;
                        }

                        // Check if tag already exists in database
                        var existingTag = await _db.RfidTags.FindAsync(row.Epc);
                        if (existingTag != null)
                        {
                            errors.Add($"Row '{row.Epc}' skipped: Tag already exists in RfidTags registry.");
                            continue;
                        }

                        // 1. Create the RFID Tag
                        var tag = new RfidTag
                        {
                            Epc = row.Epc,
                            TagType = row.TagType,
                            Status = string.IsNullOrEmpty(row.Status) ? "Available" : row.Status,
                            Remarks = row.Remarks,
                            Manufacturer = row.Manufacturer,
                            Vendor = row.Vendor,
                            MemoryBank = row.MemoryBank,
                            ActivationDate = DateTime.UtcNow,
                            SiteId = siteId
                        };
                        _db.RfidTags.Add(tag);
                        tagsCreated++;

                        // 2. Process MedicineStrip specifically
                        if (row.TagType.Equals("MedicineStrip", StringComparison.OrdinalIgnoreCase))
                        {
                            if (string.IsNullOrEmpty(row.Sku))
                            {
                                errors.Add($"Row '{row.Epc}' warning: MedicineStrip has empty SKU. Medicine details not bound.");
                                continue;
                            }

                            // Try to find Medicine by SKU
                            var medicine = await _db.MedicineMasters
                                .FirstOrDefaultAsync(m => m.SKU == row.Sku && m.SiteId == siteId);

                            if (medicine == null)
                            {
                                DateTime expiry;
                                if (!DateTime.TryParse(row.ExpiryDate, out expiry))
                                {
                                    expiry = DateTime.UtcNow.AddYears(1);
                                }
                                else
                                {
                                    expiry = DateTime.SpecifyKind(expiry, DateTimeKind.Utc);
                                }

                                medicine = new MedicineMaster
                                {
                                    Name = string.IsNullOrEmpty(row.MedicineName) ? "Medicine Name" : row.MedicineName,
                                    SKU = row.Sku,
                                    BatchNumber = row.BatchNumber,
                                    LotNumber = row.LotNumber,
                                    ExpiryDate = expiry,
                                    Manufacturer = row.Manufacturer,
                                    MRP = row.Mrp,
                                    Description = row.Description,
                                    SiteId = siteId
                                };
                                _db.MedicineMasters.Add(medicine);
                                await _db.SaveChangesAsync(); // Save to get the ID
                                medicinesCreated++;
                            }

                            // Create Strip Inventory
                            DateTime stripExpiry;
                            if (!DateTime.TryParse(row.ExpiryDate, out stripExpiry))
                            {
                                stripExpiry = DateTime.SpecifyKind(medicine.ExpiryDate, DateTimeKind.Utc);
                            }
                            else
                            {
                                stripExpiry = DateTime.SpecifyKind(stripExpiry, DateTimeKind.Utc);
                            }

                            var strip = new StripInventory
                            {
                                StripEpc = row.Epc,
                                Amount = row.Amount <= 0 ? 10 : row.Amount,
                                MedicineId = medicine.Id,
                                BatchNo = string.IsNullOrEmpty(row.BatchNumber) ? medicine.BatchNumber : row.BatchNumber,
                                LotNo = string.IsNullOrEmpty(row.LotNumber) ? medicine.LotNumber : row.LotNumber,
                                ExpiryDate = stripExpiry,
                                Status = "Produced",
                                CurrentLocationId = "",
                                SiteId = siteId
                            };
                            _db.StripInventories.Add(strip);
                            stripsCreated++;
                        }
                        // 3. Process Location tag types
                        else if (row.TagType.EndsWith("Location", StringComparison.OrdinalIgnoreCase))
                        {
                            string locCode = string.IsNullOrEmpty(row.LocationCode) ? $"LOC-{row.Epc.Substring(Math.Max(0, row.Epc.Length - 6))}" : row.LocationCode;

                            // Check if location already exists
                            var existingLoc = await _db.WarehouseLocations
                                .FirstOrDefaultAsync(l => (l.LocationCode == locCode || l.RfidEpc == row.Epc) && l.SiteId == siteId);

                            if (existingLoc == null)
                            {
                                var location = new WarehouseLocation
                                {
                                    LocationCode = locCode,
                                    Warehouse = string.IsNullOrEmpty(row.Warehouse) ? "Warehouse HQ" : row.Warehouse,
                                    Aisle = row.Aisle,
                                    Row = row.Row,
                                    Shelf = row.Shelf,
                                    Compartment = row.Compartment,
                                    RfidEpc = row.Epc,
                                    SiteId = siteId
                                };
                                _db.WarehouseLocations.Add(location);
                                locationsCreated++;
                            }
                            else
                            {
                                errors.Add($"Row '{row.Epc}': Location code '{locCode}' or RFID is already registered.");
                            }
                        }
                    }

                    await _db.SaveChangesAsync();
                    await transaction.CommitAsync();

                    string email = User.Identity?.Name ?? "Anonymous";
                    await AuditHelper.LogAsync(_db, email, "BulkImport", "rfid_tags", "", $"Bulk imported {tagsCreated} tags, {medicinesCreated} medicines, {stripsCreated} strips, {locationsCreated} locations.", "Web Portal Bulk Import");

                    return Ok(new
                    {
                        Success = true,
                        Message = $"Import completed successfully.",
                        TagsCreated = tagsCreated,
                        MedicinesCreated = medicinesCreated,
                        StripsCreated = stripsCreated,
                        LocationsCreated = locationsCreated,
                        Errors = errors
                    });
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    return StatusCode(500, new { Message = "Internal server error occurred during bulk import.", Error = ex.Message });
                }
            }
        }

        public class WmsInboundDto
        {
            public string GrnNo { get; set; } = string.Empty;
            public string Supplier { get; set; } = string.Empty;
            public string TruckNo { get; set; } = string.Empty;
            public double? TruckTemp { get; set; }
            public int ProductId { get; set; }
            public string? ProductName { get; set; }
            public string? Sku { get; set; }
            public string BatchNo { get; set; } = string.Empty;
            public string LotNo { get; set; } = string.Empty;
            public int Quantity { get; set; } = 1;
            public string TempZone { get; set; } = string.Empty;
            public string TargetLocation { get; set; } = string.Empty;
            public string RfidEpc { get; set; } = string.Empty;
            public DateTime? ExpiryDate { get; set; }
            public string? Notes { get; set; }
        }

        public class WmsOutboundDto
        {
            public string DoNumber { get; set; } = string.Empty;
            public string Customer { get; set; } = string.Empty;
            public string SelectedItemEpc { get; set; } = string.Empty;
            public int Quantity { get; set; } = 1;
            public string TruckNo { get; set; } = string.Empty;
            public string SealNo { get; set; } = string.Empty;
            public DateTime? DispatchDate { get; set; }
            public string? Notes { get; set; }
        }

        [HttpGet("inbound-history")]
        public async Task<IActionResult> GetInboundHistory()
        {
            var siteIdClaim = User.FindFirst("SiteId")?.Value;
            int siteId = 1;
            if (!string.IsNullOrEmpty(siteIdClaim) && int.TryParse(siteIdClaim, out int parsedSiteId))
            {
                siteId = parsedSiteId;
            }

            // 1. Audit logs for Inbound
            var auditRecords = await _db.AuditLogs
                .Where(a => a.SiteId == siteId && (a.Screen.Contains("Inbound") || a.Action == "InboundReceiving"))
                .OrderByDescending(a => a.Timestamp)
                .Take(100)
                .ToListAsync();

            var list = new List<object>();
            var seenEpcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var a in auditRecords)
            {
                string detailStr = a.NewValue ?? "";
                var epcMatch = System.Text.RegularExpressions.Regex.Match(detailStr, @"EPC:\s*([^|]+)");
                if (epcMatch.Success)
                {
                    seenEpcs.Add(epcMatch.Groups[1].Value.Trim());
                }

                list.Add(new
                {
                    Id = a.Id,
                    Timestamp = a.Timestamp,
                    UserEmail = a.UserEmail,
                    Details = a.NewValue,
                    Screen = a.Screen,
                    Action = a.Action
                });
            }

            // 2. Fetch all inventory items (StripInventories) so Inbound Receiving and Inventory data match identically
            var strips = await _db.StripInventories
                .Include(s => s.Medicine)
                .Where(s => s.SiteId == siteId)
                .OrderByDescending(s => s.UpdatedAt)
                .ToListAsync();

            var tags = await _db.RfidTags
                .Where(t => t.SiteId == siteId)
                .ToDictionaryAsync(t => t.Epc, t => t, StringComparer.OrdinalIgnoreCase);

            foreach (var s in strips)
            {
                if (!seenEpcs.Contains(s.StripEpc))
                {
                    seenEpcs.Add(s.StripEpc);

                    string supplier = s.Medicine?.Manufacturer ?? "AgroFoods Ltd";
                    string remarks = "";
                    if (tags.TryGetValue(s.StripEpc, out var tag))
                    {
                        if (!string.IsNullOrEmpty(tag.Vendor)) supplier = tag.Vendor;
                        if (!string.IsNullOrEmpty(tag.Remarks)) remarks = tag.Remarks;
                    }

                    string grnNo = $"GRN-2026-{1000 + s.Id}";
                    if (remarks.Contains("GRN:"))
                    {
                        var m = System.Text.RegularExpressions.Regex.Match(remarks, @"GRN:\s*([^|]+)");
                        if (m.Success) grnNo = m.Groups[1].Value.Trim();
                    }

                    double truckTemp = s.CurrentLocationId.Contains("FREEZE") ? -18.0 : (s.CurrentLocationId.Contains("CHILL") ? 4.0 : 18.5);
                    int qty = s.Amount > 0 ? s.Amount : 25;
                    string loc = !string.IsNullOrEmpty(s.CurrentLocationId) ? s.CurrentLocationId : "CR3-AMB-C1-S3-C2";
                    string prodName = s.Medicine?.Name ?? "Food Product";
                    string batch = !string.IsNullOrEmpty(s.BatchNo) ? s.BatchNo : (s.Medicine?.BatchNumber ?? "B-FOOD-101");

                    string generatedDetails = $"GRN: {grnNo} | Supplier: {supplier} | Product: {prodName} | Batch: {batch} | Qty: {qty} | Temp: {truckTemp:F1}°C | Location: {loc} | EPC: {s.StripEpc}";

                    list.Add(new
                    {
                        Id = 10000 + s.Id,
                        Timestamp = s.UpdatedAt,
                        UserEmail = "System Inbound",
                        Details = generatedDetails,
                        Screen = "WMS Inbound Module",
                        Action = "InboundReceiving",
                        GrnNo = grnNo,
                        Supplier = supplier,
                        ProductName = prodName,
                        BatchNo = batch,
                        Quantity = qty,
                        TruckTemp = truckTemp,
                        TargetLocation = loc,
                        RfidEpc = s.StripEpc,
                        Status = s.Status == "Sold" ? "Dispatched" : "Received"
                    });
                }
            }

            return Ok(list);
        }

        [HttpPost("inbound")]
        public async Task<IActionResult> CreateInbound([FromBody] WmsInboundDto dto)
        {
            if (string.IsNullOrEmpty(dto.RfidEpc))
                return BadRequest(new { Message = "RFID EPC is required for Inbound Receiving" });

            var siteIdClaim = User.FindFirst("SiteId")?.Value;
            int siteId = 1;
            if (!string.IsNullOrEmpty(siteIdClaim) && int.TryParse(siteIdClaim, out int parsedSiteId))
            {
                siteId = parsedSiteId;
            }

            MedicineMaster? med = null;
            if (dto.ProductId > 0)
            {
                med = await _db.MedicineMasters.FindAsync(dto.ProductId);
            }
            if (med == null && !string.IsNullOrEmpty(dto.ProductName))
            {
                med = await _db.MedicineMasters.FirstOrDefaultAsync(m => m.Name == dto.ProductName && m.SiteId == siteId);
            }
            if (med == null)
            {
                med = await _db.MedicineMasters.FirstOrDefaultAsync(m => m.SiteId == siteId);
            }

            var expiryUtc = dto.ExpiryDate.HasValue 
                ? DateTime.SpecifyKind(dto.ExpiryDate.Value, DateTimeKind.Utc) 
                : DateTime.UtcNow.AddYears(1);

            // 1. Tag registry
            var rfidTag = await _db.RfidTags.FindAsync(dto.RfidEpc);
            if (rfidTag == null)
            {
                rfidTag = new RfidTag
                {
                    Epc = dto.RfidEpc,
                    TagType = "MedicineStrip",
                    Status = "In Stock",
                    CurrentLocationId = dto.TargetLocation ?? "",
                    Remarks = $"GRN: {dto.GrnNo} | Supplier: {dto.Supplier}",
                    ActivationDate = DateTime.UtcNow,
                    SiteId = siteId
                };
                _db.RfidTags.Add(rfidTag);
            }
            else
            {
                rfidTag.Status = "In Stock";
                rfidTag.CurrentLocationId = dto.TargetLocation ?? "";
                rfidTag.Remarks = $"GRN: {dto.GrnNo} | Supplier: {dto.Supplier}";
            }

            // 2. Strip / Food Bag Inventory
            var existingInventory = await _db.StripInventories.FirstOrDefaultAsync(s => s.StripEpc == dto.RfidEpc);
            if (existingInventory != null)
            {
                existingInventory.MedicineId = med != null ? med.Id : 1;
                existingInventory.Amount = dto.Quantity > 0 ? dto.Quantity : 25;
                existingInventory.BatchNo = dto.BatchNo ?? "";
                existingInventory.LotNo = dto.LotNo ?? "";
                existingInventory.ExpiryDate = expiryUtc;
                existingInventory.Status = "Produced";
                existingInventory.CurrentLocationId = dto.TargetLocation ?? "";
                existingInventory.UpdatedAt = DateTime.UtcNow;
            }
            else
            {
                var newInv = new StripInventory
                {
                    StripEpc = dto.RfidEpc,
                    MedicineId = med != null ? med.Id : 1,
                    Amount = dto.Quantity > 0 ? dto.Quantity : 25,
                    BatchNo = dto.BatchNo ?? "",
                    LotNo = dto.LotNo ?? "",
                    ExpiryDate = expiryUtc,
                    Status = "Produced",
                    CurrentLocationId = dto.TargetLocation ?? "",
                    UpdatedAt = DateTime.UtcNow,
                    SiteId = siteId
                };
                _db.StripInventories.Add(newInv);
            }

            // 3. Gate Transaction record
            var gateTx = new GateTransaction
            {
                DeviceId = "WMS-PORTAL",
                SiteId = siteId,
                Direction = "Inbound",
                Status = "Received",
                Timestamp = DateTime.UtcNow,
                EpcList = dto.RfidEpc
            };
            _db.GateTransactions.Add(gateTx);

            await _db.SaveChangesAsync();

            string email = User.Identity?.Name ?? "Admin";
            string logDesc = $"GRN: {dto.GrnNo} | Supplier: {dto.Supplier} | Product: {med?.Name ?? "Food Item"} | Batch: {dto.BatchNo} | Qty: {dto.Quantity} | Temp: {dto.TruckTemp}°C | Location: {dto.TargetLocation} | EPC: {dto.RfidEpc}";
            await AuditHelper.LogAsync(_db, email, "InboundReceiving", "strip_inventory", "", logDesc, "WMS Inbound Module");

            _ = _hub.Clients.All.SendAsync("ReceiveNotification", "inbound.received", new
            {
                Event = "inbound.received",
                Epc = dto.RfidEpc,
                GrnNo = dto.GrnNo,
                Product = med?.Name,
                Location = dto.TargetLocation,
                Message = $"Inbound received: {med?.Name} ({dto.Quantity} Bags) -> {dto.TargetLocation}"
            });

            return Ok(new { Message = "Inbound shipment received and RFID bound successfully", Epc = dto.RfidEpc, GrnNo = dto.GrnNo });
        }

        [HttpGet("outbound-history")]
        public async Task<IActionResult> GetOutboundHistory()
        {
            var siteIdClaim = User.FindFirst("SiteId")?.Value;
            int siteId = 1;
            if (!string.IsNullOrEmpty(siteIdClaim) && int.TryParse(siteIdClaim, out int parsedSiteId))
            {
                siteId = parsedSiteId;
            }

            var auditRecords = await _db.AuditLogs
                .Where(a => a.SiteId == siteId && (a.Screen.Contains("Outbound") || a.Action == "OutboundDispatch"))
                .OrderByDescending(a => a.Timestamp)
                .Take(100)
                .ToListAsync();

            var list = new List<object>();

            foreach (var a in auditRecords)
            {
                list.Add(new
                {
                    Id = a.Id,
                    Timestamp = a.Timestamp,
                    UserEmail = a.UserEmail,
                    Details = a.NewValue,
                    Screen = a.Screen,
                    Action = a.Action
                });
            }

            return Ok(list);
        }

        [HttpPost("outbound")]
        public async Task<IActionResult> CreateOutbound([FromBody] WmsOutboundDto dto)
        {
            if (string.IsNullOrEmpty(dto.SelectedItemEpc))
                return BadRequest(new { Message = "Stock Item EPC is required for Outbound Dispatch" });

            var siteIdClaim = User.FindFirst("SiteId")?.Value;
            int siteId = 1;
            if (!string.IsNullOrEmpty(siteIdClaim) && int.TryParse(siteIdClaim, out int parsedSiteId))
            {
                siteId = parsedSiteId;
            }

            var strip = await _db.StripInventories
                .Include(s => s.Medicine)
                .FirstOrDefaultAsync(s => s.StripEpc == dto.SelectedItemEpc);

            string prodName = "Food Product";
            string batchNo = "";
            if (strip != null)
            {
                strip.Status = "Sold";
                strip.CurrentLocationId = "Dispatched";
                strip.UpdatedAt = DateTime.UtcNow;
                prodName = strip.Medicine?.Name ?? "Food Product";
                batchNo = strip.BatchNo;
            }

            var tag = await _db.RfidTags.FindAsync(dto.SelectedItemEpc);
            if (tag != null)
            {
                tag.Status = "Sold";
                tag.CurrentLocationId = "Dispatched";
            }

            var gateTx = new GateTransaction
            {
                DeviceId = "WMS-PORTAL",
                SiteId = siteId,
                Direction = "Outbound",
                Status = "Dispatched",
                Timestamp = DateTime.UtcNow,
                EpcList = dto.SelectedItemEpc
            };
            _db.GateTransactions.Add(gateTx);

            await _db.SaveChangesAsync();

            string email = User.Identity?.Name ?? "Admin";
            string logDesc = $"DO: {dto.DoNumber} | Consignee: {dto.Customer} | Product: {prodName} | Batch: {batchNo} | Qty: {dto.Quantity} | Truck: {dto.TruckNo} | Seal: {dto.SealNo} | EPC: {dto.SelectedItemEpc}";
            await AuditHelper.LogAsync(_db, email, "OutboundDispatch", "strip_inventory", "", logDesc, "WMS Outbound Module");

            _ = _hub.Clients.All.SendAsync("ReceiveNotification", "outbound.dispatched", new
            {
                Event = "outbound.dispatched",
                Epc = dto.SelectedItemEpc,
                DoNumber = dto.DoNumber,
                Product = prodName,
                Customer = dto.Customer,
                Message = $"Outbound dispatched: {prodName} (DO: {dto.DoNumber}) to {dto.Customer}"
            });

            return Ok(new { Message = "Stock item dispatched and cold chain record committed successfully", Epc = dto.SelectedItemEpc, DoNumber = dto.DoNumber });
        }
    }
}

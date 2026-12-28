using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using SlitsWebApi.Hubs;
using SlitsWebApi.Models;

namespace SlitsWebApi.Services
{
    public class ScanProcessor : BackgroundService
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly IHubContext<NotificationHub> _hub;

        public ScanProcessor(IServiceProvider serviceProvider, IHubContext<NotificationHub> hub)
        {
            _serviceProvider = serviceProvider;
            _hub = hub;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            Console.WriteLine("ScanProcessor background service started.");
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ProcessPendingScansAsync();
                }
                catch (Exception ex)
                {
                    Console.WriteLine("Error in ScanProcessor: " + ex.Message);
                }

                // Poll every 5 seconds
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }

        private async Task ProcessPendingScansAsync()
        {
            using (var scope = _serviceProvider.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<SlitsDbContext>();

                // Fetch unprocessed scans globally (ignoring site HTTP-context filters)
                var pendingScans = await db.RawReaderScans
                    .IgnoreQueryFilters()
                    .Where(s => !s.IsProcessed)
                    .OrderBy(s => s.ScanTimestamp)
                    .Take(50)
                    .ToListAsync();

                if (pendingScans.Count == 0) return;

                Console.WriteLine($"ScanProcessor: Processing {pendingScans.Count} raw RFID scans...");

                foreach (var scan in pendingScans)
                {
                    // 1. Resolve Reader Mapping to location (ignoring filters)
                    var mapping = await db.FixedReaderMappings
                        .IgnoreQueryFilters()
                        .FirstOrDefaultAsync(m => m.ReaderId == scan.ReaderId
                                                && m.SiteId == scan.SiteId);

                    if (mapping == null)
                    {
                        Console.WriteLine($"ScanProcessor: No mapping found for Device={scan.DeviceId}, Reader/Antenna={scan.ReaderId}, Site={scan.SiteId}");
                        // Mark as processed anyway so we don't try processing it indefinitely
                        scan.IsProcessed = true;
                        scan.ProcessedAt = DateTime.UtcNow;
                        continue;
                    }

                    Console.WriteLine($"ScanProcessor: Resolved scanned EPC {scan.Epc} at Reader={scan.ReaderId} to Location={mapping.LocationCode}");

                    // Check if this tag was previously scanned and processed at the same reader and site
                    var lastProcessedScan = await db.RawReaderScans
                        .IgnoreQueryFilters()
                        .Where(s => s.Epc == scan.Epc
                                 && s.SiteId == scan.SiteId
                                 && s.ReaderId == scan.ReaderId
                                 && s.IsProcessed)
                        .OrderByDescending(s => s.ScanTimestamp)
                        .FirstOrDefaultAsync();

                    bool isReScannedAfter20Mins = lastProcessedScan != null
                        && (scan.ScanTimestamp - lastProcessedScan.ScanTimestamp) > TimeSpan.FromMinutes(20);

                    // 2. Resolve all hierarchical children recursively (ignoring filters)
                    var resolvedChildren = new List<string>();
                    await ResolveAllChildrenRecursivelyAsync(db, scan.Epc, resolvedChildren);

                    // Collect all EPCs to update location for: the scanned EPC itself + all its children
                    var epcsToUpdate = new List<string> { scan.Epc };
                    epcsToUpdate.AddRange(resolvedChildren);

                    // Update location on RfidTags (for Carton, Box, or Strip tags)
                    var tagsToUpdate = await db.RfidTags
                        .IgnoreQueryFilters()
                        .Where(t => epcsToUpdate.Contains(t.Epc))
                        .ToListAsync();
                    foreach (var tag in tagsToUpdate)
                    {
                        tag.CurrentLocationId = mapping.LocationCode;
                    }

                    // Update location on StripInventories
                    var stripsToUpdate = await db.StripInventories
                        .IgnoreQueryFilters()
                        .Where(s => epcsToUpdate.Contains(s.StripEpc))
                        .ToListAsync();

                    string locationToShow = mapping.LocationCode;

                    if (stripsToUpdate.Count > 0)
                    {
                        bool hasSoldInHierarchy = stripsToUpdate.Any(s => s.Status == "Sold");

                        if (isReScannedAfter20Mins && hasSoldInHierarchy)
                        {
                            locationToShow = "Checkout";
                        }

                        foreach (var strip in stripsToUpdate)
                        {
                            if (strip.Status == "Sold")
                            {
                                if (isReScannedAfter20Mins)
                                {
                                    if (strip.CurrentLocationId != "Checkout" && strip.CurrentLocationId != "Sold")
                                    {
                                        strip.CurrentLocationId = "Checkout";
                                    }
                                }
                            }
                            else
                            {
                                strip.CurrentLocationId = mapping.LocationCode;
                            }
                            strip.UpdatedAt = DateTime.UtcNow;
                        }
                    }

                    if (tagsToUpdate.Count > 0 || stripsToUpdate.Count > 0)
                    {
                        Console.WriteLine($"ScanProcessor: Updated location to {locationToShow} for {tagsToUpdate.Count} tags and {stripsToUpdate.Count} strips under parent/scanned EPC {scan.Epc}.");
                    }
                    else
                    {
                        Console.WriteLine($"ScanProcessor: No registered items found for scanned EPC {scan.Epc} (could be a location tag, unregistered box/carton, or new tag).");
                    }

                    // 3. Mark scan as processed
                    scan.IsProcessed = true;
                    scan.ProcessedAt = DateTime.UtcNow;

                    // 4. Send SignalR real-time notification
                    await _hub.Clients.All.SendAsync("ReceiveNotification", "reader.scan.processed", new
                    {
                        Event = "reader.scan.processed",
                        ScanId = scan.ScanId,
                        Epc = scan.Epc,
                        DeviceId = scan.DeviceId,
                        ReaderId = scan.ReaderId,
                        LocationCode = locationToShow,
                        ItemsUpdated = stripsToUpdate.Count + tagsToUpdate.Count,
                        Timestamp = scan.ScanTimestamp
                    });
                }

                await db.SaveChangesAsync();

                // Trigger UI refresh
                await _hub.Clients.All.SendAsync("ReceiveNotification", "dashboard.refresh", new { Event = "dashboard.refresh" });
            }
        }

        private async Task ResolveAllChildrenRecursivelyAsync(SlitsDbContext db, string parentEpc, List<string> childEpcs)
        {
            var children = await db.InventoryHierarchies
                .IgnoreQueryFilters()
                .Where(h => h.ParentEpc == parentEpc)
                .ToListAsync();

            foreach (var child in children)
            {
                if (!childEpcs.Contains(child.ChildEpc))
                {
                    childEpcs.Add(child.ChildEpc);
                    await ResolveAllChildrenRecursivelyAsync(db, child.ChildEpc, childEpcs);
                }
            }
        }
    }
}

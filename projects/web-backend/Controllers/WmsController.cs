using Microsoft.AspNetCore.Mvc;
using SlitsWebApi.Models;
using SlitsWebApi.Services;
using System;
using System.Linq;

namespace SlitsWebApi.Controllers
{
    /// <summary>
    /// Ported GreaterWMS (Python/Django) modules exposed as .NET 8 REST APIs:
    /// ASN (Inbound), DN (Outbound + FEFO Smart Allocation), Stock Buckets, Goods Master,
    /// Bins/Racks, Cycle Counts, Returns, Suppliers, Customers, Drivers, Staff, and Capital.
    /// </summary>
    [ApiController]
    [Route("api/trident/wms")]
    public class WmsController : ControllerBase
    {
        private readonly TridentDataStore _store;

        public WmsController(TridentDataStore store)
        {
            _store = store;
        }

        // ============ ASN (INBOUND 1 -> 5) ============
        [HttpGet("asn")]
        public IActionResult GetAsns() => _store.LockExec(() => Ok(_store.Asns.OrderByDescending(a => a.CreateTime).ToList()));

        [HttpPost("asn")]
        public IActionResult CreateAsn([FromBody] WmsAsn asn)
        {
            return _store.LockExec(() =>
            {
                asn.Id = _store.NextId();
                asn.AsnCode = string.IsNullOrWhiteSpace(asn.AsnCode) ? $"ASN{DateTime.UtcNow:yyyyMMdd}{asn.Id % 1000:000}" : asn.AsnCode;
                asn.AsnStatus = 1;
                asn.StatusLabel = "Created";
                asn.CreateTime = DateTime.UtcNow;
                asn.UpdateTime = DateTime.UtcNow;
                _store.Asns.Insert(0, asn);
                return Ok(asn);
            });
        }

        [HttpPost("asn/{id}/advance")]
        public IActionResult AdvanceAsn(int id)
        {
            return _store.LockExec(() =>
            {
                var asn = _store.Asns.FirstOrDefault(a => a.Id == id);
                if (asn == null) return NotFound();
                if (asn.AsnStatus < 5) asn.AsnStatus++;
                asn.StatusLabel = asn.AsnStatus switch
                {
                    1 => "Created",
                    2 => "Pre-Load / Arrived",
                    3 => "Pre-Sort / Unloaded",
                    4 => "Sorted / Received",
                    5 => "Completed",
                    _ => "Completed"
                };
                asn.UpdateTime = DateTime.UtcNow;

                // Mirror GreaterWMS stock bucket transitions
                if (asn.AsnStatus == 4)
                {
                    asn.ReceivedQty = asn.ExpectedQty;
                    var existing = _store.Stocks.FirstOrDefault(s => s.GoodsCode == asn.GoodsCode && s.BatchNo == asn.BatchNo);
                    if (existing != null)
                    {
                        existing.OnhandStock += asn.ExpectedQty;
                        existing.CanOrderStock += asn.ExpectedQty;
                        existing.SortedStock += asn.ExpectedQty;
                    }
                    else
                    {
                        var room = asn.TargetBin.Length >= 4 ? asn.TargetBin.Substring(0, 4) : "C-01";
                        _store.Stocks.Insert(0, new WmsStock
                        {
                            Id = _store.NextId(),
                            PalletId = $"TRD{78500 + (asn.Id % 499)}",
                            GoodsCode = asn.GoodsCode,
                            GoodsDesc = asn.GoodsDesc,
                            GoodsClass = "Fresh Fruit",
                            BatchNo = asn.BatchNo,
                            BinName = asn.TargetBin,
                            RoomCode = room,
                            ExpiryDate = asn.ExpiryDate,
                            ReceivedDate = DateTime.UtcNow,
                            OnhandStock = asn.ExpectedQty,
                            CanOrderStock = asn.ExpectedQty,
                            SortedStock = asn.ExpectedQty,
                            Supplier = asn.Supplier,
                            RfidEpc = $"E28011B0A5020069{asn.Id:00000000}"
                        });
                    }
                }
                return Ok(asn);
            });
        }

        // ============ DN (OUTBOUND 1 -> 6 WITH FEFO) ============
        [HttpGet("dn")]
        public IActionResult GetDns() => _store.LockExec(() => Ok(_store.Dns.OrderByDescending(d => d.CreateTime).ToList()));

        [HttpPost("dn")]
        public IActionResult CreateDn([FromBody] WmsDn dn)
        {
            return _store.LockExec(() =>
            {
                dn.Id = _store.NextId();
                dn.DnCode = string.IsNullOrWhiteSpace(dn.DnCode) ? $"DN{DateTime.UtcNow:yyyyMMdd}{dn.Id % 1000:000}" : dn.DnCode;
                dn.DnStatus = 1;
                dn.StatusLabel = "Order Created";
                dn.AllocationMethod = "FEFO";
                dn.CreateTime = DateTime.UtcNow;
                dn.UpdateTime = DateTime.UtcNow;
                _store.Dns.Insert(0, dn);
                return Ok(dn);
            });
        }

        [HttpPost("dn/{id}/advance")]
        public IActionResult AdvanceDn(int id)
        {
            return _store.LockExec(() =>
            {
                var dn = _store.Dns.FirstOrDefault(d => d.Id == id);
                if (dn == null) return NotFound();
                if (dn.DnStatus < 6) dn.DnStatus++;
                dn.StatusLabel = dn.DnStatus switch
                {
                    1 => "Order Created",
                    2 => "Confirmed (FEFO)",
                    3 => "Wave Picking",
                    4 => "Picked",
                    5 => "Dispatched",
                    6 => "POD Completed",
                    _ => "POD Completed"
                };
                dn.UpdateTime = DateTime.UtcNow;

                // Smart FEFO Allocation on Confirm (Status 2)
                if (dn.DnStatus == 2)
                {
                    var fefoStock = _store.Stocks
                        .Where(s => (s.GoodsCode == dn.GoodsCode || s.GoodsDesc == dn.GoodsDesc) && s.CanOrderStock > 0)
                        .OrderBy(s => s.ExpiryDate)
                        .FirstOrDefault();

                    if (fefoStock != null)
                    {
                        dn.AllocatedBatch = fefoStock.BatchNo;
                        dn.AllocatedBin = fefoStock.BinName;
                        dn.AllocatedExpiry = fefoStock.ExpiryDate;
                        int alloc = Math.Min(dn.OrderedQty, fefoStock.CanOrderStock);
                        fefoStock.CanOrderStock -= alloc;
                        fefoStock.OrderedStock += alloc;
                        fefoStock.DnStock += alloc;
                        dn.BackOrderLabel = alloc < dn.OrderedQty;
                    }
                    else
                    {
                        dn.BackOrderLabel = true;
                    }
                }
                else if (dn.DnStatus == 3) // Wave Picking
                {
                    var s = _store.Stocks.FirstOrDefault(x => x.BatchNo == dn.AllocatedBatch);
                    if (s != null)
                    {
                        int mv = Math.Min(dn.OrderedQty, s.OrderedStock);
                        s.OrderedStock -= mv;
                        s.PickStock += mv;
                    }
                }
                else if (dn.DnStatus == 4) // Picked
                {
                    dn.PickedQty = dn.OrderedQty;
                    var s = _store.Stocks.FirstOrDefault(x => x.BatchNo == dn.AllocatedBatch);
                    if (s != null)
                    {
                        int mv = Math.Min(dn.OrderedQty, s.PickStock);
                        s.PickStock -= mv;
                        s.PickedStock += mv;
                    }
                }
                else if (dn.DnStatus == 5) // Dispatched
                {
                    var s = _store.Stocks.FirstOrDefault(x => x.BatchNo == dn.AllocatedBatch);
                    if (s != null)
                    {
                        s.PickedStock = Math.Max(0, s.PickedStock - dn.OrderedQty);
                        s.OnhandStock = Math.Max(0, s.OnhandStock - dn.OrderedQty);
                        s.DnStock = Math.Max(0, s.DnStock - dn.OrderedQty);
                    }
                }

                return Ok(dn);
            });
        }

        // ============ STOCK (FEFO SORTED) ============
        [HttpGet("stock")]
        public IActionResult GetStock() => _store.LockExec(() => Ok(_store.Stocks.OrderBy(s => s.ExpiryDate).ToList()));

        // ============ GOODS MASTER ============
        [HttpGet("goods")]
        public IActionResult GetGoods() => _store.LockExec(() => Ok(_store.Goods));

        [HttpPost("goods")]
        public IActionResult CreateGoods([FromBody] WmsGoods item)
        {
            return _store.LockExec(() =>
            {
                item.Id = _store.NextId();
                _store.Goods.Add(item);
                return Ok(item);
            });
        }

        // ============ BINS / RACKS ============
        [HttpGet("bins")]
        public IActionResult GetBins() => _store.LockExec(() => Ok(_store.Bins));

        [HttpPost("bins")]
        public IActionResult CreateBin([FromBody] WmsBin bin)
        {
            return _store.LockExec(() =>
            {
                bin.Id = _store.NextId();
                _store.Bins.Add(bin);
                return Ok(bin);
            });
        }

        // ============ CYCLE COUNT ============
        [HttpGet("cycle-counts")]
        public IActionResult GetCycleCounts() => _store.LockExec(() => Ok(_store.CycleCounts.OrderByDescending(c => c.CountDate).ToList()));

        [HttpPost("cycle-counts/{id}/reconcile")]
        public IActionResult ReconcileCycleCount(int id)
        {
            return _store.LockExec(() =>
            {
                var cc = _store.CycleCounts.FirstOrDefault(c => c.Id == id);
                if (cc == null) return NotFound();
                cc.Status = "Reconciled";
                var stock = _store.Stocks.FirstOrDefault(s => s.BinName == cc.BinName && s.GoodsCode == cc.GoodsCode);
                if (stock != null)
                {
                    stock.OnhandStock = cc.PhysicalQty;
                    stock.CanOrderStock = Math.Max(0, cc.PhysicalQty - stock.OrderedStock - stock.PickStock - stock.PickedStock - stock.HoldStock);
                }
                return Ok(cc);
            });
        }

        // ============ RETURNS ============
        [HttpGet("returns")]
        public IActionResult GetReturns() => _store.LockExec(() => Ok(_store.Returns.OrderByDescending(r => r.CreateTime).ToList()));

        [HttpPost("returns/{id}/status")]
        public IActionResult UpdateReturnStatus(int id, [FromBody] string status)
        {
            return _store.LockExec(() =>
            {
                var r = _store.Returns.FirstOrDefault(x => x.Id == id);
                if (r == null) return NotFound();
                r.Status = status;
                return Ok(r);
            });
        }

        // ============ MASTER DATA ============
        [HttpGet("masters")]
        public IActionResult GetMasters()
        {
            return _store.LockExec(() => Ok(new
            {
                goods = _store.Goods,
                suppliers = _store.Suppliers,
                customers = _store.Customers,
                drivers = _store.Drivers,
                staff = _store.Staff,
                capitals = _store.Capitals
            }));
        }

        [HttpPost("suppliers")]
        public IActionResult AddSupplier([FromBody] WmsSupplier s)
        {
            return _store.LockExec(() => { s.Id = _store.NextId(); _store.Suppliers.Add(s); return Ok(s); });
        }

        [HttpPost("customers")]
        public IActionResult AddCustomer([FromBody] WmsCustomer c)
        {
            return _store.LockExec(() => { c.Id = _store.NextId(); _store.Customers.Add(c); return Ok(c); });
        }

        [HttpPost("drivers")]
        public IActionResult AddDriver([FromBody] WmsDriver d)
        {
            return _store.LockExec(() => { d.Id = _store.NextId(); _store.Drivers.Add(d); return Ok(d); });
        }
    }
}

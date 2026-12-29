using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SlitsWebApi.Models
{
    public interface ISiteScoped
    {
        public int SiteId { get; set; }
    }

    public class Site
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public string Name { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    public class User : ISiteScoped
    {
        [Key]
        public int Id { get; set; }
        
        [Required]
        [EmailAddress]
        public string Email { get; set; } = string.Empty;
        
        [Required]
        public string PasswordHash { get; set; } = string.Empty;
        
        public string UserName { get; set; } = string.Empty;
        
        public int SiteId { get; set; }
        
        [ForeignKey("SiteId")]
        public virtual Site? Site { get; set; }
        
        public int RoleId { get; set; }
        
        [ForeignKey("RoleId")]
        public virtual Role? Role { get; set; }
    }

    public class Role
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.None)]
        public int Id { get; set; }
        
        [Required]
        public string Name { get; set; } = string.Empty;
    }

    public class RfidTag : ISiteScoped
    {
        [Key]
        public string Epc { get; set; } = string.Empty;
        
        [Required]
        public string TagType { get; set; } = string.Empty; // MedicineStrip, InnerBox, MasterCarton, ShelfLocation, GateLocation, RetailLocation
        
        public string Manufacturer { get; set; } = string.Empty;
        public string Vendor { get; set; } = string.Empty;
        public string MemoryBank { get; set; } = string.Empty;
        
        [Required]
        public string Status { get; set; } = string.Empty; // Available, Assigned, Damaged, Retired
        
        public DateTime ActivationDate { get; set; } = DateTime.UtcNow;
        public string Remarks { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public string CurrentLocationId { get; set; } = string.Empty;

        public int SiteId { get; set; }
        
        [ForeignKey("SiteId")]
        public virtual Site? Site { get; set; }
    }

    public class MedicineMaster : ISiteScoped
    {
        [Key]
        public int Id { get; set; }
        
        [Required]
        public string Name { get; set; } = string.Empty;
        
        [Required]
        public string SKU { get; set; } = string.Empty;
        
        public string BatchNumber { get; set; } = string.Empty;
        public string LotNumber { get; set; } = string.Empty;
        public DateTime ExpiryDate { get; set; }
        public string Manufacturer { get; set; } = string.Empty;
        public decimal MRP { get; set; }
        public string Description { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public int SiteId { get; set; }
        
        [ForeignKey("SiteId")]
        public virtual Site? Site { get; set; }
    }

    public class StripInventory : ISiteScoped
    {
        [Key]
        public int Id { get; set; }
        
        [Required]
        public string StripEpc { get; set; } = string.Empty;
        
        public int Amount { get; set; } // Amount of medicine inside the strip
        
        public int MedicineId { get; set; }
        
        [ForeignKey("MedicineId")]
        public virtual MedicineMaster? Medicine { get; set; }
        
        public string BatchNo { get; set; } = string.Empty;
        public string LotNo { get; set; } = string.Empty;
        public DateTime ExpiryDate { get; set; }
        
        [Required]
        public string Status { get; set; } = "Produced"; // Produced, Stored, Sold, Damaged, Returned
        
        public string CurrentLocationId { get; set; } = string.Empty; // e.g. Warehouse location code or Gate/POS ID
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        public int SiteId { get; set; }
        
        [ForeignKey("SiteId")]
        public virtual Site? Site { get; set; }
    }

    public class InventoryHierarchy : ISiteScoped
    {
        [Key]
        public int Id { get; set; }
        
        [Required]
        public string ParentEpc { get; set; } = string.Empty; // e.g., Box EPC or Master Carton EPC
        
        [Required]
        public string ChildEpc { get; set; } = string.Empty; // e.g., Strip EPC or Box EPC
        
        [Required]
        public string Level { get; set; } = string.Empty; // STRIP (meaning child is STRIP), BOX (meaning child is BOX)
        
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public int SiteId { get; set; }
        
        [ForeignKey("SiteId")]
        public virtual Site? Site { get; set; }
    }

    public class WarehouseLocation : ISiteScoped
    {
        [Key]
        public int Id { get; set; }
        
        [Required]
        public string LocationCode { get; set; } = string.Empty; // e.g. GW-A15-RB-S3-C1
        
        [Required]
        public string Warehouse { get; set; } = string.Empty;
        public string Aisle { get; set; } = string.Empty;
        public string Row { get; set; } = string.Empty;
        public string Shelf { get; set; } = string.Empty;
        public string Compartment { get; set; } = string.Empty;
        
        [Required]
        public string RfidEpc { get; set; } = string.Empty; // The location's own RFID Tag EPC
        
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public int SiteId { get; set; }
        
        [ForeignKey("SiteId")]
        public virtual Site? Site { get; set; }
    }

    public class LocationTagHistory : ISiteScoped
    {
        [Key]
        public int Id { get; set; }
        
        public int LocationId { get; set; }
        public string LocationCode { get; set; } = string.Empty;
        public string OldEpc { get; set; } = string.Empty;
        public string NewEpc { get; set; } = string.Empty;
        public string ReplacedBy { get; set; } = string.Empty; // User email
        public DateTime ReplacedAt { get; set; } = DateTime.UtcNow;

        public int SiteId { get; set; }
        
        [ForeignKey("SiteId")]
        public virtual Site? Site { get; set; }
    }

    public class ReaderEvent : ISiteScoped
    {
        [Key]
        public int Id { get; set; }
        
        public string DeviceId { get; set; } = string.Empty;
        public string ReaderId { get; set; } = string.Empty;
        
        public int SiteId { get; set; }
        
        [ForeignKey("SiteId")]
        public virtual Site? Site { get; set; }
        
        public Guid ScanId { get; set; }
        
        [Required]
        public string Epc { get; set; } = string.Empty;
        public double Rssi { get; set; }
        public DateTime ScanTimestamp { get; set; }
        public string Type { get; set; } = "Reader";
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    public class GateTransaction : ISiteScoped
    {
        [Key]
        public int Id { get; set; }
        
        public string DeviceId { get; set; } = string.Empty;
        
        public int SiteId { get; set; }
        
        [ForeignKey("SiteId")]
        public virtual Site? Site { get; set; }
        
        public string Direction { get; set; } = string.Empty; // Inbound, Outbound
        public string Status { get; set; } = string.Empty; // Processed, In Stock, Dispatched
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
        public string EpcList { get; set; } = string.Empty; // Comma separated list of scanned EPCs
    }

    public class SalesTransaction : ISiteScoped
    {
        [Key]
        public int Id { get; set; }
        
        [Required]
        public string StripEpc { get; set; } = string.Empty;
        public decimal Price { get; set; }
        public DateTime SoldAt { get; set; } = DateTime.UtcNow;
        public string CashierEmail { get; set; } = string.Empty;

        public int SiteId { get; set; }
        
        [ForeignKey("SiteId")]
        public virtual Site? Site { get; set; }
    }

    public class ReplenishmentAlert : ISiteScoped
    {
        [Key]
        public int Id { get; set; }
        
        [Required]
        public string ParentEpc { get; set; } = string.Empty; // Box EPC which triggered it
        
        public int CurrentQty { get; set; }
        public int Threshold { get; set; }
        public string AlertMessage { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public bool IsResolved { get; set; } = false;

        public int SiteId { get; set; }
        
        [ForeignKey("SiteId")]
        public virtual Site? Site { get; set; }
    }

    public class AuditLog : ISiteScoped
    {
        [Key]
        public int Id { get; set; }
        
        [Required]
        public string UserEmail { get; set; } = string.Empty;
        
        [Required]
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
        
        [Required]
        public string Action { get; set; } = string.Empty; // e.g., Insert, Update, Delete
        
        public string TableName { get; set; } = string.Empty;
        public string OldValue { get; set; } = string.Empty;
        public string NewValue { get; set; } = string.Empty;
        public string Screen { get; set; } = string.Empty;

        public int SiteId { get; set; }
        
        [ForeignKey("SiteId")]
        public virtual Site? Site { get; set; }
    }

    public class FixedReaderMapping : ISiteScoped
    {
        [Key]
        public int Id { get; set; }
        
        [Required]
        public string DeviceId { get; set; } = string.Empty;
        
        public string ReaderId { get; set; } = string.Empty; // Antenna ID / Reader ID
        
        public string LocationCode { get; set; } = string.Empty; // physical location e.g. GW-A15-RB-S3-C1 (optional for handhelds)
        
        public string ReaderType { get; set; } = "Fixed"; // "Fixed" or "Handheld"
        
        public string Description { get; set; } = string.Empty;
        
        public int SiteId { get; set; }
        
        [ForeignKey("SiteId")]
        public virtual Site? Site { get; set; }
    }

    public class RawReaderScan : ISiteScoped
    {
        [Key]
        public int Id { get; set; }
        
        [Required]
        public string DeviceId { get; set; } = string.Empty;
        
        [Required]
        public string ReaderId { get; set; } = string.Empty;
        
        public int SiteId { get; set; }
        
        [ForeignKey("SiteId")]
        public virtual Site? Site { get; set; }
        
        public Guid ScanId { get; set; }
        
        [Required]
        public string Epc { get; set; } = string.Empty;
        public double Rssi { get; set; }
        public DateTime ScanTimestamp { get; set; }
        public string Type { get; set; } = "Reader";
        
        public bool IsProcessed { get; set; } = false;
        public DateTime? ProcessedAt { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}

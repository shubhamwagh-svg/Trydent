using System;

namespace AssetTrackingRfid
{
    public class ScanPayload
    {
        public string DeviceId { get; set; }
        public string TagEpc { get; set; }
        public string Rssi { get; set; }
        public DateTime Timestamp { get; set; }
        // Equipment name resolved from the equipmentnumberbyrfid API
        public string EquipmentName { get; set; }
    }

    public class EquipmentPayload
    {
        public string DeviceId { get; set; }
        public string TagEpc { get; set; }
        public string AssetNumber { get; set; }
        public string Name { get; set; }
        public string AssetType { get; set; }
        public string AssetCost { get; set; }
        public string Barcode { get; set; }
        public byte[] Photo { get; set; }
        public DateTime Timestamp { get; set; }
    }
}

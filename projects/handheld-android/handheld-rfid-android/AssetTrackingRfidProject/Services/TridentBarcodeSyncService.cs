using System;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace AssetTrackingRfidProject.Services
{
    /// <summary>
    /// Handheld Device Barcode Sync Service for Trident One WMS.
    /// Executes inbound barcode scanning directly on the Android Handheld Reader:
    ///   1. Scan Gate Barcode sticker attached at inbound gate (e.g. GT-BC-2026-103)
    ///   2. Scan Pallet Barcode sticker attached to the pallet (e.g. TRD78512)
    ///   3. Calls .NET 8 Web API (/api/trident/erp/handheld-map) to bind them together
    /// The Web App displays the synced status in real time without exposing scanner inputs.
    /// </summary>
    public class TridentBarcodeSyncService
    {
        private readonly HttpClient _http;
        private readonly string _baseUrl;

        public TridentBarcodeSyncService(string apiBaseUrl = "http://localhost:5000/api/trident")
        {
            _baseUrl = apiBaseUrl.TrimEnd('/');
            _http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        }

        public async Task<string> GetPendingGateStickersAsync()
        {
            var resp = await _http.GetAsync($"{_baseUrl}/erp/gate-stickers");
            resp.EnsureSuccessStatusCode();
            return await resp.Content.ReadAsStringAsync();
        }

        public async Task<(bool Success, string ResponseBody)> MapGateBarcodeToPalletAsync(
            string gateBarcode,
            string palletBarcode,
            string operatorName = "Handheld Operator",
            string rfidEpc = "")
        {
            var payload = $"{{\"gateBarcode\":\"{Escape(gateBarcode)}\",\"palletBarcode\":\"{Escape(palletBarcode)}\",\"operatorName\":\"{Escape(operatorName)}\",\"rfidEpc\":\"{Escape(rfidEpc)}\"}}";
            var content = new StringContent(payload, Encoding.UTF8, "application/json");
            var resp = await _http.PostAsync($"{_baseUrl}/erp/handheld-map", content);
            var body = await resp.Content.ReadAsStringAsync();
            return (resp.IsSuccessStatusCode, body);
        }

        public async Task<(bool Success, string ResponseBody)> ConfirmForkliftPutawayAsync(
            string palletBarcode,
            string locationBarcode,
            string forkliftId = "FL-01",
            string operatorName = "Forklift Operator")
        {
            var payload = $"{{\"palletBarcode\":\"{Escape(palletBarcode)}\",\"locationBarcode\":\"{Escape(locationBarcode)}\",\"forkliftId\":\"{Escape(forkliftId)}\",\"operatorName\":\"{Escape(operatorName)}\"}}";
            var content = new StringContent(payload, Encoding.UTF8, "application/json");
            var resp = await _http.PostAsync($"{_baseUrl}/erp/forklift-putaway", content);
            var body = await resp.Content.ReadAsStringAsync();
            return (resp.IsSuccessStatusCode, body);
        }

        private static string Escape(string s) => (s ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}

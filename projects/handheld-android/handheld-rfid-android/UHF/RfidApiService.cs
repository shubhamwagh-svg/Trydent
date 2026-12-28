using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
// using Xamarin.Android.Net;   // Removed to avoid assembly resolution issues at startup

namespace demo_uhf_uart
{
    public class RfidApiService
    {
        // Basic HttpClient initialization
        private static readonly HttpClient _client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };

        static RfidApiService()
        {
            // Bypass SSL validation for localhost/development APIs
            System.Net.ServicePointManager.ServerCertificateValidationCallback = delegate { return true; };
        }

        public string Token { get; set; }
        public string SiteId { get; set; }

        private readonly string _apiUrl =
            "https://api.prosperassettracking.com/api/rfid/ingest";

        public async Task<string> GetReaderIdAsync(string siteId, string apiScanMode)
        {
            try
            {
                string url = $"https://api.prosperassettracking.com/api/rfid/readerlist?siteId={Uri.EscapeDataString(siteId)}&scanMode={Uri.EscapeDataString(apiScanMode)}";
                var request = new HttpRequestMessage(HttpMethod.Get, url);

                // Token is not required for this API endpoint
                HttpResponseMessage response = await _client.SendAsync(request);

                if (response.IsSuccessStatusCode)
                {
                    string responseBody = await response.Content.ReadAsStringAsync();
                    var readers = JsonConvert.DeserializeObject<List<ReaderDto>>(responseBody);

                    if (readers != null && readers.Count > 0)
                    {
                        return readers[0].ReaderId;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("Error fetching reader list: " + ex.Message);
            }

            return null;
        }

        public class ApiRequestDto
        {
            public string DeviceId { get; set; }
            public string ReaderId { get; set; }
            public string SiteId { get; set; }
            public string ScanMode { get; set; }
            public List<EventDto> Events { get; set; }
        }

        public class EventDto
        {
            public Guid ScanId { get; set; }
            public string Epc { get; set; }
            public double Rssi { get; set; }
            public DateTime Timestamp { get; set; }
        }

        public class EquipmentImportDto
        {
            public string
                siteId
            { get; set; }
            public List<EquipmentRowDto> rows { get; set; }
        }

        public class EquipmentRowDto
        {
            public string RfidTag { get; set; }
            [JsonProperty("AssetNumber ")]
            public string AssetNumber { get; set; }
            public string EquipmentName { get; set; }
            public string EquipmentType { get; set; }
            public string site { get; set; }
            public string cost { get; set; }
            public string imageUrl { get; set; }
        }

        // --- Login DTO ---
        public class LoginRequest
        {
            public string email { get; set; }
            public string password { get; set; }
        }

        public class LoginResponse
        {
            public string message { get; set; }
            public string token { get; set; }
            public UserDto user { get; set; }
        }

        public class UserDto
        {
            public string userId { get; set; }
            public string userName { get; set; }
            public string email { get; set; }
            public string siteId { get; set; }
            public string roleId { get; set; }
            public string roleName { get; set; }
        }

        public class ReaderDto
        {
            [JsonProperty("readerId")]
            public string ReaderId { get; set; }

            [JsonProperty("name")]
            public string Name { get; set; }

            [JsonProperty("direction")]
            public string Direction { get; set; }

            [JsonProperty("siteId")]
            public string SiteId { get; set; }
        }

        // DTO for the response from /api/rfid/equipmentnumberbyrfid
        public class EquipmentByRfidDto
        {
            [JsonProperty("equipmentName")]
            public string EquipmentName { get; set; }

            [JsonProperty("assetNumber")]
            public string AssetNumber { get; set; }

            [JsonProperty("rfidTag")]
            public string RfidTag { get; set; }
        }

        public void Logout()
        {
            this.Token = null;
            this.SiteId = null;
        }

        /// <summary>
        /// Calls the equipmentnumberbyrfid API with a scanned RFID tag
        /// and returns the equipment name, or null if not found.
        /// </summary>
        public async Task<EquipmentByRfidDto> GetEquipmentByRfidAsync(string rfidTag)
        {
            try
            {
                string url = $"https://api.prosperassettracking.com/api/rfid/equipmentnumberbyrfid/{Uri.EscapeDataString(rfidTag)}";
                var request = new HttpRequestMessage(HttpMethod.Get, url);

                if (!string.IsNullOrEmpty(Token))
                    request.Headers.Authorization =
                        new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", Token);

                HttpResponseMessage response = await _client.SendAsync(request);

                if (response.IsSuccessStatusCode)
                {
                    string responseBody = await response.Content.ReadAsStringAsync();

                    var equipmentList = JsonConvert.DeserializeObject<List<EquipmentByRfidDto>>(responseBody);

                    return equipmentList?.FirstOrDefault();
                }
                else
                {
                    string errorBody = await response.Content.ReadAsStringAsync();
                    Console.WriteLine($"GetEquipmentByRfid API error {(int)response.StatusCode}: {errorBody}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("GetEquipmentByRfid Exception: " + ex.Message);
            }
            return null;
        }

        public async Task<bool> LoginAsync(string email, string password)
        {
            try
            {
                string url = "https://api.prosperassettracking.com/api/admin/users/login";
                var loginReq = new LoginRequest { email = email, password = password };
                string jsonString = JsonConvert.SerializeObject(loginReq);
                var content = new StringContent(jsonString, Encoding.UTF8, "application/json");

                HttpResponseMessage response = await _client.PostAsync(url, content);

                if (response.IsSuccessStatusCode)
                {
                    string responseBody = await response.Content.ReadAsStringAsync();
                    var loginRes = JsonConvert.DeserializeObject<LoginResponse>(responseBody);
                    if (loginRes != null && loginRes.user != null)
                    {
                        this.Token = loginRes.token;
                        this.SiteId = loginRes.user.siteId;
                        return true;
                    }
                }
                return false;
            }
            catch (Exception ex)
            {
                Console.WriteLine("Login Exception: " + ex.Message);
                return false;
            }
        }

        public async Task<bool> ImportEquipmentAsync(EquipmentImportDto importDto)
        {
            try
            {
                string url = "https://api.prosperassettracking.com/api/Equipment/import-csv";
                string jsonString = JsonConvert.SerializeObject(importDto);
                var content = new StringContent(jsonString, Encoding.UTF8, "application/json");

                HttpResponseMessage response = await _client.PostAsync(url, content);

                if (response.IsSuccessStatusCode)
                    return true;

                string responseBody = await response.Content.ReadAsStringAsync();
                Console.WriteLine($"Import API Error: {(int)response.StatusCode}");
                Console.WriteLine(responseBody);

                return false;
            }
            catch (Exception ex)
            {
                Console.WriteLine("Exception while calling Import API: " + ex);
                return false;
            }
        }

        public async Task<bool> UploadBatchAsync(List<ScanPayload> payloads, string scanMode = "Check Out")
        {
            if (payloads == null || payloads.Count == 0) return true;

            try
            {
                // Process in batches of 25
                for (int i = 0; i < payloads.Count; i += 25)
                {
                    var currentBatch = payloads.GetRange(i, Math.Min(25, payloads.Count - i));
                    var events = new List<EventDto>();

                    foreach (var payload in currentBatch)
                    {
                        double rssiValue;
                        if (!double.TryParse(payload.Rssi, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out rssiValue))
                        {
                            rssiValue = 0;
                        }

                        events.Add(new EventDto
                        {
                            ScanId = Guid.NewGuid(),
                            Epc = payload.TagEpc,
                            Rssi = rssiValue,
                            Timestamp = payload.Timestamp
                        });
                    }

                    string apiScanMode = string.Equals(scanMode, "Live Scanning (Check-Out)", StringComparison.OrdinalIgnoreCase) ? "Entry" :
                                         string.Equals(scanMode, "Live Scanning (Check-In)", StringComparison.OrdinalIgnoreCase) ? "Exit" : scanMode;

                    string readerId = await GetReaderIdAsync(SiteId, apiScanMode);
                    if (string.IsNullOrEmpty(readerId))
                    {
                        Console.WriteLine($"Skipping batch upload: No reader found for Site:{SiteId} and Mode:{apiScanMode}");
                        continue;
                    }

                    var apiRequest = new ApiRequestDto
                    {
                        DeviceId = payloads[0].DeviceId,
                        ReaderId = readerId,
                        SiteId = SiteId,
                        ScanMode = apiScanMode,
                        Events = events
                    };

                    string jsonString = JsonConvert.SerializeObject(apiRequest);
                    var request = new HttpRequestMessage(HttpMethod.Post, _apiUrl);
                    request.Content = new StringContent(jsonString, Encoding.UTF8, "application/json");

                    if (!string.IsNullOrEmpty(Token))
                        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", Token);

                    HttpResponseMessage response = await _client.SendAsync(request);

                    if (!response.IsSuccessStatusCode)
                    {
                        string responseBody = await response.Content.ReadAsStringAsync();
                        Console.WriteLine($"API Batch Error: {(int)response.StatusCode}");
                        Console.WriteLine(responseBody);
                        // Continue to next batch even if one fails
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine("Exception while calling API Batch: " + ex);
                return false;
            }
        }

        public async Task<bool> UploadScanAsync(ScanPayload payload, string scanMode = "Check Out")
        {
            try
            {
                double rssiValue;

                if (!double.TryParse(
                        payload.Rssi,
                        System.Globalization.NumberStyles.Any,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out rssiValue))
                {
                    rssiValue = 0;
                }

                string apiScanMode = string.Equals(scanMode, "Live Scanning (Check-Out)", StringComparison.OrdinalIgnoreCase) ? "Entry" :
                                         string.Equals(scanMode, "Live Scanning (Check-In)", StringComparison.OrdinalIgnoreCase) ? "Exit" : scanMode;

                string readerId = await GetReaderIdAsync(SiteId, apiScanMode);
                if (string.IsNullOrEmpty(readerId))
                {
                    Console.WriteLine($"Skipping upload: No reader found for Site:{SiteId} and Mode:{apiScanMode}");
                    return false;
                }

                var apiRequest = new ApiRequestDto
                {
                    DeviceId = payload.DeviceId,
                    ReaderId = readerId,
                    SiteId = SiteId,
                    ScanMode = apiScanMode,
                    Events = new List<EventDto>
                    {
                        new EventDto
                        {
                            ScanId = Guid.NewGuid(),
                            Epc = payload.TagEpc,
                            Rssi = rssiValue,
                            Timestamp = payload.Timestamp
                        }
                    }
                };

                string jsonString = JsonConvert.SerializeObject(apiRequest);
                var request = new HttpRequestMessage(HttpMethod.Post, _apiUrl);
                request.Content = new StringContent(jsonString, Encoding.UTF8, "application/json");

                if (!string.IsNullOrEmpty(Token))
                    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", Token);

                HttpResponseMessage response = await _client.SendAsync(request);

                if (response.IsSuccessStatusCode)
                    return true;

                string responseBody =
                                    await response.Content.ReadAsStringAsync();

                Console.WriteLine($"API Error: {(int)response.StatusCode}");
                Console.WriteLine(responseBody);

                return false;
            }
            catch (Exception ex)
            {
                Console.WriteLine("Exception while calling API: " + ex);
                return false;
            }
        }
        public class DropdownItem
        {
            public string Id { get; set; }
            public string Text { get; set; }
            public override string ToString() => Text;
        }

        public async Task<List<DropdownItem>> GetTrucksDropdownAsync()
        {
            return await GetDropdownListFromApiAsync("https://api.prosperassettracking.com/api/Trucks/trucksDropdown");
        }

        public async Task<List<DropdownItem>> GetActiveTrucksDropdownAsync()
        {
            return await GetDropdownListFromApiAsync("https://api.prosperassettracking.com/api/Trucks/activeTrucksDropdown");
        }

        public async Task<List<DropdownItem>> GetDriversAsync()
        {
            return await GetDropdownListFromApiAsync("https://api.prosperassettracking.com/api/Trucks/drivers");
        }

        public async Task<List<DropdownItem>> GetSitesAsync()
        {
            return await GetDropdownListFromApiAsync("https://api.prosperassettracking.com/api/Trucks/sites");
        }

        private async Task<List<DropdownItem>> GetDropdownListFromApiAsync(string url)
        {
            try
            {
                var request = new HttpRequestMessage(HttpMethod.Get, url);

                if (!string.IsNullOrEmpty(Token))
                    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", Token);

                HttpResponseMessage response = await _client.SendAsync(request);

                if (response.IsSuccessStatusCode)
                {
                    string content = await response.Content.ReadAsStringAsync();
                    var list = new List<DropdownItem>();

                    try
                    {
                        var array = Newtonsoft.Json.Linq.JArray.Parse(content);
                        foreach (var item in array)
                        {
                            var di = new DropdownItem();
                            if (item.Type == Newtonsoft.Json.Linq.JTokenType.String)
                            {
                                di.Text = di.Id = item.ToString();
                            }
                            else
                            {
                                di.Id = item["truckId"]?.ToString() ?? item["userId"]?.ToString() ?? item["id"]?.ToString() ?? item["value"]?.ToString() ?? item["driverId"]?.ToString() ?? item["siteId"]?.ToString() ?? item["truckNumber"]?.ToString() ?? item.ToString();
                                di.Text = item["text"]?.ToString() ?? item["name"]?.ToString() ?? item["fullName"]?.ToString() ?? item["truckNumber"]?.ToString() ?? item["driverName"]?.ToString() ?? item["siteName"]?.ToString() ?? di.Id;
                            }
                            list.Add(di);
                        }
                    }
                    catch
                    {
                        // Fallback if the response is not a simple JSON array
                        Console.WriteLine("Could not parse dropdown API response as JSON array.");
                    }
                    return list;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error calling {url}: {ex.Message}");
            }
            return new List<DropdownItem>();
        }

        public async Task<bool> CreateTruckScanAsync(string truckId, string truckNumber, string driverName, string driverId, string siteId)
        {
            string url = "https://api.prosperassettracking.com/api/Trucks/create";
            try
            {
                string rfidTagId = null; // Use null instead of Guid.Empty to let backend generate if needed, or keep Guid.Empty if backend expects it. Let's send null if empty.

                // Fetch truck details to get the rfidTagId
                if (!string.IsNullOrEmpty(truckId))
                {
                    var truckDetails = await GetTruckDetailsAsync(truckId);
                    if (truckDetails != null && !string.IsNullOrEmpty(truckDetails.rfidTagId))
                    {
                        rfidTagId = truckDetails.rfidTagId;
                    }
                }

                var payload = new
                {
                    truckId = string.IsNullOrEmpty(truckId) ? "" : truckId,
                    truckNumber = truckNumber,
                    driverName = driverName,
                    driverId = string.IsNullOrEmpty(driverId) ? "" : driverId,
                    siteId = siteId,
                    rfidTagId = string.IsNullOrEmpty(rfidTagId) ? "" : rfidTagId
                };
                string jsonString = JsonConvert.SerializeObject(payload);
                var request = new HttpRequestMessage(HttpMethod.Post, url);
                request.Content = new StringContent(jsonString, Encoding.UTF8, "application/json");

                if (!string.IsNullOrEmpty(Token))
                    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", Token);

                HttpResponseMessage response = await _client.SendAsync(request);

                if (!response.IsSuccessStatusCode)
                {
                    string errorBody = await response.Content.ReadAsStringAsync();
                    Console.WriteLine($"CreateTruckScan API error {(int)response.StatusCode}: {errorBody}");
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error calling CreateTruckScanAsync: {ex.Message}");
                return false;
            }
        }

        public class TruckDetailsDto
        {
            public string truckId { get; set; }
            public string truckNumber { get; set; }
            public string driverId { get; set; }
            public string driverName { get; set; }
            public string siteId { get; set; }
            public string rfidTagId { get; set; }
            // Additional fields can be added here if needed
        }

        public async Task<TruckDetailsDto> GetTruckDetailsAsync(string truckId)
        {
            if (string.IsNullOrEmpty(truckId)) return null;

            string url = $"https://api.prosperassettracking.com/api/Trucks/{Uri.EscapeDataString(truckId)}";
            try
            {
                var request = new HttpRequestMessage(HttpMethod.Get, url);

                if (!string.IsNullOrEmpty(Token))
                    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", Token);

                HttpResponseMessage response = await _client.SendAsync(request);

                if (response.IsSuccessStatusCode)
                {
                    string content = await response.Content.ReadAsStringAsync();
                    return JsonConvert.DeserializeObject<TruckDetailsDto>(content);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error calling GetTruckDetailsAsync: {ex.Message}");
            }
            return null;
        }
    }
}

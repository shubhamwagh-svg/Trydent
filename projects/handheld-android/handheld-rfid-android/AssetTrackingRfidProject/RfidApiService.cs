using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace AssetTrackingRfid
{
    public class RfidApiService
    {
        private static readonly HttpClient _client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        private string _baseUrl = "http://127.0.0.1:5152"; // ADB reverse tunnel & local backend host

        static RfidApiService()
        {
            // Bypass SSL certificate validation for development
            System.Net.ServicePointManager.ServerCertificateValidationCallback = delegate { return true; };
        }

        public string Token { get; set; } = "bypass_authenticated_token";
        public string SiteId { get; set; } = "1";
        public string BaseUrl => _baseUrl;

        public void UpdateBaseUrl(string newUrl)
        {
            _baseUrl = newUrl;
        }

        public void AutoAuthenticateBypass()
        {
            Token = "bypass_authenticated_token";
            SiteId = "1";
        }

        public void Logout()
        {
            AutoAuthenticateBypass();
        }

        // --- DTOs ---
        public class LoginRequest
        {
            public string email { get; set; }
            public string password { get; set; }
        }

        public class LoginResponse
        {
            public string token { get; set; }
            public UserDto user { get; set; }
        }

        public class UserDto
        {
            public string userId { get; set; }
            public string userName { get; set; }
            public string email { get; set; }
            public int siteId { get; set; }
            public string roleName { get; set; }
        }

        public class MedicineDto
        {
            [Newtonsoft.Json.JsonProperty("Id")]
            public int id { get; set; }
            public string name { get; set; }
            public string sku { get; set; }
            public string batchNumber { get; set; }
            public string lotNumber { get; set; }
            public DateTime expiryDate { get; set; }
            public string manufacturer { get; set; }
            public string description { get; set; }
        }

        public class LocationMappingResponseDto
        {
            public string locationCode { get; set; }
            public int stripsUpdatedCount { get; set; }
        }

        public class CartonMatingResponseDto
        {
            public int totalBoxes { get; set; }
            public int totalStrips { get; set; }
            public double totalWeight { get; set; }
        }

        // --- API Calls ---

        private void AppendHeaders(HttpRequestMessage request)
        {
            if (!string.IsNullOrEmpty(Token))
            {
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", Token);
            }
        }

        public async Task<bool> LoginAsync(string email, string password)
        {
            string url = $"{_baseUrl}/api/auth/login";
            try
            {
                var req = new LoginRequest { email = email, password = password };
                string json = JsonConvert.SerializeObject(req);
                var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };

                HttpResponseMessage response = await _client.SendAsync(request);

                if (response.IsSuccessStatusCode)
                {
                    string body = await response.Content.ReadAsStringAsync();
                    var res = JsonConvert.DeserializeObject<LoginResponse>(body);
                    if (res != null)
                    {
                        Token = res.token;
                        SiteId = res.user?.siteId.ToString();
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"LoginAsync Exception (URL: {url}): {ex.ToString()}");
            }
            return false;
        }

        public async Task<List<MedicineDto>> GetMedicinesAsync()
        {
            try
            {
                string url = $"{_baseUrl}/api/MedicineMaster";
                var request = new HttpRequestMessage(HttpMethod.Get, url);
                AppendHeaders(request);

                HttpResponseMessage response = await _client.SendAsync(request);
                if (response.IsSuccessStatusCode)
                {
                    string body = await response.Content.ReadAsStringAsync();
                    return JsonConvert.DeserializeObject<List<MedicineDto>>(body);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("GetMedicinesAsync Exception: " + ex.Message);
            }
            return new List<MedicineDto>();
        }

        public class MedicineSaveResponse
        {
            [Newtonsoft.Json.JsonProperty("Message")]
            public string message { get; set; }
            [Newtonsoft.Json.JsonProperty("Medicine")]
            public MedicineDto medicine { get; set; }
        }

        public async Task<MedicineDto> SaveMedicineAsync(MedicineDto med)
        {
            try
            {
                string url = $"{_baseUrl}/api/MedicineMaster";
                string json = JsonConvert.SerializeObject(med);
                var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
                AppendHeaders(request);

                HttpResponseMessage response = await _client.SendAsync(request);
                if (response.IsSuccessStatusCode)
                {
                    string body = await response.Content.ReadAsStringAsync();
                    var res = JsonConvert.DeserializeObject<MedicineSaveResponse>(body);
                    return res?.medicine;
                }
                else
                {
                    string err = await response.Content.ReadAsStringAsync();
                    Console.WriteLine("SaveMedicineAsync Error: " + err);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("SaveMedicineAsync Exception: " + ex.Message);
            }
            return null;
        }

        public async Task<bool> BindStripAsync(string stripEpc, int medicineId, int amount, string batch, string lot, DateTime expiry, string? medicineName = null, string? medicineSKU = null, string? manufacturer = null, string? description = null)
        {
            try
            {
                string url = $"{_baseUrl}/api/Inventory/strip-binding";
                var payload = new
                {
                    stripEpc = stripEpc,
                    medicineId = medicineId,
                    amount = amount,
                    batchNo = batch,
                    lotNo = lot,
                    expiryDate = expiry,
                    medicineName = medicineName,
                    medicineSku = medicineSKU,
                    medicineManufacturer = manufacturer,
                    medicineDescription = description
                };
                string json = JsonConvert.SerializeObject(payload);
                var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
                AppendHeaders(request);

                HttpResponseMessage response = await _client.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    string err = await response.Content.ReadAsStringAsync();
                    Console.WriteLine("BindStripAsync Server Error: " + err);
                }
                return response.IsSuccessStatusCode;
            }
            catch (Exception ex)
            {
                Console.WriteLine("BindStripAsync Exception: " + ex.Message);
                return false;
            }
        }
        public async Task<bool> CreateWarehouseLocationAsync(string rfidEpc, string locationCode, string warehouse, string aisle, string row, string shelf, string compartment)
        {
            try
            {
                string url = $"{_baseUrl}/api/Warehouse";
                var payload = new
                {
                    LocationCode = locationCode,
                    Warehouse = warehouse,
                    Aisle = aisle,
                    Row = row,
                    Shelf = shelf,
                    Compartment = compartment,
                    RfidEpc = rfidEpc
                };
                string json = JsonConvert.SerializeObject(payload);
                var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
                AppendHeaders(request);

                HttpResponseMessage response = await _client.SendAsync(request);
                return response.IsSuccessStatusCode;
            }
            catch (Exception ex)
            {
                Console.WriteLine("CreateWarehouseLocationAsync Exception: " + ex.Message);
                return false;
            }
        }

        public async Task<bool> BoxMatingAsync(string parentEpc, List<string> childEpcs)
        {
            try
            {
                string url = $"{_baseUrl}/api/Inventory/box-mating";
                var payload = new
                {
                    parentEpc = parentEpc,
                    childEpcs = childEpcs
                };
                string json = JsonConvert.SerializeObject(payload);
                var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
                AppendHeaders(request);

                HttpResponseMessage response = await _client.SendAsync(request);
                return response.IsSuccessStatusCode;
            }
            catch (Exception ex)
            {
                Console.WriteLine("BoxMatingAsync Exception: " + ex.Message);
                return false;
            }
        }

        public async Task<CartonMatingResponseDto> CartonMatingAsync(string parentEpc, List<string> childEpcs)
        {
            try
            {
                string url = $"{_baseUrl}/api/Inventory/carton-mating";
                var payload = new
                {
                    parentEpc = parentEpc,
                    childEpcs = childEpcs
                };
                string json = JsonConvert.SerializeObject(payload);
                var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
                AppendHeaders(request);

                HttpResponseMessage response = await _client.SendAsync(request);
                if (response.IsSuccessStatusCode)
                {
                    string body = await response.Content.ReadAsStringAsync();
                    return JsonConvert.DeserializeObject<CartonMatingResponseDto>(body);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("CartonMatingAsync Exception: " + ex.Message);
            }
            return null;
        }

        public async Task<LocationMappingResponseDto> LocationMappingAsync(string locationEpc, List<string> itemEpcs)
        {
            try
            {
                string url = $"{_baseUrl}/api/Inventory/location-mapping";
                var payload = new
                {
                    locationEpc = locationEpc,
                    itemEpcs = itemEpcs
                };
                string json = JsonConvert.SerializeObject(payload);
                var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
                AppendHeaders(request);

                HttpResponseMessage response = await _client.SendAsync(request);
                if (response.IsSuccessStatusCode)
                {
                    string body = await response.Content.ReadAsStringAsync();
                    return JsonConvert.DeserializeObject<LocationMappingResponseDto>(body);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("LocationMappingAsync Exception: " + ex.Message);
            }
            return null;
        }

        public async Task<bool> LocationReplacementAsync(string oldEpc, string locationCode, string newEpc)
        {
            try
            {
                string url = $"{_baseUrl}/api/Inventory/location-replacement";
                var payload = new
                {
                    oldEpc = oldEpc,
                    locationCode = locationCode,
                    newEpc = newEpc
                };
                string json = JsonConvert.SerializeObject(payload);
                var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
                AppendHeaders(request);

                HttpResponseMessage response = await _client.SendAsync(request);
                return response.IsSuccessStatusCode;
            }
            catch (Exception ex)
            {
                Console.WriteLine("LocationReplacementAsync Exception: " + ex.Message);
                return false;
            }
        }

        public class MatingChildDto
        {
            public string epc { get; set; }
            public string displayName { get; set; }

            public override string ToString()
            {
                if (string.IsNullOrEmpty(displayName) || displayName == epc)
                    return epc;
                return $"{displayName} (EPC: {epc})";
            }
        }

        public class RfidTagDto
        {
            public string epc { get; set; }
            public string tagType { get; set; }
            public string status { get; set; }
        }

        public async Task<List<MatingChildDto>> ValidateMatingTagsAsync(List<string> epcs, string expectedType)
        {
            try
            {
                string url = $"{_baseUrl}/api/Inventory/bulk-validate-mating";
                var payload = new
                {
                    epcs = epcs,
                    expectedType = expectedType
                };
                string json = JsonConvert.SerializeObject(payload);
                var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
                AppendHeaders(request);

                HttpResponseMessage response = await _client.SendAsync(request);
                if (response.IsSuccessStatusCode)
                {
                    string body = await response.Content.ReadAsStringAsync();
                    var list = JsonConvert.DeserializeObject<List<MatingChildDto>>(body);
                    return list ?? new List<MatingChildDto>();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("ValidateMatingTagsAsync Exception: " + ex.Message);
            }
            return new List<MatingChildDto>();
        }

        public async Task<RfidTagDto> GetRfidTagAsync(string epc)
        {
            try
            {
                string url = $"{_baseUrl}/api/RfidMaster/{epc}";
                var request = new HttpRequestMessage(HttpMethod.Get, url);
                AppendHeaders(request);

                HttpResponseMessage response = await _client.SendAsync(request);
                if (response.IsSuccessStatusCode)
                {
                    string body = await response.Content.ReadAsStringAsync();
                    return JsonConvert.DeserializeObject<RfidTagDto>(body);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("GetRfidTagAsync Exception: " + ex.Message);
            }
            return null;
        }

        public async Task<bool> RegisterRfidTagAsync(string epc, string tagType, string manufacturer, string vendor, string memoryBank, string status, string remarks)
        {
            try
            {
                string url = $"{_baseUrl}/api/rfidmaster";
                var payload = new
                {
                    epc = epc,
                    tagType = tagType,
                    manufacturer = manufacturer,
                    vendor = vendor,
                    memoryBank = memoryBank,
                    status = status,
                    remarks = remarks
                };
                string json = JsonConvert.SerializeObject(payload);
                var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
                AppendHeaders(request);

                HttpResponseMessage response = await _client.SendAsync(request);
                return response.IsSuccessStatusCode;
            }
            catch (Exception ex)
            {
                Console.WriteLine("RegisterRfidTagAsync Exception: " + ex.Message);
                return false;
            }
        }

        public async Task<bool> SalesCheckoutAsync(string stripEpc, decimal price)
        {
            try
            {
                string url = $"{_baseUrl}/api/sales/checkout";
                var payload = new
                {
                    stripEpc = stripEpc,
                    price = price
                };
                string json = JsonConvert.SerializeObject(payload);
                var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
                AppendHeaders(request);

                HttpResponseMessage response = await _client.SendAsync(request);
                return response.IsSuccessStatusCode;
            }
            catch (Exception ex)
            {
                Console.WriteLine("SalesCheckoutAsync Exception: " + ex.Message);
                return false;
            }
        }

        public class ResolvedAssetDto
        {
            public string epc { get; set; }
            public string type { get; set; }
            public string name { get; set; }

            public override string ToString()
            {
                return $"{name} ({type})";
            }
        }

        public async Task<List<ResolvedAssetDto>> ResolveAssetsAsync(string epc)
        {
            try
            {
                string url = $"{_baseUrl}/api/Inventory/resolve-assets/{epc}";
                var request = new HttpRequestMessage(HttpMethod.Get, url);
                AppendHeaders(request);

                HttpResponseMessage response = await _client.SendAsync(request);
                if (response.IsSuccessStatusCode)
                {
                    string body = await response.Content.ReadAsStringAsync();
                    return JsonConvert.DeserializeObject<List<ResolvedAssetDto>>(body);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("ResolveAssetsAsync Exception: " + ex.Message);
            }
            return new List<ResolvedAssetDto>();
        }
        public class ValidatedLocationDto
        {
            public string locationCode { get; set; }
            public string rfidEpc { get; set; }
        }

        public async Task<ValidatedLocationDto> ValidateLocationAsync(string codeOrEpc)
        {
            try
            {
                string url = $"{_baseUrl}/api/Warehouse/validate/{codeOrEpc}";
                var request = new HttpRequestMessage(HttpMethod.Get, url);
                AppendHeaders(request);

                HttpResponseMessage response = await _client.SendAsync(request);
                if (response.IsSuccessStatusCode)
                {
                    string body = await response.Content.ReadAsStringAsync();
                    return JsonConvert.DeserializeObject<ValidatedLocationDto>(body);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("ValidateLocationAsync Exception: " + ex.Message);
            }
            return null;
        }

        public class WarehouseLocationDto
        {
            public int id { get; set; }
            public string locationCode { get; set; }
            public string warehouse { get; set; }
            public string aisle { get; set; }
            public string row { get; set; }
            public string shelf { get; set; }
            public string compartment { get; set; }
            public string rfidEpc { get; set; }
        }

        public async Task<List<WarehouseLocationDto>> GetWarehouseLocationsAsync()
        {
            try
            {
                string url = $"{_baseUrl}/api/Warehouse";
                var request = new HttpRequestMessage(HttpMethod.Get, url);
                AppendHeaders(request);

                HttpResponseMessage response = await _client.SendAsync(request);
                if (response.IsSuccessStatusCode)
                {
                    string body = await response.Content.ReadAsStringAsync();
                    return JsonConvert.DeserializeObject<List<WarehouseLocationDto>>(body);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("GetWarehouseLocationsAsync Exception: " + ex.Message);
            }
            return new List<WarehouseLocationDto>();
        }
    }
}

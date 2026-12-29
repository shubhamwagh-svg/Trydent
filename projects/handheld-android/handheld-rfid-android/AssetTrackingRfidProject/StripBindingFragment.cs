using Android.App;
using Android.OS;
using Android.Views;
using Android.Widget;
using Com.Rscja.Deviceapi.Entity;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AssetTrackingRfid
{
    public class StripBindingFragment : Fragment, IScannableFragment
    {
        private MainActivity mContext;
        private EditText etEpc;
        private Spinner spnMedicine;
        private Spinner spnTempZone;
        private EditText etBatchNo;
        private EditText etAmount;
        private EditText etExpiry;
        private EditText etRemarks;
        private Button btnScanRfid;
        private Button btnBind;
        private TextView tvStatus;

        private List<RfidApiService.MedicineDto> medicineList = new List<RfidApiService.MedicineDto>();
        private List<string> spinnerItems = new List<string>();
        private ArrayAdapter<string> spinnerAdapter;

        private readonly string[] tempZones = new string[]
        {
            "Chilled (2°C to 8°C)",
            "Deep Freeze (-18°C to -25°C)",
            "Cool Ambient (15°C to 25°C)",
            "Controlled Humidity (Tobacco/Spices)"
        };

        public override View OnCreateView(LayoutInflater inflater, ViewGroup container, Bundle savedInstanceState)
        {
            return inflater.Inflate(Resource.Layout.strip_binding_layout, container, false);
        }

        public override async void OnActivityCreated(Bundle savedInstanceState)
        {
            base.OnActivityCreated(savedInstanceState);
            mContext = (MainActivity)Activity;

            etEpc = View.FindViewById<EditText>(Resource.Id.etEpc);
            spnMedicine = View.FindViewById<Spinner>(Resource.Id.spnMedicine);
            spnTempZone = View.FindViewById<Spinner>(Resource.Id.spnTempZone);
            etBatchNo = View.FindViewById<EditText>(Resource.Id.etBatchNo);
            etAmount = View.FindViewById<EditText>(Resource.Id.etAmount);
            etExpiry = View.FindViewById<EditText>(Resource.Id.etExpiry);
            etRemarks = View.FindViewById<EditText>(Resource.Id.etRemarks);

            btnScanRfid = View.FindViewById<Button>(Resource.Id.btnScanRfid);
            btnBind = View.FindViewById<Button>(Resource.Id.btnBind);
            tvStatus = View.FindViewById<TextView>(Resource.Id.tvStatus);

            // Default expiry date: 1 year from now
            etExpiry.Text = DateTime.UtcNow.AddYears(1).ToString("yyyy-MM-dd");
            etAmount.Text = "25"; // default weight / pack quantity

            // Populate Temp Zones
            var tempAdapter = new ArrayAdapter<string>(mContext, Resource.Layout.sweet_spinner_item, tempZones);
            tempAdapter.SetDropDownViewResource(Resource.Layout.sweet_spinner_dropdown_item);
            spnTempZone.Adapter = tempAdapter;

            // Populate Products Spinner
            spinnerAdapter = new ArrayAdapter<string>(mContext, Resource.Layout.sweet_spinner_item, spinnerItems);
            spinnerAdapter.SetDropDownViewResource(Resource.Layout.sweet_spinner_dropdown_item);
            spnMedicine.Adapter = spinnerAdapter;

            await LoadProductsAsync();

            btnScanRfid.Click += async (s, e) =>
            {
                await ScanSingleRfidTagAsync();
            };

            btnBind.Click += async (s, e) =>
            {
                await SubmitBindingAsync();
            };
        }

        private async Task LoadProductsAsync()
        {
            try
            {
                tvStatus.Text = "Loading product registry...";
                var list = await mContext.ApiService.GetMedicinesAsync();
                
                if (list != null && list.Count > 0)
                {
                    medicineList = list;
                }
                else
                {
                    // Fallback to default Cold Storage Food Products if empty
                    medicineList = new List<RfidApiService.MedicineDto>
                    {
                        new RfidApiService.MedicineDto { id = 1, name = "Millets (Barnyard / Foxtail)", sku = "FOOD-MILLET-01", batchNumber = "B-MILLET-101", lotNumber = "L-01" },
                        new RfidApiService.MedicineDto { id = 2, name = "Premium Dry Fruits Mix", sku = "FOOD-DRYFRUIT-01", batchNumber = "B-DRYFRUIT-201", lotNumber = "L-02" },
                        new RfidApiService.MedicineDto { id = 3, name = "Frozen Green Peas (IQF)", sku = "FOOD-GRNPEAS-01", batchNumber = "B-PEAS-301", lotNumber = "L-03" },
                        new RfidApiService.MedicineDto { id = 4, name = "Processed Tobacco Leaves", sku = "FOOD-TOBACCO-01", batchNumber = "B-TOB-401", lotNumber = "L-04" },
                        new RfidApiService.MedicineDto { id = 5, name = "Cold Storage Spices & Seeds", sku = "FOOD-SPICE-01", batchNumber = "B-SPICE-501", lotNumber = "L-05" }
                    };
                }

                spinnerItems.Clear();
                foreach (var m in medicineList)
                {
                    spinnerItems.Add($"{m.name} ({m.sku})");
                }
                spinnerAdapter.NotifyDataSetChanged();
                tvStatus.Text = "Products loaded. Ready for inbound tagging.";

                // Auto-fill batch from selected item if available
                spnMedicine.ItemSelected += (s, e) =>
                {
                    if (e.Position >= 0 && e.Position < medicineList.Count)
                    {
                        var sel = medicineList[e.Position];
                        if (!string.IsNullOrEmpty(sel.batchNumber) && string.IsNullOrEmpty(etBatchNo.Text))
                        {
                            etBatchNo.Text = sel.batchNumber;
                        }
                    }
                };
            }
            catch (Exception ex)
            {
                tvStatus.Text = "Note: " + ex.Message;
            }
        }

        private async Task ScanSingleRfidTagAsync()
        {
            tvStatus.Text = "Scanning RFID tag...";
            bool ready = await mContext.EnsureUhfInitializedAsync();
            if (!ready)
            {
                Toast.MakeText(mContext, "UHF hardware not available (Simulator mode)", ToastLength.Short).Show();
                return;
            }

            await Task.Run(() =>
            {
                UHFTAGInfo info = mContext.uhfAPI.InventorySingleTag();
                mContext.RunOnUiThread(() =>
                {
                    if (info != null && !string.IsNullOrEmpty(info.EPC))
                    {
                        etEpc.Text = info.EPC;
                        tvStatus.Text = "RFID Scanned: " + info.EPC;
                        mContext.soundUtils.PlaySound();
                    }
                    else
                    {
                        tvStatus.Text = "No tag detected. Please press trigger again.";
                    }
                });
            });
        }

        private async Task SubmitBindingAsync()
        {
            string epc = etEpc.Text.Trim();
            int selectedIndex = spnMedicine.SelectedItemPosition;
            string batchNo = etBatchNo.Text.Trim();
            string weightText = etAmount.Text.Trim();
            string expiryText = etExpiry.Text.Trim();
            string remarks = etRemarks.Text.Trim();

            if (string.IsNullOrEmpty(epc))
            {
                Toast.MakeText(mContext, "Please scan or enter RFID EPC tag", ToastLength.Short).Show();
                return;
            }

            if (selectedIndex < 0 || selectedIndex >= medicineList.Count)
            {
                Toast.MakeText(mContext, "Please select a product", ToastLength.Short).Show();
                return;
            }

            int amount = 1;
            int.TryParse(weightText, out amount);

            DateTime expiry = DateTime.UtcNow.AddYears(1);
            if (!string.IsNullOrEmpty(expiryText))
            {
                DateTime.TryParse(expiryText, out expiry);
            }

            var selectedProduct = medicineList[selectedIndex];
            if (string.IsNullOrEmpty(batchNo))
            {
                batchNo = selectedProduct.batchNumber ?? "BATCH-01";
            }

            string selectedZone = tempZones[spnTempZone.SelectedItemPosition];
            string fullDesc = string.IsNullOrEmpty(remarks) 
                ? $"Zone: {selectedZone}" 
                : $"Zone: {selectedZone} | Notes: {remarks}";

            btnBind.Enabled = false;
            tvStatus.Text = "Registering inbound food product tag...";

            bool ok = await mContext.ApiService.BindStripAsync(
                epc,
                selectedProduct.id,
                amount,
                batchNo,
                selectedProduct.lotNumber ?? "LOT-01",
                expiry,
                selectedProduct.name,
                selectedProduct.sku,
                "ColdStorage",
                fullDesc
            );
            
            btnBind.Enabled = true;

            if (ok)
            {
                Toast.MakeText(mContext, $"Tag {epc} bound to {selectedProduct.name}!", ToastLength.Long).Show();
                etEpc.Text = "";
                tvStatus.Text = $"Successfully bound! Tag ready for Cold Storage Putaway.";
                mContext.soundUtils.PlaySound();
            }
            else
            {
                tvStatus.Text = "Binding failed. Check network or server connection.";
                Toast.MakeText(mContext, "Failed to bind product tag", ToastLength.Short).Show();
            }
        }

        // --- IScannableFragment Implementation ---
        public void scan()
        {
            Task.Run(async () => await ScanSingleRfidTagAsync());
        }

        public void OnBarcodeScanned(string barcode)
        {
            mContext.RunOnUiThread(() =>
            {
                tvStatus.Text = "Barcode read: " + barcode;
                for (int i = 0; i < medicineList.Count; i++)
                {
                    if (medicineList[i].sku.Equals(barcode, StringComparison.OrdinalIgnoreCase))
                    {
                        spnMedicine.SetSelection(i);
                        break;
                    }
                }
            });
        }
    }
}

using Android.App;
using Android.OS;
using Android.Views;
using Android.Widget;
using Com.Rscja.Deviceapi.Entity;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AssetTrackingRfid
{
    public class RfidRegistryFragment : Fragment, IScannableFragment
    {
        private MainActivity mContext;
        private EditText etEpc;
        private Spinner spnTagType;
        private Button btnScanEpc;
        private Button btnRegister;
        private Spinner spnStatus;
        private EditText etRemarks;
        private Spinner spnRegistryScanMode;

        // Dynamic Containers
        private LinearLayout llMedicineFields;
        private LinearLayout llBoxFields;
        private LinearLayout llLocationFields;
        private LinearLayout llGenericFields;

        // Medicine Fields
        private Spinner spnMedicine;
        private EditText etMedicineAmount;
        private LinearLayout llMedicineDetails;
        private EditText etMedDetailsName;
        private EditText etMedDetailsSku;
        private EditText etMedDetailsBatch;
        private EditText etMedDetailsLot;
        private EditText etMedDetailsExpiry;
        private EditText etMedDetailsMfg;
        private EditText etMedDetailsDesc;
        private List<RfidApiService.MedicineDto> medicineList = new List<RfidApiService.MedicineDto>();
        private List<string> medicineSpinnerItems = new List<string>();
        private ArrayAdapter<string> medicineSpinnerAdapter;

        // Box Fields
        private EditText etBoxName;

        // Location Fields
        private EditText etLocationCode;
        private EditText etWarehouse;
        private EditText etAisle;
        private EditText etRow;
        private EditText etShelf;

        // Generic Fields
        private EditText etManufacturer;
        private EditText etVendor;
        private EditText etMemoryBank;

        public override View OnCreateView(LayoutInflater inflater, ViewGroup container, Bundle savedInstanceState)
        {
            return inflater.Inflate(Resource.Layout.rfid_registry_layout, container, false);
        }

        public override async void OnActivityCreated(Bundle savedInstanceState)
        {
            base.OnActivityCreated(savedInstanceState);
            mContext = (MainActivity)Activity;

            etEpc = View.FindViewById<EditText>(Resource.Id.etEpc);
            spnTagType = View.FindViewById<Spinner>(Resource.Id.spnTagType);
            btnScanEpc = View.FindViewById<Button>(Resource.Id.btnScanEpc);
            btnRegister = View.FindViewById<Button>(Resource.Id.btnRegister);
            spnStatus = View.FindViewById<Spinner>(Resource.Id.spnStatus);
            etRemarks = View.FindViewById<EditText>(Resource.Id.etRemarks);

            // Containers
            llMedicineFields = View.FindViewById<LinearLayout>(Resource.Id.llMedicineFields);
            llBoxFields = View.FindViewById<LinearLayout>(Resource.Id.llBoxFields);
            llLocationFields = View.FindViewById<LinearLayout>(Resource.Id.llLocationFields);
            llGenericFields = View.FindViewById<LinearLayout>(Resource.Id.llGenericFields);

            // Medicine
            spnMedicine = View.FindViewById<Spinner>(Resource.Id.spnMedicine);
            etMedicineAmount = View.FindViewById<EditText>(Resource.Id.etMedicineAmount);
            llMedicineDetails = View.FindViewById<LinearLayout>(Resource.Id.llMedicineDetails);
            etMedDetailsName = View.FindViewById<EditText>(Resource.Id.etMedDetailsName);
            etMedDetailsSku = View.FindViewById<EditText>(Resource.Id.etMedDetailsSku);
            etMedDetailsBatch = View.FindViewById<EditText>(Resource.Id.etMedDetailsBatch);
            etMedDetailsLot = View.FindViewById<EditText>(Resource.Id.etMedDetailsLot);
            etMedDetailsExpiry = View.FindViewById<EditText>(Resource.Id.etMedDetailsExpiry);
            etMedDetailsMfg = View.FindViewById<EditText>(Resource.Id.etMedDetailsMfg);
            etMedDetailsDesc = View.FindViewById<EditText>(Resource.Id.etMedDetailsDesc);

            // Box
            etBoxName = View.FindViewById<EditText>(Resource.Id.etBoxName);

            // Location
            etLocationCode = View.FindViewById<EditText>(Resource.Id.etLocationCode);
            etWarehouse = View.FindViewById<EditText>(Resource.Id.etWarehouse);
            etAisle = View.FindViewById<EditText>(Resource.Id.etAisle);
            etRow = View.FindViewById<EditText>(Resource.Id.etRow);
            etShelf = View.FindViewById<EditText>(Resource.Id.etShelf);

            // Generic
            etManufacturer = View.FindViewById<EditText>(Resource.Id.etManufacturer);
            etVendor = View.FindViewById<EditText>(Resource.Id.etVendor);
            etMemoryBank = View.FindViewById<EditText>(Resource.Id.etMemoryBank);

            spnRegistryScanMode = View.FindViewById<Spinner>(Resource.Id.spnRegistryScanMode);

            // Populate Scan Mode Spinner
            var scanModes = new List<string> { "RFID Tag", "Barcode / QR Code" };
            var modeAdapter = new ArrayAdapter<string>(mContext, Resource.Layout.sweet_spinner_item, scanModes);
            modeAdapter.SetDropDownViewResource(Resource.Layout.sweet_spinner_dropdown_item);
            spnRegistryScanMode.Adapter = modeAdapter;

            spnRegistryScanMode.ItemSelected += (s, e) =>
            {
                int mode = spnRegistryScanMode.SelectedItemPosition; // 0 = RFID, 1 = Barcode
                mContext.EnableBarcodeScanner(mode == 1);
            };

            // Default to RFID (disable barcode) on start
            mContext.EnableBarcodeScanner(false);

            // Tag Types
            var tagTypes = new string[] { "MedicineStrip", "InnerBox", "MasterCarton", "ShelfLocation", "GateLocation", "RetailLocation", "Generic" };
            var adapterType = new ArrayAdapter<string>(mContext, Resource.Layout.sweet_spinner_item, tagTypes);
            adapterType.SetDropDownViewResource(Resource.Layout.sweet_spinner_dropdown_item);
            spnTagType.Adapter = adapterType;

            spnTagType.ItemSelected += (s, e) =>
            {
                UpdateDynamicUI(spnTagType.SelectedItem.ToString());
            };
            
            // Explicitly set initial state
            UpdateDynamicUI("MedicineStrip");

            // Statuses
            var statuses = new string[] { "Available", "Assigned", "Damaged", "Retired" };
            var adapterStatus = new ArrayAdapter<string>(mContext, Resource.Layout.sweet_spinner_item, statuses);
            adapterStatus.SetDropDownViewResource(Resource.Layout.sweet_spinner_dropdown_item);
            spnStatus.Adapter = adapterStatus;

            etMemoryBank.Text = "EPC";

            // Init Medicine Spinner
            medicineSpinnerAdapter = new ArrayAdapter<string>(mContext, Resource.Layout.sweet_spinner_item, medicineSpinnerItems);
            medicineSpinnerAdapter.SetDropDownViewResource(Resource.Layout.sweet_spinner_dropdown_item);
            spnMedicine.Adapter = medicineSpinnerAdapter;

            spnMedicine.ItemSelected += (s, e) =>
            {
                int selectedIndex = spnMedicine.SelectedItemPosition;
                llMedicineDetails.Visibility = ViewStates.Visible;
                if (selectedIndex > 0 && selectedIndex <= medicineList.Count)
                {
                    var selectedMed = medicineList[selectedIndex - 1];
                    etMedDetailsName.Text = selectedMed.name;
                    etMedDetailsSku.Text = selectedMed.sku;
                    etMedDetailsBatch.Text = selectedMed.batchNumber;
                    etMedDetailsLot.Text = selectedMed.lotNumber;
                    etMedDetailsExpiry.Text = selectedMed.expiryDate.ToString("yyyy-MM-dd");
                    etMedDetailsMfg.Text = selectedMed.manufacturer ?? "";
                    etMedDetailsDesc.Text = selectedMed.description ?? "";
                }
                else
                {
                    etMedDetailsName.Text = "";
                    etMedDetailsSku.Text = "";
                    etMedDetailsBatch.Text = "";
                    etMedDetailsLot.Text = "";
                    etMedDetailsExpiry.Text = "";
                    etMedDetailsMfg.Text = "";
                    etMedDetailsDesc.Text = "";
                }
            };

            etMedDetailsExpiry.Click += (s, e) =>
            {
                ShowExpiryDatePicker();
            };

            await LoadMedicinesAsync();

            btnScanEpc.Click += async (s, e) => { await ScanTagAsync(); };
            btnRegister.Click += async (s, e) => { await SubmitRegistrationAsync(); };
        }

        private void UpdateDynamicUI(string tagType)
        {
            llMedicineFields.Visibility = ViewStates.Gone;
            llBoxFields.Visibility = ViewStates.Gone;
            llLocationFields.Visibility = ViewStates.Gone;
            llGenericFields.Visibility = ViewStates.Gone;

            if (tagType == "MedicineStrip")
            {
                llMedicineFields.Visibility = ViewStates.Visible;
            }
            else if (tagType == "InnerBox" || tagType == "MasterCarton")
            {
                llBoxFields.Visibility = ViewStates.Visible;
            }
            else if (tagType == "ShelfLocation" || tagType == "RetailLocation")
            {
                llLocationFields.Visibility = ViewStates.Visible;
            }
            else
            {
                llGenericFields.Visibility = ViewStates.Visible;
            }
        }

        private async Task LoadMedicinesAsync()
        {
            try
            {
                var list = await mContext.ApiService.GetMedicinesAsync();
                medicineList = list ?? new List<RfidApiService.MedicineDto>();
                
                medicineSpinnerItems.Clear();
                medicineSpinnerItems.Add("--- ADD NEW MEDICINE ---");
                foreach (var m in medicineList)
                {
                    medicineSpinnerItems.Add($"{m.name} ({m.sku})");
                }
                medicineSpinnerAdapter.NotifyDataSetChanged();
            }
            catch (Exception) { }
        }

        private async Task ScanTagAsync()
        {
            int mode = spnRegistryScanMode.SelectedItemPosition; // 0 = RFID, 1 = Barcode
            if (mode == 0) // RFID
            {
                bool ready = await mContext.EnsureUhfInitializedAsync();
                if (!ready) { SweetAlert.Show(mContext, "Error", "UHF Hardware not available", SweetAlert.AlertType.Error); return; }

                await Task.Run(() =>
                {
                    UHFTAGInfo info = mContext.uhfAPI.InventorySingleTag();
                    mContext.RunOnUiThread(() =>
                    {
                        if (info != null && !string.IsNullOrEmpty(info.EPC))
                        {
                            etEpc.Text = info.EPC;
                            mContext.soundUtils.PlaySound();
                        }
                    });
                });
            }
            else // Barcode
            {
                mContext.RunOnUiThread(() =>
                {
                    etEpc.Hint = "Triggering Barcode Scan...";
                    mContext.barcodeDecoder.StartScan();
                });
            }
        }

        private async Task SubmitRegistrationAsync()
        {
            string epc = etEpc.Text.Trim();
            string tagType = spnTagType.SelectedItem?.ToString();
            string status = spnStatus.SelectedItem?.ToString();
            string remarks = etRemarks.Text.Trim();

            if (string.IsNullOrEmpty(epc))
            {
                SweetAlert.Show(mContext, "Warning", "Please scan or enter a Tag EPC", SweetAlert.AlertType.Warning);
                return;
            }

            btnRegister.Enabled = false;
            bool success = false;

            if (tagType == "MedicineStrip")
            {
                int selectedIndex = spnMedicine.SelectedItemPosition;
                string name = etMedDetailsName.Text.Trim();
                string sku = etMedDetailsSku.Text.Trim();
                string batch = etMedDetailsBatch.Text.Trim();
                string lot = etMedDetailsLot.Text.Trim();
                string expiryStr = etMedDetailsExpiry.Text.Trim();
                string mfg = etMedDetailsMfg.Text.Trim();
                string desc = etMedDetailsDesc.Text.Trim();
                
                DateTime expiry;
                if (!DateTime.TryParse(expiryStr, out expiry)) expiry = DateTime.UtcNow.AddYears(1);

                string amountStr = etMedicineAmount.Text.Trim();
                int amount = 0;
                int.TryParse(amountStr, out amount);
                remarks = $"Amount: {amount}. {remarks}";

                int targetMedicineId = 0;
                string? medName = null;
                string? medSKU = null;
                string? medMfg = null;
                string? medDesc = null;

                if (selectedIndex <= 0) // Add New Medicine (or default if Spinner didn't auto-select)
                {
                    if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(sku))
                    {
                        SweetAlert.Show(mContext, "Error", "Failed to create new Medicine. Ensure Name and SKU are provided.", SweetAlert.AlertType.Error);
                        btnRegister.Enabled = true;
                        return;
                    }
                    medName = name;
                    medSKU = sku;
                    medMfg = mfg;
                    medDesc = desc;
                }
                else if (selectedIndex > 0 && selectedIndex <= medicineList.Count) // Use Existing
                {
                    targetMedicineId = medicineList[selectedIndex - 1].id;
                }

                if (targetMedicineId > 0 || selectedIndex <= 0)
                {
                    // NOTE: BindStripAsync handles RFID tag registration internally on the backend.
                    // No need to call RegisterRfidTagAsync separately — doing so doubles the API calls.
                    success = await mContext.ApiService.BindStripAsync(epc, targetMedicineId, amount, batch, lot, expiry, medName, medSKU, medMfg, medDesc);
                    
                    // Refresh medicines list so new ones appear
                    if (selectedIndex == 0 && success)
                    {
                        await LoadMedicinesAsync();
                    }
                }
            }
            else if (tagType == "ShelfLocation" || tagType == "RetailLocation")
            {
                string code = etLocationCode.Text.Trim();
                string wh = etWarehouse.Text.Trim();
                string aisle = etAisle.Text.Trim();
                string row = etRow.Text.Trim();
                string shelf = etShelf.Text.Trim();
                success = await mContext.ApiService.CreateWarehouseLocationAsync(epc, code, wh, aisle, row, shelf, "");
            }
            else if (tagType == "InnerBox" || tagType == "MasterCarton")
            {
                string boxName = etBoxName.Text.Trim();
                remarks = $"BoxName: {boxName}. {remarks}";
                success = await mContext.ApiService.RegisterRfidTagAsync(epc, tagType, "Internal", "Internal", "EPC", status, remarks);
            }
            else
            {
                string mfg = etManufacturer.Text.Trim();
                string vendor = etVendor.Text.Trim();
                string mb = etMemoryBank.Text.Trim();
                success = await mContext.ApiService.RegisterRfidTagAsync(epc, tagType, mfg, vendor, mb, status, remarks);
            }
            
            btnRegister.Enabled = true;

            if (success)
            {
                mContext.soundUtils.PlaySound();
                SweetAlert.Show(mContext, "Success", "Registration successful!", SweetAlert.AlertType.Success);
                etEpc.Text = "";
                etMedicineAmount.Text = "";
                etBoxName.Text = "";
                etLocationCode.Text = "";
            }
            else
            {
                SweetAlert.Show(mContext, "Error", "Registration failed.", SweetAlert.AlertType.Error);
            }
        }

        private void ShowExpiryDatePicker()
        {
            var context = Activity ?? mContext;
            if (context == null) return;

            DateTime currentExpiry;
            if (!DateTime.TryParse(etMedDetailsExpiry.Text, out currentExpiry))
            {
                currentExpiry = DateTime.UtcNow.AddYears(1);
            }

            DatePickerDialog datePicker = new DatePickerDialog(
                context,
                (sender, e) => {
                    var selectedDate = new DateTime(e.Year, e.MonthOfYear + 1, e.DayOfMonth);
                    etMedDetailsExpiry.Text = selectedDate.ToString("yyyy-MM-dd");
                },
                currentExpiry.Year,
                currentExpiry.Month - 1,
                currentExpiry.Day
            );
            datePicker.Show();
        }

        public void scan() { Task.Run(async () => await ScanTagAsync()); }

        public void OnBarcodeScanned(string barcode)
        {
            if (string.IsNullOrEmpty(barcode)) return;
            barcode = barcode.Trim();

            int mode = spnRegistryScanMode.SelectedItemPosition;
            if (mode == 1) // Barcode mode
            {
                mContext.RunOnUiThread(() =>
                {
                    etEpc.Text = barcode;
                    etEpc.Hint = "RFID Tag EPC";
                    mContext.soundUtils.PlaySound();
                });
            }
        }

        public override void OnPause()
        {
            base.OnPause();
            if (mContext != null)
            {
                mContext.EnableBarcodeScanner(false);
            }
        }
    }
}

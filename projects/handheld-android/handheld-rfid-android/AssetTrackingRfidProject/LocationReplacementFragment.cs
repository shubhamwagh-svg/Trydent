using Android.App;
using Android.OS;
using Android.Views;
using Android.Widget;
using Com.Rscja.Deviceapi.Entity;
using System;
using System.Threading.Tasks;

namespace AssetTrackingRfid
{
    public class LocationReplacementFragment : Fragment, IScannableFragment
    {
        private MainActivity mContext;
        private EditText etOldEpc;
        private EditText etNewEpc;
        private EditText etWarehouse;
        private EditText etAisle;
        private EditText etRow;
        private EditText etShelf;
        private EditText etCompartment;
        private Button btnScanNew;
        private Button btnReplace;
        private TextView tvStatus;

        private Button btnRegModeRfid;
        private Button btnRegModeBarcode;
        private TextView tvRegLocationLabel;
        private int locationScanMode = 0; // 0 = RFID, 1 = Barcode

        public override View OnCreateView(LayoutInflater inflater, ViewGroup container, Bundle savedInstanceState)
        {
            return inflater.Inflate(Resource.Layout.location_replacement_layout, container, false);
        }

        public override void OnActivityCreated(Bundle savedInstanceState)
        {
            base.OnActivityCreated(savedInstanceState);
            mContext = (MainActivity)Activity;

            btnRegModeRfid = View.FindViewById<Button>(Resource.Id.btnRegModeRfid);
            btnRegModeBarcode = View.FindViewById<Button>(Resource.Id.btnRegModeBarcode);
            tvRegLocationLabel = View.FindViewById<TextView>(Resource.Id.tvRegLocationLabel);

            etOldEpc = View.FindViewById<EditText>(Resource.Id.etOldEpc);
            etNewEpc = View.FindViewById<EditText>(Resource.Id.etNewEpc);
            etWarehouse = View.FindViewById<EditText>(Resource.Id.etWarehouse);
            etAisle = View.FindViewById<EditText>(Resource.Id.etAisle);
            etRow = View.FindViewById<EditText>(Resource.Id.etRow);
            etShelf = View.FindViewById<EditText>(Resource.Id.etShelf);
            etCompartment = View.FindViewById<EditText>(Resource.Id.etCompartment);

            btnScanNew = View.FindViewById<Button>(Resource.Id.btnScanNew);
            btnReplace = View.FindViewById<Button>(Resource.Id.btnReplace);
            tvStatus = View.FindViewById<TextView>(Resource.Id.tvStatus);

            // Default suggestions
            etWarehouse.Text = "Cold Storage Chamber 1";
            etAisle.Text = "Aisle 01";
            etRow.Text = "Rack A";
            etShelf.Text = "Shelf 01";
            etCompartment.Text = "Bin 01";

            // Dual Scan Mode Segmented Buttons
            btnRegModeRfid.Click += (s, e) => SetScanMode(0);
            btnRegModeBarcode.Click += (s, e) => SetScanMode(1);

            SetScanMode(0); // Default to RFID

            btnScanNew.Click += async (s, e) =>
            {
                if (locationScanMode == 0)
                {
                    await ScanNewTagAsync();
                }
                else
                {
                    tvStatus.Text = "Aim Barcode scanner at rack label...";
                    mContext.barcodeDecoder.StartScan();
                }
            };

            btnReplace.Click += async (s, e) =>
            {
                await SubmitLocationRegistrationAsync();
            };
        }

        private void SetScanMode(int mode)
        {
            locationScanMode = mode;
            if (mode == 0)
            {
                // RFID Mode Active
                if (btnRegModeRfid != null)
                {
                    btnRegModeRfid.SetBackgroundResource(Resource.Drawable.tab_pill_active);
                    btnRegModeRfid.SetTextColor(Android.Graphics.Color.White);
                }
                if (btnRegModeBarcode != null)
                {
                    btnRegModeBarcode.SetBackgroundResource(Resource.Drawable.tab_pill_inactive);
                    btnRegModeBarcode.SetTextColor(Android.Graphics.Color.ParseColor("#94A3B8"));
                }
                if (tvRegLocationLabel != null) tvRegLocationLabel.Text = "1. Scan Location RFID Tag (EPC)";
                if (etNewEpc != null) etNewEpc.Hint = "Scan Location RFID EPC";

                mContext?.EnableBarcodeScanner(false);
                if (tvStatus != null) tvStatus.Text = "Mode: RFID Location Tagging. Ready to scan.";
            }
            else
            {
                // Barcode Mode Active
                if (btnRegModeBarcode != null)
                {
                    btnRegModeBarcode.SetBackgroundResource(Resource.Drawable.tab_pill_active);
                    btnRegModeBarcode.SetTextColor(Android.Graphics.Color.White);
                }
                if (btnRegModeRfid != null)
                {
                    btnRegModeRfid.SetBackgroundResource(Resource.Drawable.tab_pill_inactive);
                    btnRegModeRfid.SetTextColor(Android.Graphics.Color.ParseColor("#94A3B8"));
                }
                if (tvRegLocationLabel != null) tvRegLocationLabel.Text = "1. Scan Location Barcode / QR Code";
                if (etNewEpc != null) etNewEpc.Hint = "Scan or type Location Barcode / QR";

                mContext?.EnableBarcodeScanner(true);
                if (tvStatus != null) tvStatus.Text = "Mode: Barcode / QR Scanner. Point reader at Rack Barcode.";
            }
        }

        private async Task ScanNewTagAsync()
        {
            tvStatus.Text = "Scanning Location RFID tag...";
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
                        etNewEpc.Text = info.EPC;
                        if (string.IsNullOrEmpty(etOldEpc.Text))
                        {
                            etOldEpc.Text = $"CR-01-RK-A{info.EPC.Substring(Math.Max(0, info.EPC.Length - 4))}";
                        }
                        tvStatus.Text = "Location Tag scanned: " + info.EPC;
                        mContext.soundUtils.PlaySound();
                    }
                    else
                    {
                        tvStatus.Text = "No tag detected. Please press scan again.";
                    }
                });
            });
        }

        private async Task SubmitLocationRegistrationAsync()
        {
            string locCode = etOldEpc.Text.Trim();
            string rfidEpc = etNewEpc.Text.Trim();
            string warehouse = etWarehouse.Text.Trim();
            string aisle = etAisle.Text.Trim();
            string row = etRow.Text.Trim();
            string shelf = etShelf.Text.Trim();
            string compartment = etCompartment.Text.Trim();

            if (string.IsNullOrEmpty(rfidEpc))
            {
                Toast.MakeText(mContext, "Please scan or enter Location RFID Tag / Barcode", ToastLength.Short).Show();
                return;
            }

            if (string.IsNullOrEmpty(locCode))
            {
                locCode = $"LOC-{rfidEpc.Substring(Math.Max(0, rfidEpc.Length - 6))}";
                etOldEpc.Text = locCode;
            }

            btnReplace.Enabled = false;
            tvStatus.Text = "Saving location tag registration...";

            bool ok = await mContext.ApiService.CreateWarehouseLocationAsync(
                rfidEpc,
                locCode,
                warehouse,
                aisle,
                row,
                shelf,
                compartment
            );

            btnReplace.Enabled = true;

            if (ok)
            {
                Toast.MakeText(mContext, $"Location {locCode} successfully registered!", ToastLength.Long).Show();
                tvStatus.Text = $"Location registered! Code: {locCode} -> EPC: {rfidEpc}";
                mContext.soundUtils.PlaySound();
                etNewEpc.Text = "";
                etOldEpc.Text = "";
            }
            else
            {
                // Fallback: try update / replacement if already exists
                bool repOk = await mContext.ApiService.LocationReplacementAsync("", locCode, rfidEpc);
                if (repOk)
                {
                    Toast.MakeText(mContext, $"Location {locCode} updated with new tag!", ToastLength.Long).Show();
                    tvStatus.Text = $"Location updated successfully!";
                    mContext.soundUtils.PlaySound();
                    etNewEpc.Text = "";
                }
                else
                {
                    tvStatus.Text = "Registration failed. Check if tag or code already exists.";
                    Toast.MakeText(mContext, "Failed to save location tag", ToastLength.Short).Show();
                }
            }
        }

        // --- IScannableFragment Implementation ---
        public void scan()
        {
            if (locationScanMode == 0)
            {
                Task.Run(async () => await ScanNewTagAsync());
            }
            else
            {
                mContext.barcodeDecoder.StartScan();
            }
        }

        public void OnBarcodeScanned(string barcode)
        {
            mContext.RunOnUiThread(() =>
            {
                etNewEpc.Text = barcode;
                if (string.IsNullOrEmpty(etOldEpc.Text))
                {
                    etOldEpc.Text = barcode;
                }
                tvStatus.Text = "Location Barcode read: " + barcode;
                mContext.soundUtils.PlaySound();
            });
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

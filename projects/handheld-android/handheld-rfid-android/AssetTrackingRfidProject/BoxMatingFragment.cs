using Android.App;
using Android.OS;
using Android.Views;
using Android.Widget;
using Com.Rscja.Deviceapi.Entity;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AssetTrackingRfid
{
    public class BoxMatingFragment : Fragment, IScannableFragment
    {
        private MainActivity mContext;
        private EditText etBoxEpc;
        private Button btnScanBox;
        private Button btnScanStrips;
        private Button btnClear;
        private TextView tvCount;
        private ListView lvStrips;
        private Button btnSubmit;
        private Spinner spnMatingScanMode;

        private List<RfidApiService.MatingChildDto> validStrips = new List<RfidApiService.MatingChildDto>();
        private List<string> rawScannedEpcs = new List<string>();
        private MatingChildAdapter adapter;
        private bool isScanningStrips = false;
        private bool isScanningParent = false;
        private bool isValidating = false;

        // Custom adapter: shows tag Name on line 1, short EPC on line 2
        private class MatingChildAdapter : BaseAdapter
        {
            private readonly List<RfidApiService.MatingChildDto> _items;
            private readonly Android.Content.Context _ctx;
            public MatingChildAdapter(Android.Content.Context ctx, List<RfidApiService.MatingChildDto> items)
            {
                _ctx = ctx;
                _items = items;
            }
            public override int Count => _items.Count;
            public override Java.Lang.Object GetItem(int position) => null;
            public override long GetItemId(int position) => position;
            public override View GetView(int position, View convertView, ViewGroup parent)
            {
                var view = convertView ?? LayoutInflater.From(_ctx).Inflate(Android.Resource.Layout.SimpleListItem2, parent, false);
                var item = _items[position];
                var text1 = view.FindViewById<TextView>(Android.Resource.Id.Text1);
                var text2 = view.FindViewById<TextView>(Android.Resource.Id.Text2);
                // Line 1: display name (or EPC if no name)
                text1.Text = string.IsNullOrEmpty(item.displayName) ? item.epc : item.displayName;
                // Line 2: short EPC (last 12 chars for readability)
                text2.Text = "EPC: " + (item.epc?.Length > 12 ? item.epc.Substring(item.epc.Length - 12) : item.epc);
                return view;
            }
        }

        public override View OnCreateView(LayoutInflater inflater, ViewGroup container, Bundle savedInstanceState)
        {
            return inflater.Inflate(Resource.Layout.box_mating_layout, container, false);
        }

        public override void OnActivityCreated(Bundle savedInstanceState)
        {
            base.OnActivityCreated(savedInstanceState);
            mContext = (MainActivity)Activity;

            etBoxEpc = View.FindViewById<EditText>(Resource.Id.etBoxEpc);
            btnScanBox = View.FindViewById<Button>(Resource.Id.btnScanBox);
            btnScanStrips = View.FindViewById<Button>(Resource.Id.btnScanStrips);
            btnClear = View.FindViewById<Button>(Resource.Id.btnClear);
            tvCount = View.FindViewById<TextView>(Resource.Id.tvCount);
            lvStrips = View.FindViewById<ListView>(Resource.Id.lvStrips);
            btnSubmit = View.FindViewById<Button>(Resource.Id.btnSubmit);
            spnMatingScanMode = View.FindViewById<Spinner>(Resource.Id.spnMatingScanMode);

            // Populate Spinner
            var scanModes = new List<string> { "RFID Tag", "Barcode / QR Code" };
            var modeAdapter = new ArrayAdapter<string>(mContext, Resource.Layout.sweet_spinner_item, scanModes);
            modeAdapter.SetDropDownViewResource(Resource.Layout.sweet_spinner_dropdown_item);
            spnMatingScanMode.Adapter = modeAdapter;

            // Enable or disable barcode hardware scanner based on selection
            spnMatingScanMode.ItemSelected += (s, e) =>
            {
                int mode = spnMatingScanMode.SelectedItemPosition; // 0 = RFID, 1 = Barcode
                if (mode == 1)
                {
                    StopStripsInventory();
                }
                mContext.EnableBarcodeScanner(mode == 1);
            };

            // Default to RFID (disable barcode) on start
            mContext.EnableBarcodeScanner(false);

            adapter = new MatingChildAdapter(mContext, validStrips);
            lvStrips.Adapter = adapter;

            btnScanBox.Click += async (s, e) =>
            {
                await ScanParentBoxAsync();
            };

            btnScanStrips.Click += (s, e) =>
            {
                int mode = spnMatingScanMode.SelectedItemPosition; // 0 = RFID, 1 = Barcode
                if (mode == 1)
                {
                    Toast.MakeText(mContext, "Switch to RFID Tag mode to scan using RFID reader.", ToastLength.Long).Show();
                    return;
                }

                if (isScanningStrips)
                {
                    StopStripsInventory();
                    Task.Run(async () => await ValidateScannedStripsAsync());
                }
                else
                {
                    StartStripsInventory();
                }
            };

            btnClear.Click += (s, e) =>
            {
                ClearData();
            };

            btnSubmit.Click += async (s, e) =>
            {
                await SubmitMatingAsync();
            };
        }

        public override void OnPause()
        {
            StopStripsInventory();
            mContext.EnableBarcodeScanner(false);
            base.OnPause();
        }

        public override void OnResume()
        {
            base.OnResume();
            if (spnMatingScanMode != null)
            {
                mContext.EnableBarcodeScanner(spnMatingScanMode.SelectedItemPosition == 1);
            }
        }

        private void ClearData()
        {
            StopStripsInventory();
            rawScannedEpcs.Clear();
            validStrips.Clear();
            adapter.NotifyDataSetChanged();
            tvCount.Text = "0";
            etBoxEpc.Text = "";
        }

        private async Task ScanParentBoxAsync()
        {
            bool ready = await mContext.EnsureUhfInitializedAsync();
            if (!ready)
            {
                Toast.MakeText(mContext, "UHF hardware not available", ToastLength.Short).Show();
                return;
            }

            Toast.MakeText(mContext, "Scanning Box Tag...", ToastLength.Short).Show();
            isScanningParent = true;

            await Task.Run(async () =>
            {
                UHFTAGInfo info = mContext.uhfAPI.InventorySingleTag();
                if (info != null && !string.IsNullOrEmpty(info.EPC))
                {
                    var tagDto = await mContext.ApiService.GetRfidTagAsync(info.EPC);
                    mContext.RunOnUiThread(() =>
                    {
                        isScanningParent = false;
                        if (tagDto != null && tagDto.tagType == "InnerBox")
                        {
                            etBoxEpc.Text = info.EPC;
                            mContext.soundUtils.PlaySound();
                        }
                        else
                        {
                            Toast.MakeText(mContext, "That tag is not a parent box tag", ToastLength.Short).Show();
                        }
                    });
                }
                else
                {
                    mContext.RunOnUiThread(() =>
                    {
                        isScanningParent = false;
                        Toast.MakeText(mContext, "No box tag detected", ToastLength.Short).Show();
                    });
                }
            });
        }

        private async void StartStripsInventory()
        {
            bool ready = await mContext.EnsureUhfInitializedAsync();
            if (!ready)
            {
                Toast.MakeText(mContext, "UHF hardware not available", ToastLength.Short).Show();
                return;
            }

            if (mContext.uhfAPI.StartInventoryTag())
            {
                isScanningStrips = true;
                btnScanStrips.Text = "Stop RFID (Strips)";
                btnScanStrips.SetBackgroundColor(Android.Graphics.Color.Red);
                btnScanStrips.SetTextColor(Android.Graphics.Color.White);
                
                // Start reader loop
                Thread th = new Thread(new ThreadStart(delegate
                {
                    while (isScanningStrips)
                    {
                        UHFTAGInfo info = mContext.uhfAPI.ReadTagFromBuffer();
                        if (info != null && !string.IsNullOrEmpty(info.EPC))
                        {
                            mContext.RunOnUiThread(() =>
                            {
                                string upper = info.EPC.ToUpper().Trim();
                                if (upper.StartsWith("BOX-") || upper.StartsWith("CARTON-") || upper.StartsWith("LOC-"))
                                {
                                    return; // Skip box/carton/location tags
                                }

                                if (!rawScannedEpcs.Contains(info.EPC) && info.EPC != etBoxEpc.Text)
                                {
                                    rawScannedEpcs.Add(info.EPC);
                                    // Show EPC immediately in list while scanning
                                    validStrips.Add(new RfidApiService.MatingChildDto
                                    {
                                        epc = info.EPC,
                                        displayName = "Scanning... " + info.EPC
                                    });
                                    adapter.NotifyDataSetChanged();
                                    tvCount.Text = rawScannedEpcs.Count.ToString();
                                    mContext.soundUtils.PlaySound();
                                }
                            });
                        }
                        else
                        {
                            Thread.Sleep(5);
                        }
                    }
                }));
                th.IsBackground = true;
                th.Start();
            }
            else
            {
                Toast.MakeText(mContext, "Failed to start RFID scan", ToastLength.Short).Show();
            }
        }

        private void StopStripsInventory()
        {
            if (isScanningStrips)
            {
                isScanningStrips = false;
                mContext.uhfAPI.StopInventory();
                btnScanStrips.Text = "Trigger RFID (Strips)";
                btnScanStrips.SetBackgroundColor(Android.Graphics.Color.ParseColor("#3F51B5"));
                btnScanStrips.SetTextColor(Android.Graphics.Color.ParseColor("#4A90E2"));
            }
        }

        private async Task ValidateScannedStripsAsync()
        {
            if (rawScannedEpcs.Count == 0) return;

            isValidating = true;
            mContext.RunOnUiThread(() =>
            {
                Toast.MakeText(mContext, "Looking up tag names...", ToastLength.Short).Show();
            });

            try
            {
                var valid = await mContext.ApiService.ValidateMatingTagsAsync(rawScannedEpcs, "MedicineStrip");

                mContext.RunOnUiThread(() =>
                {
                    // Replace placeholder EPCs with actual names from API
                    validStrips.Clear();
                    if (valid != null && valid.Count > 0)
                    {
                        validStrips.AddRange(valid);
                    }
                    adapter.NotifyDataSetChanged();
                    tvCount.Text = validStrips.Count.ToString();
                    int ignored = rawScannedEpcs.Count - (valid?.Count ?? 0);
                    if (ignored > 0 && valid?.Count > 0)
                    {
                        Toast.MakeText(mContext, $"{ignored} tags not found in system.", ToastLength.Long).Show();
                    }
                });
            }
            finally
            {
                isValidating = false;
            }
        }

        private async Task SubmitMatingAsync()
        {
            StopStripsInventory();

            if (isValidating)
            {
                Toast.MakeText(mContext, "Please wait for tag lookup/validation to finish", ToastLength.Short).Show();
                return;
            }

            foreach (var v in validStrips)
            {
                if (v.displayName.StartsWith("Scanning...") || v.displayName.StartsWith("Checking barcode..."))
                {
                    Toast.MakeText(mContext, "Please wait for tag lookup to finish", ToastLength.Short).Show();
                    return;
                }
            }

            string parentBox = etBoxEpc.Text.Trim();
            if (string.IsNullOrEmpty(parentBox))
            {
                Toast.MakeText(mContext, "Please scan or enter Parent Box EPC", ToastLength.Short).Show();
                return;
            }

            if (validStrips.Count == 0)
            {
                Toast.MakeText(mContext, "Strips list is empty. Scan at least 1 valid strip tag.", ToastLength.Short).Show();
                return;
            }

            btnSubmit.Enabled = false;
            btnSubmit.Text = "Mating Box...";

            var epcList = new List<string>();
            foreach (var v in validStrips) epcList.Add(v.epc);

            bool success = await mContext.ApiService.BoxMatingAsync(parentBox, epcList);

            btnSubmit.Enabled = true;
            btnSubmit.Text = "Mate Box Hierarchy";

            if (success)
            {
                Toast.MakeText(mContext, $"Box Mated Successfully! {validStrips.Count} strips linked.", ToastLength.Long).Show();
                ClearData();
            }
            else
            {
                Toast.MakeText(mContext, "Mating failed. Please check backend connection.", ToastLength.Long).Show();
            }
        }

        // --- IScannableFragment Implementation ---
        public void scan()
        {
            if (etBoxEpc != null && etBoxEpc.HasFocus)
            {
                Task.Run(async () => await ScanParentBoxAsync());
                return;
            }

            int mode = spnMatingScanMode != null ? spnMatingScanMode.SelectedItemPosition : 0; // 0 = RFID, 1 = Barcode
            if (mode == 1) // Barcode / QR Code mode is selected
            {
                mContext.barcodeDecoder.StartScan();
                return;
            }

            // Physical trigger scan
            if (isScanningStrips)
            {
                StopStripsInventory();
                Task.Run(async () => await ValidateScannedStripsAsync());
            }
            else
            {
                // If box EPC is not scanned, scan box first; else scan strips
                if (string.IsNullOrEmpty(etBoxEpc.Text))
                {
                    Task.Run(async () => await ScanParentBoxAsync());
                }
                else
                {
                    StartStripsInventory();
                }
            }
        }

        public void OnBarcodeScanned(string barcode)
        {
            if (string.IsNullOrEmpty(barcode)) return;
            string cleanBarcode = barcode.Trim();

            int mode = spnMatingScanMode != null ? spnMatingScanMode.SelectedItemPosition : 0;
            if (mode != 1)
            {
                // Ignore barcode scans when not in Barcode mode
                return;
            }

            mContext.RunOnUiThread(() =>
            {
                // Parent box collision check
                if (!string.IsNullOrEmpty(etBoxEpc.Text) && etBoxEpc.Text.Equals(cleanBarcode, StringComparison.OrdinalIgnoreCase))
                {
                    Toast.MakeText(mContext, "Child tag cannot be the same as parent box", ToastLength.Short).Show();
                    return;
                }

                // Prefix checks (no BOX-, CARTON-, LOC-)
                string upper = cleanBarcode.ToUpper();
                if (upper.StartsWith("BOX-") || upper.StartsWith("CARTON-") || upper.StartsWith("LOC-"))
                {
                    Toast.MakeText(mContext, "Mating child tags cannot start with BOX-, CARTON- or LOC-", ToastLength.Short).Show();
                    return;
                }

                // Duplicate check
                if (rawScannedEpcs.Contains(cleanBarcode))
                {
                    Toast.MakeText(mContext, "Tag already scanned", ToastLength.Short).Show();
                    return;
                }

                // Add to list with temporary status
                rawScannedEpcs.Add(cleanBarcode);
                validStrips.Add(new RfidApiService.MatingChildDto
                {
                    epc = cleanBarcode,
                    displayName = "Checking barcode... " + cleanBarcode
                });
                adapter.NotifyDataSetChanged();
                tvCount.Text = rawScannedEpcs.Count.ToString();
                mContext.soundUtils.PlaySound();

                // Trigger validation of the newly added barcode
                Task.Run(async () => await ValidateScannedStripsAsync());
            });
        }
    }
}

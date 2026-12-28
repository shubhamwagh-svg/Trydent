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
    public class LocationMappingFragment : Fragment, IScannableFragment
    {
        private MainActivity mContext;
        private EditText etLocationEpc;
        private Button btnScanLocation;
        private EditText etItemEpc;
        private Button btnScanItem;
        private Button btnMap;
        private TextView tvStatus;
        private ListView lvAssets;
        private TextView tvAssetCount;
        private List<RfidApiService.ResolvedAssetDto> resolvedAssets = new List<RfidApiService.ResolvedAssetDto>();
        private ResolvedAssetAdapter adapter;
        private Button btnModeRfid;
        private Button btnModeBarcode;
        private TextView tvLocationLabel;
        private int locationScanMode = 0; // 0 = RFID, 1 = Barcode

        private List<string> rawScannedEpcs = new List<string>();
        private bool isScanningItems = false;

        private class ResolvedAssetAdapter : BaseAdapter
        {
            private readonly List<RfidApiService.ResolvedAssetDto> _items;
            private readonly Android.Content.Context _ctx;
            public ResolvedAssetAdapter(Android.Content.Context ctx, List<RfidApiService.ResolvedAssetDto> items)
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
                
                text1.Text = $"{item.name} [{item.type}]";
                text1.SetTextColor(Android.Graphics.Color.ParseColor("#F8FAFC"));
                text2.Text = "EPC: " + (item.epc?.Length > 12 ? item.epc.Substring(item.epc.Length - 12) : item.epc);
                text2.SetTextColor(Android.Graphics.Color.ParseColor("#38BDF8"));
                return view;
            }
        }

        public override View OnCreateView(LayoutInflater inflater, ViewGroup container, Bundle savedInstanceState)
        {
            return inflater.Inflate(Resource.Layout.location_mapping_layout, container, false);
        }

        public override void OnActivityCreated(Bundle savedInstanceState)
        {
            base.OnActivityCreated(savedInstanceState);
            mContext = (MainActivity)Activity;

            etLocationEpc = View.FindViewById<EditText>(Resource.Id.etLocationEpc);
            btnScanLocation = View.FindViewById<Button>(Resource.Id.btnScanLocation);
            etItemEpc = View.FindViewById<EditText>(Resource.Id.etItemEpc);
            btnScanItem = View.FindViewById<Button>(Resource.Id.btnScanItem);
            btnMap = View.FindViewById<Button>(Resource.Id.btnMap);
            tvStatus = View.FindViewById<TextView>(Resource.Id.tvStatus);
            lvAssets = View.FindViewById<ListView>(Resource.Id.lvAssets);
            tvAssetCount = View.FindViewById<TextView>(Resource.Id.tvAssetCount);
            btnModeRfid = View.FindViewById<Button>(Resource.Id.btnModeRfid);
            btnModeBarcode = View.FindViewById<Button>(Resource.Id.btnModeBarcode);
            tvLocationLabel = View.FindViewById<TextView>(Resource.Id.tvLocationLabel);

            // Setup Segmented Dual Scanning Options
            btnModeRfid.Click += (s, e) => SetScanMode(0);
            btnModeBarcode.Click += (s, e) => SetScanMode(1);

            SetScanMode(0); // Default to RFID

            adapter = new ResolvedAssetAdapter(mContext, resolvedAssets);
            lvAssets.Adapter = adapter;

            btnScanLocation.Click += async (s, e) =>
            {
                if (locationScanMode == 0) // RFID
                {
                    await ScanTagAsync(etLocationEpc, "Location Tag");
                }
                else // Barcode
                {
                    tvStatus.Text = "Aim Barcode scanner at rack label...";
                    mContext.barcodeDecoder.StartScan();
                }
            };

            btnScanItem.Click += (s, e) =>
            {
                if (locationScanMode == 0) // RFID
                {
                    if (isScanningItems)
                    {
                        StopItemsInventory();
                        Task.Run(async () => await ResolveScannedItemsAsync());
                    }
                    else
                    {
                        StartItemsInventory();
                    }
                }
                else // Barcode
                {
                    tvStatus.Text = "Aim Barcode scanner at item code...";
                    mContext.barcodeDecoder.StartScan();
                }
            };

            etItemEpc.EditorAction += (s, e) =>
            {
                if (e.ActionId == Android.Views.InputMethods.ImeAction.Done || e.ActionId == Android.Views.InputMethods.ImeAction.Next)
                {
                    string input = etItemEpc.Text.Trim();
                    if (!string.IsNullOrEmpty(input) && !rawScannedEpcs.Contains(input))
                    {
                        rawScannedEpcs.Add(input);
                        resolvedAssets.Add(new RfidApiService.ResolvedAssetDto
                        {
                            epc = input,
                            name = "Resolving manual input... " + input,
                            type = "Manual"
                        });
                        adapter.NotifyDataSetChanged();
                        tvAssetCount.Text = rawScannedEpcs.Count.ToString();
                        etItemEpc.Text = "";
                        Task.Run(async () => await ResolveScannedItemsAsync());
                    }
                }
            };

            btnMap.Click += async (s, e) =>
            {
                await SubmitMappingAsync();
            };
        }

        private async Task ScanTagAsync(EditText targetField, string label)
        {
            tvStatus.Text = $"Scanning {label}...";
            bool ready = await mContext.EnsureUhfInitializedAsync();
            if (!ready)
            {
                SweetAlert.Show(mContext, "Error", "UHF hardware not available", SweetAlert.AlertType.Error);
                return;
            }

            await Task.Run(async () =>
            {
                UHFTAGInfo info = mContext.uhfAPI.InventorySingleTag();
                if (info != null && !string.IsNullOrEmpty(info.EPC))
                {
                    if (label == "Location Tag")
                    {
                        var tagDto = await mContext.ApiService.GetRfidTagAsync(info.EPC);
                        mContext.RunOnUiThread(() =>
                        {
                            if (tagDto != null && !string.IsNullOrEmpty(tagDto.tagType) &&
                                (tagDto.tagType.Equals("ShelfLocation", StringComparison.OrdinalIgnoreCase) ||
                                 tagDto.tagType.Equals("GateLocation", StringComparison.OrdinalIgnoreCase) ||
                                 tagDto.tagType.Equals("RetailLocation", StringComparison.OrdinalIgnoreCase)))
                            {
                                targetField.Text = info.EPC;
                                tvStatus.Text = $"{label} scanned successfully!";
                                mContext.soundUtils.PlaySound();
                            }
                            else
                            {
                                SweetAlert.Show(mContext, "Error", "Tag is not for location", SweetAlert.AlertType.Error);
                                targetField.Text = "";
                                tvStatus.Text = "Invalid location tag scanned.";
                            }
                        });
                    }
                }
                else
                {
                    mContext.RunOnUiThread(() =>
                    {
                        tvStatus.Text = $"No {label} detected. Please try again.";
                    });
                }
            });
        }

        private async void StartItemsInventory()
        {
            bool ready = await mContext.EnsureUhfInitializedAsync();
            if (!ready)
            {
                Toast.MakeText(mContext, "UHF hardware not available", ToastLength.Short).Show();
                return;
            }

            if (mContext.uhfAPI.StartInventoryTag())
            {
                isScanningItems = true;
                btnScanItem.Text = "Stop Scan";
                btnScanItem.SetBackgroundColor(Android.Graphics.Color.Red);
                btnScanItem.SetTextColor(Android.Graphics.Color.White);
                
                // Start reader loop
                System.Threading.Thread th = new System.Threading.Thread(new System.Threading.ThreadStart(delegate
                {
                    while (isScanningItems)
                    {
                        UHFTAGInfo info = mContext.uhfAPI.ReadTagFromBuffer();
                        if (info != null && !string.IsNullOrEmpty(info.EPC))
                        {
                            mContext.RunOnUiThread(() =>
                            {
                                string upper = info.EPC.ToUpper().Trim();
                                if (upper.StartsWith("LOC-"))
                                {
                                    return; // Skip location tags during item scanning
                                }

                                if (!rawScannedEpcs.Contains(info.EPC) && info.EPC != etLocationEpc.Text)
                                {
                                    rawScannedEpcs.Add(info.EPC);
                                    resolvedAssets.Add(new RfidApiService.ResolvedAssetDto
                                    {
                                        epc = info.EPC,
                                        name = "Resolving... " + info.EPC,
                                        type = "Unknown"
                                    });
                                    adapter.NotifyDataSetChanged();
                                    tvAssetCount.Text = rawScannedEpcs.Count.ToString();
                                    mContext.soundUtils.PlaySound();
                                }
                            });
                        }
                        else
                        {
                            System.Threading.Thread.Sleep(5);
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

        private void StopItemsInventory()
        {
            if (isScanningItems)
            {
                isScanningItems = false;
                mContext.uhfAPI.StopInventory();
                btnScanItem.Text = "Scan Item";
                btnScanItem.SetBackgroundResource(Resource.Drawable.sweet_login_btn_bg);
                btnScanItem.SetTextColor(Android.Graphics.Color.White);
            }
        }

        private async Task ResolveScannedItemsAsync()
        {
            var currentEpcs = new List<string>(rawScannedEpcs);
            if (currentEpcs.Count == 0) return;

            var tasks = new List<Task<List<RfidApiService.ResolvedAssetDto>>>();
            foreach (var epc in currentEpcs)
            {
                tasks.Add(mContext.ApiService.ResolveAssetsAsync(epc));
            }

            var results = await Task.WhenAll(tasks);
            var tempResolved = new List<RfidApiService.ResolvedAssetDto>();

            for (int i = 0; i < currentEpcs.Count; i++)
            {
                var epc = currentEpcs[i];
                var assets = results[i];
                if (assets != null && assets.Count > 0)
                {
                    tempResolved.AddRange(assets);
                }
                else
                {
                    tempResolved.Add(new RfidApiService.ResolvedAssetDto
                    {
                        epc = epc,
                        name = "Unknown Tag",
                        type = "Unresolved"
                    });
                }
            }

            mContext.RunOnUiThread(() =>
            {
                resolvedAssets.Clear();
                resolvedAssets.AddRange(tempResolved);
                adapter.NotifyDataSetChanged();
                tvAssetCount.Text = resolvedAssets.Count.ToString();
            });
        }

        private void ClearData()
        {
            StopItemsInventory();
            rawScannedEpcs.Clear();
            resolvedAssets.Clear();
            adapter.NotifyDataSetChanged();
            tvAssetCount.Text = "0";
            etItemEpc.Text = "";
            etLocationEpc.Text = "";
        }

        private async Task SubmitMappingAsync()
        {
            StopItemsInventory();

            string location = etLocationEpc.Text.Trim();
            if (string.IsNullOrEmpty(location))
            {
                SweetAlert.Show(mContext, "Warning", "Location EPC or Code is required", SweetAlert.AlertType.Warning);
                return;
            }

            if (rawScannedEpcs.Count == 0)
            {
                SweetAlert.Show(mContext, "Warning", "Scanned items list is empty. Scan at least 1 item tag.", SweetAlert.AlertType.Warning);
                return;
            }

            btnMap.Enabled = false;
            tvStatus.Text = "Submitting location mapping to API...";

            var result = await mContext.ApiService.LocationMappingAsync(location, rawScannedEpcs);

            btnMap.Enabled = true;

            if (result != null)
            {
                SweetAlert.Show(mContext, "Success", $"Mapped! {result.stripsUpdatedCount} strips updated.", SweetAlert.AlertType.Success);
                ClearData();
                tvStatus.Text = $"Mapped to Rack {result.locationCode}. Ready for next slot.";
            }
            else
            {
                tvStatus.Text = "Mapping upload failed. Try again.";
                SweetAlert.Show(mContext, "Error", "Failed to map location", SweetAlert.AlertType.Error);
            }
        }

        private void SetScanMode(int mode)
        {
            locationScanMode = mode;
            if (mode == 0)
            {
                // RFID Mode Active
                if (btnModeRfid != null)
                {
                    btnModeRfid.SetBackgroundResource(Resource.Drawable.tab_pill_active);
                    btnModeRfid.SetTextColor(Android.Graphics.Color.White);
                }
                if (btnModeBarcode != null)
                {
                    btnModeBarcode.SetBackgroundResource(Resource.Drawable.tab_pill_inactive);
                    btnModeBarcode.SetTextColor(Android.Graphics.Color.ParseColor("#94A3B8"));
                }
                if (tvLocationLabel != null) tvLocationLabel.Text = "1. Scan Cold Storage RFID Location Tag";
                if (etLocationEpc != null) etLocationEpc.Hint = "Scan Location RFID EPC";

                mContext?.EnableBarcodeScanner(false);
                if (tvStatus != null) tvStatus.Text = "Mode: RFID UHF Location Tagging. Ready to scan.";
            }
            else
            {
                // Barcode Mode Active
                StopItemsInventory();

                if (btnModeBarcode != null)
                {
                    btnModeBarcode.SetBackgroundResource(Resource.Drawable.tab_pill_active);
                    btnModeBarcode.SetTextColor(Android.Graphics.Color.White);
                }
                if (btnModeRfid != null)
                {
                    btnModeRfid.SetBackgroundResource(Resource.Drawable.tab_pill_inactive);
                    btnModeRfid.SetTextColor(Android.Graphics.Color.ParseColor("#94A3B8"));
                }
                if (tvLocationLabel != null) tvLocationLabel.Text = "1. Scan Cold Storage Location Barcode / QR";
                if (etLocationEpc != null) etLocationEpc.Hint = "Scan or type Location Barcode / QR";

                mContext?.EnableBarcodeScanner(true);
                if (tvStatus != null) tvStatus.Text = "Mode: Barcode / QR Code Scanner. Point reader at Rack Barcode.";
            }
        }

        // --- IScannableFragment Implementation ---
        public void scan()
        {
            if (etLocationEpc != null && etLocationEpc.HasFocus)
            {
                mContext.RunOnUiThread(() =>
                {
                    if (locationScanMode == 0)
                    {
                        Task.Run(async () => await ScanTagAsync(etLocationEpc, "Location Tag"));
                    }
                    else
                    {
                        tvStatus.Text = "Triggering Barcode Scan...";
                        mContext.barcodeDecoder.StartScan();
                    }
                });
                return;
            }

            // Otherwise, scan items
            if (locationScanMode == 1) // Barcode
            {
                mContext.barcodeDecoder.StartScan();
            }
            else // RFID continuous toggle
            {
                if (isScanningItems)
                {
                    StopItemsInventory();
                    Task.Run(async () => await ResolveScannedItemsAsync());
                }
                else
                {
                    StartItemsInventory();
                }
            }
        }

        public async void OnBarcodeScanned(string barcode)
        {
            if (string.IsNullOrEmpty(barcode)) return;
            barcode = barcode.Trim();

            if (locationScanMode == 1) // Barcode / QR Code mode is selected
            {
                if (etLocationEpc != null && etLocationEpc.HasFocus)
                {
                    mContext.RunOnUiThread(() => tvStatus.Text = "Validating scanned barcode location...");
                    try
                    {
                        var locDto = await mContext.ApiService.ValidateLocationAsync(barcode);
                        mContext.RunOnUiThread(() =>
                        {
                            if (locDto != null)
                            {
                                etLocationEpc.Text = barcode;
                                tvStatus.Text = $"Location {locDto.locationCode} scanned successfully!";
                                mContext.soundUtils.PlaySound();
                            }
                            else
                            {
                                SweetAlert.Show(mContext, "Error", "Tag is not for location", SweetAlert.AlertType.Error);
                                etLocationEpc.Text = "";
                                tvStatus.Text = "Invalid location barcode scanned.";
                            }
                        });
                    }
                    catch (Exception ex)
                    {
                        mContext.RunOnUiThread(() =>
                        {
                            SweetAlert.Show(mContext, "Error", "Validation Error: " + ex.Message, SweetAlert.AlertType.Error);
                            tvStatus.Text = "Error during validation.";
                        });
                    }
                }
                else
                {
                    // Item barcode scan
                    mContext.RunOnUiThread(() =>
                    {
                        if (rawScannedEpcs.Contains(barcode))
                        {
                            Toast.MakeText(mContext, "Item already scanned", ToastLength.Short).Show();
                            return;
                        }

                        rawScannedEpcs.Add(barcode);
                        resolvedAssets.Add(new RfidApiService.ResolvedAssetDto
                        {
                            epc = barcode,
                            name = "Resolving barcode... " + barcode,
                            type = "Unknown"
                        });
                        adapter.NotifyDataSetChanged();
                        tvAssetCount.Text = rawScannedEpcs.Count.ToString();
                        mContext.soundUtils.PlaySound();

                        Task.Run(async () => await ResolveScannedItemsAsync());
                    });
                }
            }
        }

        public override void OnPause()
        {
            StopItemsInventory();
            base.OnPause();
            if (mContext != null)
            {
                mContext.EnableBarcodeScanner(false);
            }
        }
    }
}

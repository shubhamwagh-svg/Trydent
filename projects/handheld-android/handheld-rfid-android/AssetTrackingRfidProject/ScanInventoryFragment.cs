using Android.App;
using Android.Content;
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
    public class ScanInventoryFragment : Fragment, IScannableFragment
    {
        private MainActivity mContext;
        private Button btnScanInventory;
        private ListView lvScannedInventoryAssets;
        private TextView tvScannedInventoryAssetCount;
        private TextView tvScanInventoryStatus;

        private List<string> rawScannedEpcs = new List<string>();
        private List<RfidApiService.ResolvedAssetDto> resolvedAssets = new List<RfidApiService.ResolvedAssetDto>();
        private ResolvedAssetAdapter adapter;
        private bool isScanning = false;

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
                text2.Text = "EPC: " + (item.epc?.Length > 12 ? item.epc.Substring(item.epc.Length - 12) : item.epc);
                return view;
            }
        }

        public override View OnCreateView(LayoutInflater inflater, ViewGroup container, Bundle savedInstanceState)
        {
            return inflater.Inflate(Resource.Layout.scan_inventory_layout, container, false);
        }

        public override void OnActivityCreated(Bundle savedInstanceState)
        {
            base.OnActivityCreated(savedInstanceState);
            mContext = (MainActivity)Activity;

            btnScanInventory = View.FindViewById<Button>(Resource.Id.btnScanInventory);
            lvScannedInventoryAssets = View.FindViewById<ListView>(Resource.Id.lvScannedInventoryAssets);
            tvScannedInventoryAssetCount = View.FindViewById<TextView>(Resource.Id.tvScannedInventoryAssetCount);
            tvScanInventoryStatus = View.FindViewById<TextView>(Resource.Id.tvScanInventoryStatus);

            adapter = new ResolvedAssetAdapter(mContext, resolvedAssets);
            lvScannedInventoryAssets.Adapter = adapter;

            btnScanInventory.Click += (s, e) =>
            {
                if (isScanning)
                {
                    StopScanning();
                }
                else
                {
                    StartScanning();
                }
            };
        }

        public void scan()
        {
            mContext.RunOnUiThread(() =>
            {
                if (isScanning)
                {
                    StopScanning();
                }
                else
                {
                    StartScanning();
                }
            });
        }

        public void OnBarcodeScanned(string barcode)
        {
            if (string.IsNullOrEmpty(barcode)) return;
            barcode = barcode.Trim();

            mContext.RunOnUiThread(() =>
            {
                if (rawScannedEpcs.Contains(barcode)) return;
                
                rawScannedEpcs.Add(barcode);
                resolvedAssets.Add(new RfidApiService.ResolvedAssetDto
                {
                    epc = barcode,
                    name = "Resolving barcode... " + barcode,
                    type = "Unknown"
                });
                adapter.NotifyDataSetChanged();
                tvScannedInventoryAssetCount.Text = rawScannedEpcs.Count.ToString();
                mContext.soundUtils.PlaySound();

                Task.Run(async () => await ResolveScannedItemsAsync());
            });
        }

        private async void StartScanning()
        {
            bool ready = await mContext.EnsureUhfInitializedAsync();
            if (!ready)
            {
                SweetAlert.Show(mContext, "Error", "UHF Hardware not available", SweetAlert.AlertType.Error);
                return;
            }

            rawScannedEpcs.Clear();
            resolvedAssets.Clear();
            adapter.NotifyDataSetChanged();
            tvScannedInventoryAssetCount.Text = "0";

            if (mContext.uhfAPI.StartInventoryTag())
            {
                isScanning = true;
                btnScanInventory.Text = "Stop Scanning";
                btnScanInventory.SetBackgroundColor(Android.Graphics.Color.Red);
                btnScanInventory.SetTextColor(Android.Graphics.Color.White);
                tvScanInventoryStatus.Text = "Scanning tags in auto mode...";

                System.Threading.Thread th = new System.Threading.Thread(new System.Threading.ThreadStart(delegate
                {
                    while (isScanning)
                    {
                        UHFTAGInfo info = mContext.uhfAPI.ReadTagFromBuffer();
                        if (info != null && !string.IsNullOrEmpty(info.EPC))
                        {
                            mContext.RunOnUiThread(() =>
                            {
                                string epc = info.EPC.ToUpper().Trim();
                                // Skip location tags during inventory scan
                                if (epc.StartsWith("LOC-")) return;

                                if (!rawScannedEpcs.Contains(info.EPC))
                                {
                                    rawScannedEpcs.Add(info.EPC);
                                    resolvedAssets.Add(new RfidApiService.ResolvedAssetDto
                                    {
                                        epc = info.EPC,
                                        name = "Resolving... " + info.EPC,
                                        type = "Unknown"
                                    });
                                    adapter.NotifyDataSetChanged();
                                    tvScannedInventoryAssetCount.Text = rawScannedEpcs.Count.ToString();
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
                Toast.MakeText(mContext, "Failed to start RFID inventory", ToastLength.Short).Show();
            }
        }

        private async void StopScanning()
        {
            if (isScanning)
            {
                isScanning = false;
                mContext.uhfAPI.StopInventory();
                btnScanInventory.Text = "Start Scanning";
                btnScanInventory.SetBackgroundResource(Resource.Drawable.sweet_login_btn_bg);
                btnScanInventory.SetTextColor(Android.Graphics.Color.White);
                tvScanInventoryStatus.Text = "Resolving asset details...";

                await ResolveScannedItemsAsync();

                if (rawScannedEpcs.Count > 0)
                {
                    tvScanInventoryStatus.Text = "Showing location mapping selection...";
                    await ShowLocationMappingDialogAsync();
                }
                else
                {
                    tvScanInventoryStatus.Text = "No items scanned.";
                    SweetAlert.Show(mContext, "Info", "No tags scanned during this inventory run.", SweetAlert.AlertType.Info);
                }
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

            var uniqueResolved = tempResolved.GroupBy(a => a.epc).Select(g => g.First()).ToList();

            mContext.RunOnUiThread(() =>
            {
                resolvedAssets.Clear();
                resolvedAssets.AddRange(uniqueResolved);
                adapter.NotifyDataSetChanged();
                tvScannedInventoryAssetCount.Text = resolvedAssets.Count.ToString();
            });
        }

        private async Task ShowLocationMappingDialogAsync()
        {
            tvScanInventoryStatus.Text = "Loading locations from server...";
            var locations = await mContext.ApiService.GetWarehouseLocationsAsync();
            tvScanInventoryStatus.Text = "Select location to map scanned tags.";

            mContext.RunOnUiThread(() =>
            {
                var builder = new AlertDialog.Builder(mContext);
                var dialogView = mContext.LayoutInflater.Inflate(Android.Resource.Layout.SimpleSpinnerItem, null); // Placeholder, we'll build a custom container layout dynamically for neat UI
                
                // Create custom view for dialog dynamically
                var container = new LinearLayout(mContext);
                container.Orientation = Orientation.Vertical;
                container.SetPadding(40, 30, 40, 30);

                var tvHeader = new TextView(mContext);
                tvHeader.Text = $"Map {rawScannedEpcs.Count} Scanned Tags";
                tvHeader.TextSize = 16;
                tvHeader.SetTextColor(Android.Graphics.Color.White);
                tvHeader.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
                tvHeader.SetPadding(0, 0, 0, 20);
                container.AddView(tvHeader);

                var tvSelectLabel = new TextView(mContext);
                tvSelectLabel.Text = "Select Warehouse Location:";
                tvSelectLabel.SetTextColor(Android.Graphics.Color.Gray);
                tvSelectLabel.TextSize = 13;
                container.AddView(tvSelectLabel);

                var spinner = new Spinner(mContext);
                spinner.SetPadding(0, 10, 0, 20);
                var locCodes = locations.Select(l => l.locationCode).ToList();
                if (locCodes.Count == 0)
                {
                    locCodes.Add("No locations registered");
                }
                var spinnerAdapter = new ArrayAdapter<string>(mContext, Android.Resource.Layout.SimpleSpinnerItem, locCodes);
                spinnerAdapter.SetDropDownViewResource(Android.Resource.Layout.SimpleSpinnerDropDownItem);
                spinner.Adapter = spinnerAdapter;
                container.AddView(spinner);

                var btnAddAnotherLocation = new Button(mContext);
                btnAddAnotherLocation.Text = "Add Another Location";
                btnAddAnotherLocation.SetTextColor(Android.Graphics.Color.ParseColor("#0EA5E9"));
                btnAddAnotherLocation.SetBackgroundDrawable(null);
                btnAddAnotherLocation.SetPadding(0, 10, 0, 20);
                btnAddAnotherLocation.Gravity = GravityFlags.Left | GravityFlags.CenterVertical;
                container.AddView(btnAddAnotherLocation);

                builder.SetView(container);
                builder.SetCancelable(false);

                var alertDialog = builder.Create();
                alertDialog.Window.SetBackgroundDrawable(new Android.Graphics.Drawables.ColorDrawable(Android.Graphics.Color.ParseColor("#111827"))); // premium dark bg matching alert styles

                alertDialog.SetButton((int)DialogButtonType.Positive, "Confirm Mapping", async (s, ev) =>
                {
                    string selectedLoc = spinner.SelectedItem?.ToString();
                    if (string.IsNullOrEmpty(selectedLoc) || selectedLoc == "No locations registered")
                    {
                        SweetAlert.Show(mContext, "Warning", "Please select a valid location code.", SweetAlert.AlertType.Warning);
                        return;
                    }

                    alertDialog.Dismiss();
                    await SubmitMappingAsync(selectedLoc);
                });

                alertDialog.SetButton((int)DialogButtonType.Negative, "Cancel", (s, ev) =>
                {
                    alertDialog.Dismiss();
                    tvScanInventoryStatus.Text = "Mapping canceled. Scanned items kept in list.";
                });

                btnAddAnotherLocation.Click += (s, ev) =>
                {
                    alertDialog.Dismiss();
                    ShowRegisterLocationDialog();
                };

                alertDialog.Show();
            });
        }

        private void ShowRegisterLocationDialog()
        {
            mContext.RunOnUiThread(() =>
            {
                var builder = new AlertDialog.Builder(mContext);
                
                var scroll = new ScrollView(mContext);
                var container = new LinearLayout(mContext);
                container.Orientation = Orientation.Vertical;
                container.SetPadding(40, 30, 40, 30);
                scroll.AddView(container);

                var tvHeader = new TextView(mContext);
                tvHeader.Text = "Register New Location & Map";
                tvHeader.TextSize = 16;
                tvHeader.SetTextColor(Android.Graphics.Color.White);
                tvHeader.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
                tvHeader.SetPadding(0, 0, 0, 20);
                container.AddView(tvHeader);

                // Location fields
                var etLocCode = CreateDialogEditText("Location Code (e.g. GW-A15-RB-S3-C1)");
                container.AddView(etLocCode);

                var etWarehouse = CreateDialogEditText("Warehouse Name");
                container.AddView(etWarehouse);

                var etAisle = CreateDialogEditText("Aisle");
                container.AddView(etAisle);

                var etRow = CreateDialogEditText("Row");
                container.AddView(etRow);

                var etShelf = CreateDialogEditText("Shelf");
                container.AddView(etShelf);

                var etCompartment = CreateDialogEditText("Compartment");
                container.AddView(etCompartment);

                // Scanning RFID for location
                var layoutRfidScan = new LinearLayout(mContext);
                layoutRfidScan.Orientation = Orientation.Horizontal;
                layoutRfidScan.SetPadding(0, 0, 0, 20);

                var etRfidEpc = new EditText(mContext);
                etRfidEpc.Hint = "Location RFID EPC";
                etRfidEpc.SetTextColor(Android.Graphics.Color.White);
                etRfidEpc.SetHintTextColor(Android.Graphics.Color.Gray);
                etRfidEpc.TextSize = 14;
                var layoutParams = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1.0f);
                etRfidEpc.LayoutParameters = layoutParams;
                layoutRfidScan.AddView(etRfidEpc);

                var btnScanLocTag = new Button(mContext);
                btnScanLocTag.Text = "Scan";
                btnScanLocTag.SetTextColor(Android.Graphics.Color.White);
                btnScanLocTag.SetBackgroundResource(Resource.Drawable.sweet_login_btn_bg);
                var btnParams = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent);
                btnParams.LeftMargin = 10;
                btnScanLocTag.LayoutParameters = btnParams;
                layoutRfidScan.AddView(btnScanLocTag);

                container.AddView(layoutRfidScan);

                builder.SetView(scroll);
                builder.SetCancelable(false);

                var regDialog = builder.Create();
                regDialog.Window.SetBackgroundDrawable(new Android.Graphics.Drawables.ColorDrawable(Android.Graphics.Color.ParseColor("#111827")));

                btnScanLocTag.Click += async (s, ev) =>
                {
                    btnScanLocTag.Enabled = false;
                    btnScanLocTag.Text = "...";
                    bool isReady = await mContext.EnsureUhfInitializedAsync();
                    if (!isReady)
                    {
                        Toast.MakeText(mContext, "UHF Hardware not initialized", ToastLength.Short).Show();
                        btnScanLocTag.Enabled = true;
                        btnScanLocTag.Text = "Scan";
                        return;
                    }

                    await Task.Run(() =>
                    {
                        UHFTAGInfo tagInfo = mContext.uhfAPI.InventorySingleTag();
                        mContext.RunOnUiThread(() =>
                        {
                            if (tagInfo != null && !string.IsNullOrEmpty(tagInfo.EPC))
                            {
                                etRfidEpc.Text = tagInfo.EPC;
                                mContext.soundUtils.PlaySound();
                            }
                            else
                            {
                                Toast.MakeText(mContext, "No tag detected. Please scan again.", ToastLength.Short).Show();
                            }
                            btnScanLocTag.Enabled = true;
                            btnScanLocTag.Text = "Scan";
                        });
                    });
                };

                regDialog.SetButton((int)DialogButtonType.Positive, "Register & Map", async (s, ev) =>
                {
                    string locCode = etLocCode.Text.Trim();
                    string wh = etWarehouse.Text.Trim();
                    string aisle = etAisle.Text.Trim();
                    string row = etRow.Text.Trim();
                    string shelf = etShelf.Text.Trim();
                    string comp = etCompartment.Text.Trim();
                    string epc = etRfidEpc.Text.Trim();

                    if (string.IsNullOrEmpty(locCode) || string.IsNullOrEmpty(epc))
                    {
                        SweetAlert.Show(mContext, "Warning", "Location Code and RFID EPC are required.", SweetAlert.AlertType.Warning);
                        return;
                    }

                    regDialog.Dismiss();
                    tvScanInventoryStatus.Text = "Registering location: " + locCode;

                    bool registered = await mContext.ApiService.CreateWarehouseLocationAsync(epc, locCode, wh, aisle, row, shelf, comp);
                    if (registered)
                    {
                        await SubmitMappingAsync(locCode);
                    }
                    else
                    {
                        tvScanInventoryStatus.Text = "Registration failed.";
                        SweetAlert.Show(mContext, "Error", "Failed to register new location. Code or EPC might already exist.", SweetAlert.AlertType.Error);
                    }
                });

                regDialog.SetButton((int)DialogButtonType.Negative, "Back", (s, ev) =>
                {
                    regDialog.Dismiss();
                    Task.Run(async () => await ShowLocationMappingDialogAsync());
                });

                regDialog.Show();
            });
        }

        private EditText CreateDialogEditText(string hint)
        {
            var et = new EditText(mContext);
            et.Hint = hint;
            et.SetTextColor(Android.Graphics.Color.White);
            et.SetHintTextColor(Android.Graphics.Color.Gray);
            et.TextSize = 14;
            et.SetPadding(10, 15, 10, 15);
            var layoutParams = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
            layoutParams.BottomMargin = 20;
            et.LayoutParameters = layoutParams;
            return et;
        }

        private async Task SubmitMappingAsync(string locationCode)
        {
            tvScanInventoryStatus.Text = $"Mapping scanned items to {locationCode}...";
            var result = await mContext.ApiService.LocationMappingAsync(locationCode, rawScannedEpcs);

            mContext.RunOnUiThread(() =>
            {
                if (result != null)
                {
                    SweetAlert.Show(mContext, "Success", $"Mapped! {result.stripsUpdatedCount} strips updated to Rack {result.locationCode}.", SweetAlert.AlertType.Success);
                    
                    rawScannedEpcs.Clear();
                    resolvedAssets.Clear();
                    adapter.NotifyDataSetChanged();
                    tvScannedInventoryAssetCount.Text = "0";
                    tvScanInventoryStatus.Text = $"Successfully mapped to Rack {result.locationCode}.";
                }
                else
                {
                    tvScanInventoryStatus.Text = "Mapping submission failed.";
                    SweetAlert.Show(mContext, "Error", "Failed to map scanned tags to location.", SweetAlert.AlertType.Error);
                }
            });
        }

        public override void OnPause()
        {
            if (isScanning)
            {
                StopScanning();
            }
            base.OnPause();
        }
    }
}

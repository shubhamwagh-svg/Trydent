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
    public class CartonMatingFragment : Fragment, IScannableFragment
    {
        private MainActivity mContext;
        private EditText etCartonEpc;
        private Button btnScanCarton;
        private Button btnScanBoxes;
        private Button btnClear;
        private TextView tvCount;
        private ListView lvBoxes;
        private Button btnSubmit;

        private List<RfidApiService.MatingChildDto> validBoxes = new List<RfidApiService.MatingChildDto>();
        private List<string> rawScannedEpcs = new List<string>();
        private MatingChildAdapter adapter;
        private bool isScanningBoxes = false;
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
                // Line 1: display name (box name, or EPC if no name)
                text1.Text = string.IsNullOrEmpty(item.displayName) ? item.epc : item.displayName;
                // Line 2: short EPC (last 12 chars for readability)
                text2.Text = "EPC: " + (item.epc?.Length > 12 ? item.epc.Substring(item.epc.Length - 12) : item.epc);
                return view;
            }
        }

        public override View OnCreateView(LayoutInflater inflater, ViewGroup container, Bundle savedInstanceState)
        {
            return inflater.Inflate(Resource.Layout.carton_mating_layout, container, false);
        }

        public override void OnActivityCreated(Bundle savedInstanceState)
        {
            base.OnActivityCreated(savedInstanceState);
            mContext = (MainActivity)Activity;

            etCartonEpc = View.FindViewById<EditText>(Resource.Id.etCartonEpc);
            btnScanCarton = View.FindViewById<Button>(Resource.Id.btnScanCarton);
            btnScanBoxes = View.FindViewById<Button>(Resource.Id.btnScanBoxes);
            btnClear = View.FindViewById<Button>(Resource.Id.btnClear);
            tvCount = View.FindViewById<TextView>(Resource.Id.tvCount);
            lvBoxes = View.FindViewById<ListView>(Resource.Id.lvBoxes);
            btnSubmit = View.FindViewById<Button>(Resource.Id.btnSubmit);

            adapter = new MatingChildAdapter(mContext, validBoxes);
            lvBoxes.Adapter = adapter;

            btnScanCarton.Click += async (s, e) =>
            {
                await ScanParentCartonAsync();
            };

            btnScanBoxes.Click += (s, e) =>
            {
                if (isScanningBoxes)
                {
                    StopBoxesInventory();
                    Task.Run(async () => await ValidateScannedBoxesAsync());
                }
                else
                {
                    StartBoxesInventory();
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
            StopBoxesInventory();
            base.OnPause();
        }

        private void ClearData()
        {
            StopBoxesInventory();
            rawScannedEpcs.Clear();
            validBoxes.Clear();
            adapter.NotifyDataSetChanged();
            tvCount.Text = "0";
            etCartonEpc.Text = "";
        }

        private async Task ScanParentCartonAsync()
        {
            bool ready = await mContext.EnsureUhfInitializedAsync();
            if (!ready)
            {
                Toast.MakeText(mContext, "UHF hardware not available", ToastLength.Short).Show();
                return;
            }

            Toast.MakeText(mContext, "Scanning Carton Tag...", ToastLength.Short).Show();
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
                        if (tagDto != null && tagDto.tagType == "MasterCarton")
                        {
                            etCartonEpc.Text = info.EPC;
                            mContext.soundUtils.PlaySound();
                        }
                        else
                        {
                            Toast.MakeText(mContext, "That tag is not a master carton tag", ToastLength.Short).Show();
                        }
                    });
                }
                else
                {
                    mContext.RunOnUiThread(() =>
                    {
                        isScanningParent = false;
                        Toast.MakeText(mContext, "No carton tag detected", ToastLength.Short).Show();
                    });
                }
            });
        }

        private async void StartBoxesInventory()
        {
            bool ready = await mContext.EnsureUhfInitializedAsync();
            if (!ready)
            {
                Toast.MakeText(mContext, "UHF hardware not available", ToastLength.Short).Show();
                return;
            }

            if (mContext.uhfAPI.StartInventoryTag())
            {
                isScanningBoxes = true;
                btnScanBoxes.Text = "Stop RFID (Boxes)";
                btnScanBoxes.SetBackgroundColor(Android.Graphics.Color.Red);
                btnScanBoxes.SetTextColor(Android.Graphics.Color.White);
                
                // Start reader loop
                Thread th = new Thread(new ThreadStart(delegate
                {
                    while (isScanningBoxes)
                    {
                        UHFTAGInfo info = mContext.uhfAPI.ReadTagFromBuffer();
                        if (info != null && !string.IsNullOrEmpty(info.EPC))
                        {
                            mContext.RunOnUiThread(() =>
                            {
                                string upper = info.EPC.ToUpper().Trim();
                                if (upper.StartsWith("CARTON-") || upper.StartsWith("LOC-") || upper.StartsWith("STRIP-"))
                                {
                                    return; // Skip carton/location/strip tags
                                }

                                if (!rawScannedEpcs.Contains(info.EPC) && info.EPC != etCartonEpc.Text)
                                {
                                    rawScannedEpcs.Add(info.EPC);
                                    // Show EPC immediately in list while scanning
                                    validBoxes.Add(new RfidApiService.MatingChildDto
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

        private void StopBoxesInventory()
        {
            if (isScanningBoxes)
            {
                isScanningBoxes = false;
                mContext.uhfAPI.StopInventory();
                btnScanBoxes.Text = "Trigger RFID (Boxes)";
                btnScanBoxes.SetBackgroundColor(Android.Graphics.Color.ParseColor("#3F51B5"));
                btnScanBoxes.SetTextColor(Android.Graphics.Color.ParseColor("#4A90E2"));
            }
        }

        private async Task ValidateScannedBoxesAsync()
        {
            if (rawScannedEpcs.Count == 0) return;

            isValidating = true;
            mContext.RunOnUiThread(() =>
            {
                Toast.MakeText(mContext, "Looking up box names...", ToastLength.Short).Show();
            });

            try
            {
                var valid = await mContext.ApiService.ValidateMatingTagsAsync(rawScannedEpcs, "InnerBox");

                mContext.RunOnUiThread(() =>
                {
                    // Replace placeholder EPCs with actual names from API
                    validBoxes.Clear();
                    if (valid != null && valid.Count > 0)
                    {
                        validBoxes.AddRange(valid);
                    }
                    adapter.NotifyDataSetChanged();
                    tvCount.Text = validBoxes.Count.ToString();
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
            StopBoxesInventory();

            if (isValidating)
            {
                Toast.MakeText(mContext, "Please wait for tag lookup/validation to finish", ToastLength.Short).Show();
                return;
            }

            foreach (var v in validBoxes)
            {
                if (v.displayName.StartsWith("Scanning...") || v.displayName.StartsWith("Checking barcode..."))
                {
                    Toast.MakeText(mContext, "Please wait for tag lookup to finish", ToastLength.Short).Show();
                    return;
                }
            }

            string parentCarton = etCartonEpc.Text.Trim();
            if (string.IsNullOrEmpty(parentCarton))
            {
                Toast.MakeText(mContext, "Please scan or enter Master Carton EPC", ToastLength.Short).Show();
                return;
            }

            if (validBoxes.Count == 0)
            {
                Toast.MakeText(mContext, "Boxes list is empty. Scan at least 1 valid box tag.", ToastLength.Short).Show();
                return;
            }

            btnSubmit.Enabled = false;
            btnSubmit.Text = "Mating Carton...";

            var epcList = new List<string>();
            foreach (var v in validBoxes) epcList.Add(v.epc);

            var response = await mContext.ApiService.CartonMatingAsync(parentCarton, epcList);

            btnSubmit.Enabled = true;
            btnSubmit.Text = "Mate Carton Hierarchy";

            if (response != null)
            {
                string msg = $"Carton Mated Successfully!\nTotal Boxes: {response.totalBoxes}\nStrips grouped: {response.totalStrips}\nEst. Weight: {response.totalWeight:F2} kg";
                
                AlertDialog.Builder builder = new AlertDialog.Builder(mContext);
                builder.SetTitle("Mating Success");
                builder.SetMessage(msg);
                builder.SetPositiveButton("OK", (ds, da) => { ClearData(); });
                builder.Show();
            }
            else
            {
                Toast.MakeText(mContext, "Mating failed. Please check backend connection.", ToastLength.Long).Show();
            }
        }

        // --- IScannableFragment Implementation ---
        public void scan()
        {
            if (etCartonEpc != null && etCartonEpc.HasFocus)
            {
                Task.Run(async () => await ScanParentCartonAsync());
                return;
            }

            if (isScanningBoxes)
            {
                StopBoxesInventory();
                Task.Run(async () => await ValidateScannedBoxesAsync());
            }
            else
            {
                if (string.IsNullOrEmpty(etCartonEpc.Text))
                {
                    Task.Run(async () => await ScanParentCartonAsync());
                }
                else
                {
                    StartBoxesInventory();
                }
            }
        }

        public void OnBarcodeScanned(string barcode)
        {
            // Barcode scan is not active in Carton mating, ignore
        }
    }
}

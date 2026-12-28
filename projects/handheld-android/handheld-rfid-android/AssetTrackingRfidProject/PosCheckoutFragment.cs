using Android.App;
using Android.OS;
using Android.Views;
using Android.Widget;
using Com.Rscja.Deviceapi.Entity;
using System;
using System.Globalization;
using System.Threading.Tasks;

namespace AssetTrackingRfid
{
    public class PosCheckoutFragment : Fragment, IScannableFragment
    {
        private MainActivity mContext;
        private EditText etStripEpc;
        private EditText etPrice;
        private Button btnScanStrip;
        private Button btnCheckout;

        private LinearLayout llTagDetailsCard;
        private TextView tvTagType;
        private TextView tvTagName;
        private TextView tvTagStatus;
        private TextView tvTagDetails;

        public override View OnCreateView(LayoutInflater inflater, ViewGroup container, Bundle savedInstanceState)
        {
            return inflater.Inflate(Resource.Layout.pos_checkout_layout, container, false);
        }

        public override void OnActivityCreated(Bundle savedInstanceState)
        {
            base.OnActivityCreated(savedInstanceState);
            mContext = (MainActivity)Activity;

            etStripEpc = View.FindViewById<EditText>(Resource.Id.etStripEpc);
            etPrice = View.FindViewById<EditText>(Resource.Id.etPrice);
            btnScanStrip = View.FindViewById<Button>(Resource.Id.btnScanStrip);
            btnCheckout = View.FindViewById<Button>(Resource.Id.btnCheckout);

            llTagDetailsCard = View.FindViewById<LinearLayout>(Resource.Id.llTagDetailsCard);
            tvTagType = View.FindViewById<TextView>(Resource.Id.tvTagType);
            tvTagName = View.FindViewById<TextView>(Resource.Id.tvTagName);
            tvTagStatus = View.FindViewById<TextView>(Resource.Id.tvTagStatus);
            tvTagDetails = View.FindViewById<TextView>(Resource.Id.tvTagDetails);

            // Default demo price
            etPrice.Text = "180.00";

            btnScanStrip.Click += async (s, e) =>
            {
                await ScanStripAsync();
            };

            btnCheckout.Click += async (s, e) =>
            {
                await SubmitCheckoutAsync();
            };

            etStripEpc.EditorAction += (s, e) =>
            {
                if (e.ActionId == Android.Views.InputMethods.ImeAction.Done || e.ActionId == Android.Views.InputMethods.ImeAction.Next)
                {
                    string input = etStripEpc.Text.Trim();
                    if (!string.IsNullOrEmpty(input))
                    {
                        Task.Run(async () => await ResolveAndDisplayTagDetailsAsync(input));
                    }
                }
            };

            etStripEpc.FocusChange += (s, e) =>
            {
                if (!e.HasFocus)
                {
                    string input = etStripEpc.Text.Trim();
                    if (!string.IsNullOrEmpty(input))
                    {
                        Task.Run(async () => await ResolveAndDisplayTagDetailsAsync(input));
                    }
                }
            };
        }

        private async Task ScanStripAsync()
        {
            bool ready = await mContext.EnsureUhfInitializedAsync();
            if (!ready)
            {
                SweetAlert.Show(mContext, "Error", "UHF Hardware not available", SweetAlert.AlertType.Error);
                return;
            }

            await Task.Run(async () =>
            {
                UHFTAGInfo info = mContext.uhfAPI.InventorySingleTag();
                if (info != null && !string.IsNullOrEmpty(info.EPC))
                {
                    string epc = info.EPC.Trim();
                    // Resolve assets to verify validity first
                    var resolved = await mContext.ApiService.ResolveAssetsAsync(epc);
                    var tagDto = await mContext.ApiService.GetRfidTagAsync(epc);

                    mContext.RunOnUiThread(() =>
                    {
                        bool isValid = false;
                        string resolvedType = "";
                        
                        if (resolved != null && resolved.Count > 0)
                        {
                            resolvedType = resolved[0].type;
                            if (resolvedType.Equals("MedicineStrip", StringComparison.OrdinalIgnoreCase) ||
                                resolvedType.Equals("InnerBox", StringComparison.OrdinalIgnoreCase) ||
                                resolvedType.Equals("MasterCarton", StringComparison.OrdinalIgnoreCase))
                            {
                                isValid = true;
                            }
                        }
                        else if (tagDto != null && !string.IsNullOrEmpty(tagDto.tagType))
                        {
                            resolvedType = tagDto.tagType;
                            if (resolvedType.Equals("MedicineStrip", StringComparison.OrdinalIgnoreCase) ||
                                resolvedType.Equals("InnerBox", StringComparison.OrdinalIgnoreCase) ||
                                resolvedType.Equals("MasterCarton", StringComparison.OrdinalIgnoreCase))
                            {
                                isValid = true;
                            }
                        }

                        if (isValid)
                        {
                            etStripEpc.Text = epc;
                            mContext.soundUtils.PlaySound();
                            
                            // Trigger details display async
                            Task.Run(async () => await ResolveAndDisplayTagDetailsAsync(epc));
                        }
                        else
                        {
                            SweetAlert.Show(mContext, "Error", "Invalid tag type for checkout", SweetAlert.AlertType.Error);
                            etStripEpc.Text = "";
                            if (llTagDetailsCard != null)
                            {
                                llTagDetailsCard.Visibility = ViewStates.Gone;
                            }
                        }
                    });
                }
                else
                {
                    mContext.RunOnUiThread(() =>
                    {
                        SweetAlert.Show(mContext, "Error", "No tag detected. Try scanning again.", SweetAlert.AlertType.Error);
                    });
                }
            });
        }

        private async Task ResolveAndDisplayTagDetailsAsync(string epc)
        {
            if (string.IsNullOrEmpty(epc))
            {
                mContext.RunOnUiThread(() =>
                {
                    if (llTagDetailsCard != null)
                        llTagDetailsCard.Visibility = ViewStates.Gone;
                });
                return;
            }

            try
            {
                // Fetch registration status
                var tagDto = await mContext.ApiService.GetRfidTagAsync(epc);
                
                // Fetch resolved hierarchy
                var resolved = await mContext.ApiService.ResolveAssetsAsync(epc);

                mContext.RunOnUiThread(() =>
                {
                    if (resolved != null && resolved.Count > 0)
                    {
                        var primaryAsset = resolved[0];
                        string tagType = primaryAsset.type;
                        string tagName = primaryAsset.name;
                        
                        string status = tagDto != null ? tagDto.status : "Registered (Active)";
                        
                        // Format Type display
                        string displayType = tagType;
                        if (tagType.Equals("MedicineStrip", StringComparison.OrdinalIgnoreCase)) displayType = "Medicine Strip";
                        else if (tagType.Equals("InnerBox", StringComparison.OrdinalIgnoreCase)) displayType = "Inner Box";
                        else if (tagType.Equals("MasterCarton", StringComparison.OrdinalIgnoreCase)) displayType = "Master Carton";

                        tvTagType.Text = $"Type: {displayType}";
                        tvTagName.Text = $"Name: {tagName}";
                        tvTagStatus.Text = $"Status: {status}";

                        // Format details based on hierarchy
                        if (tagType.Equals("InnerBox", StringComparison.OrdinalIgnoreCase))
                        {
                            int stripCount = resolved.Count - 1;
                            tvTagDetails.Text = $"Contains: {stripCount} nested strips";
                            tvTagDetails.Visibility = ViewStates.Visible;
                        }
                        else if (tagType.Equals("MasterCarton", StringComparison.OrdinalIgnoreCase))
                        {
                            int boxCount = 0;
                            int stripCount = 0;
                            for (int i = 1; i < resolved.Count; i++)
                            {
                                if (resolved[i].type.Equals("InnerBox", StringComparison.OrdinalIgnoreCase)) boxCount++;
                                else if (resolved[i].type.Equals("MedicineStrip", StringComparison.OrdinalIgnoreCase)) stripCount++;
                            }
                            tvTagDetails.Text = $"Contains: {boxCount} boxes, {stripCount} strips";
                            tvTagDetails.Visibility = ViewStates.Visible;
                        }
                        else
                        {
                            tvTagDetails.Visibility = ViewStates.Gone;
                        }

                        // Style status color
                        if (status.Equals("Sold", StringComparison.OrdinalIgnoreCase))
                        {
                            tvTagStatus.SetTextColor(Android.Graphics.Color.Red);
                        }
                        else
                        {
                            tvTagStatus.SetTextColor(Android.Graphics.Color.ParseColor("#10B981")); // Emerald Green
                        }

                        llTagDetailsCard.Visibility = ViewStates.Visible;
                    }
                    else if (tagDto != null)
                    {
                        // Fallback using tagDto directly if ResolveAssets has no records
                        string tagType = tagDto.tagType;
                        string status = tagDto.status ?? "Registered";
                        
                        string displayType = tagType;
                        if (tagType.Equals("MedicineStrip", StringComparison.OrdinalIgnoreCase)) displayType = "Medicine Strip";
                        else if (tagType.Equals("InnerBox", StringComparison.OrdinalIgnoreCase)) displayType = "Inner Box";
                        else if (tagType.Equals("MasterCarton", StringComparison.OrdinalIgnoreCase)) displayType = "Master Carton";

                        tvTagType.Text = $"Type: {displayType}";
                        tvTagName.Text = $"Name: Tag EPC {epc}";
                        tvTagStatus.Text = $"Status: {status}";
                        tvTagDetails.Visibility = ViewStates.Gone;

                        if (status.Equals("Sold", StringComparison.OrdinalIgnoreCase))
                        {
                            tvTagStatus.SetTextColor(Android.Graphics.Color.Red);
                        }
                        else
                        {
                            tvTagStatus.SetTextColor(Android.Graphics.Color.ParseColor("#10B981"));
                        }

                        llTagDetailsCard.Visibility = ViewStates.Visible;
                    }
                    else
                    {
                        // Unregistered Tag
                        tvTagType.Text = "Type: Unknown";
                        tvTagName.Text = "Name: Not Found in DB";
                        tvTagStatus.Text = "Status: Unregistered";
                        tvTagStatus.SetTextColor(Android.Graphics.Color.Gray);
                        tvTagDetails.Visibility = ViewStates.Gone;
                        llTagDetailsCard.Visibility = ViewStates.Visible;
                    }
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine("ResolveAndDisplayTagDetailsAsync Exception: " + ex.Message);
            }
        }

        private async Task SubmitCheckoutAsync()
        {
            string stripEpc = etStripEpc.Text.Trim();
            string priceStr = etPrice.Text.Trim();

            if (string.IsNullOrEmpty(stripEpc))
            {
                SweetAlert.Show(mContext, "Warning", "Please scan or enter a Strip EPC", SweetAlert.AlertType.Warning);
                return;
            }

            if (string.IsNullOrEmpty(priceStr) || !decimal.TryParse(priceStr, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal price))
            {
                SweetAlert.Show(mContext, "Warning", "Please specify a valid numeric price", SweetAlert.AlertType.Warning);
                return;
            }

            btnCheckout.Enabled = false;

            bool success = await mContext.ApiService.SalesCheckoutAsync(stripEpc, price);

            btnCheckout.Enabled = true;

            if (success)
            {
                mContext.soundUtils.PlaySound();
                SweetAlert.Show(mContext, "Success", "Sale checkout completed successfully!", SweetAlert.AlertType.Success);
                
                // Clear fields for next checkout
                etStripEpc.Text = "";
                if (llTagDetailsCard != null)
                {
                    llTagDetailsCard.Visibility = ViewStates.Gone;
                }
            }
            else
            {
                SweetAlert.Show(mContext, "Error", "Failed to checkout. Ensure backend is running and tag is registered.", SweetAlert.AlertType.Error);
            }
        }

        public void scan()
        {
            Task.Run(async () => await ScanStripAsync());
        }

        public void OnBarcodeScanned(string barcode)
        {
            // Barcode could be used to scan barcode of product in POS if wanted, but using RFID is standard
        }
    }
}

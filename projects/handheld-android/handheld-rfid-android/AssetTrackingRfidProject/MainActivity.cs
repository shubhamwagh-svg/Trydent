using Android.App;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Widget;
using Com.Rscja.Barcode;
using Com.Rscja.Deviceapi;
using Com.Rscja.Deviceapi.Entity;
using System;
using System.Threading.Tasks;
using static Com.Rscja.Barcode.BarcodeDecoder;

namespace AssetTrackingRfid
{
    [Activity(Label = "ColdTrace WMS", MainLauncher = true, Name = "com.coldtrace.wms.MainActivity", Icon = "@drawable/Icon", ScreenOrientation = Android.Content.PM.ScreenOrientation.Portrait, ConfigurationChanges = Android.Content.PM.ConfigChanges.Orientation | Android.Content.PM.ConfigChanges.ScreenSize | Android.Content.PM.ConfigChanges.KeyboardHidden)]
    public class MainActivity : Activity
    {
        public RfidApiService ApiService;
        public RFIDWithUHFUART uhfAPI;
        public BarcodeDecoder barcodeDecoder = BarcodeFactory.Instance.BarcodeDecoder;

        private ActionBar actionBar = null;
        public SoundUtils soundUtils = null;
        private bool _uhfInitialized = false;

        private string _savedEmail = "";
        private string _savedPassword = "";

        public MainActivity() { }
        public MainActivity(IntPtr handle, Android.Runtime.JniHandleOwnership transfer) : base(handle, transfer) { }

        protected override void OnCreate(Bundle bundle)
        {
            base.OnCreate(bundle);
            try
            {
                // Initialize services
                ApiService = new RfidApiService();
                ApiService.AutoAuthenticateBypass();
                soundUtils = new SoundUtils(this);

                // Load saved base URL from SharedPreferences
                var prefs = GetSharedPreferences("SlitsPrefs", FileCreationMode.Private);
                string defaultUrl = ApiService.BaseUrl;
                string savedUrl = prefs.GetString("ApiBaseUrl", defaultUrl);
                if (string.IsNullOrEmpty(savedUrl) || savedUrl.Contains("3.227.37.0") || savedUrl.Contains("10.0.2.2"))
                {
                    savedUrl = "http://127.0.0.1:5152";
                    prefs.Edit().PutString("ApiBaseUrl", savedUrl).Apply();
                }
                ApiService.UpdateBaseUrl(savedUrl);

                // Try background login silently if backend is accessible
                System.Threading.Tasks.Task.Run(async () =>
                {
                    try
                    {
                        await ApiService.LoginAsync("superadmin@slits.com", "Password123!");
                    }
                    catch { }
                });

                // Directly load the 4-card Cold Storage Operations Dashboard
                LoadDashboard();

                // Initialize barcode hardware decoder on background thread
                System.Threading.Tasks.Task.Run(() =>
                {
                    try
                    {
                        uhfAPI = RFIDWithUHFUART.Instance;

                        bool barcodeOpened = barcodeDecoder.Open(this);
                        if (barcodeOpened)
                        {
                            barcodeDecoder.SetDecodeCallback(new BarcodeDecodeCallback(this));
                        }
                    }
                    catch (Exception ex)
                    {
                        Android.Util.Log.Error("MainActivity", "Hardware init error: " + ex.Message);
                    }
                });
            }
            catch (Exception ex)
            {
                Android.Util.Log.Error("MainActivity", "OnCreate fatal error: " + ex.ToString());
            }
        }

        public async System.Threading.Tasks.Task<bool> EnsureUhfInitializedAsync()
        {
            if (_uhfInitialized) return true;

            return await System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    if (uhfAPI == null) return false;
                    bool ok = uhfAPI.Init();
                    if (ok) _uhfInitialized = true;
                    return ok;
                }
                catch (Exception ex)
                {
                    Android.Util.Log.Error("MainActivity", "UHF lazy init error: " + ex.Message);
                    return false;
                }
            });
        }

        public void ShowLoginScreen()
        {
            // Bypassed - directly reload dashboard
            LoadDashboard();
        }

        private void SetupLoginUI()
        {
            EditText etUsername = FindViewById<EditText>(Resource.Id.etUsername);
            EditText etPassword = FindViewById<EditText>(Resource.Id.etPassword);
            Button btnLogin = FindViewById<Button>(Resource.Id.btnLogin);
            TextView tvError = FindViewById<TextView>(Resource.Id.tvLoginError);
            ProgressBar pbLogin = FindViewById<ProgressBar>(Resource.Id.pbLogin);

            if (btnLogin != null)
            {
                btnLogin.Click += async (s, e) =>
                {
                    string email = etUsername.Text.Trim();
                    string pass = etPassword.Text.Trim();

                    _savedEmail = email;
                    _savedPassword = pass;

                    if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(pass))
                    {
                        if (tvError != null)
                        {
                            tvError.Text = "Please fill email and password";
                            tvError.Visibility = Android.Views.ViewStates.Visible;
                        }
                        return;
                    }

                    btnLogin.Enabled = false;
                    btnLogin.Text = "";
                    if (pbLogin != null) pbLogin.Visibility = Android.Views.ViewStates.Visible;
                    if (tvError != null) tvError.Visibility = Android.Views.ViewStates.Gone;

                    try
                    {
                        bool success = await ApiService.LoginAsync(email, pass);
                        if (success)
                        {
                            // Success pop window dialog
                            Dialog successDialog = new Dialog(this);
                            successDialog.RequestWindowFeature((int)WindowFeatures.NoTitle);
                            successDialog.SetContentView(Resource.Layout.login_success_dialog);
                            successDialog.Window.SetBackgroundDrawable(new Android.Graphics.Drawables.ColorDrawable(Android.Graphics.Color.Transparent));
                            successDialog.Show();

                            await Task.Delay(1500);
                            successDialog.Dismiss();

                            LoadDashboard();
                        }
                        else
                        {
                            if (tvError != null)
                            {
                                tvError.Text = "Invalid email or password";
                                tvError.Visibility = Android.Views.ViewStates.Visible;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        if (tvError != null)
                        {
                            tvError.Text = "Network Error: " + ex.Message;
                            tvError.Visibility = Android.Views.ViewStates.Visible;
                        }
                    }
                    finally
                    {
                        btnLogin.Enabled = true;
                        btnLogin.Text = "Login";
                        if (pbLogin != null) pbLogin.Visibility = Android.Views.ViewStates.Gone;
                    }
                };
            }


        }

        public void LoadDashboard()
        {
            if (FragmentManager.BackStackEntryCount > 0)
            {
                FragmentManager.PopBackStackImmediate(null, PopBackStackFlags.Inclusive);
            }
            var transaction = FragmentManager.BeginTransaction();
            var currentFrag = FragmentManager.FindFragmentById(Android.Resource.Id.Content);
            if (currentFrag != null) transaction.Remove(currentFrag);
            transaction.Commit();

            SetContentView(Resource.Layout.Main);
            Window.SetBackgroundDrawable(new Android.Graphics.Drawables.ColorDrawable(Android.Graphics.Color.ParseColor("#0B0F19")));

            actionBar = ActionBar;
            if (actionBar != null)
            {
                actionBar.Show();
                actionBar.NavigationMode = ActionBarNavigationMode.Standard;
                actionBar.SetDisplayHomeAsUpEnabled(true);
                actionBar.Title = "SLITS Mobile";
                actionBar.SetBackgroundDrawable(new Android.Graphics.Drawables.ColorDrawable(Android.Graphics.Color.ParseColor("#111827")));
            }

            // Click listener bounds for 4 core Cold Storage modules
            var btnStrip = FindViewById<LinearLayout>(Resource.Id.btnStripBinding);
            if (btnStrip != null) btnStrip.Click += (s, e) => LoadFragment(new StripBindingFragment(), "1. Inbound Food Tagging");

            var btnTagRep = FindViewById<LinearLayout>(Resource.Id.btnTagReplacement);
            if (btnTagRep != null) btnTagRep.Click += (s, e) => LoadFragment(new LocationReplacementFragment(), "2. Location Registration");

            var btnLocMap = FindViewById<LinearLayout>(Resource.Id.btnLocationMapping);
            if (btnLocMap != null) btnLocMap.Click += (s, e) => LoadFragment(new LocationMappingFragment(), "3. Putaway (Chamber Mapping)");

            var btnPos = FindViewById<LinearLayout>(Resource.Id.btnPosCheckout);
            if (btnPos != null) btnPos.Click += (s, e) => LoadFragment(new PosCheckoutFragment(), "4. Outbound Release (Empty Location)");

            var btnScanInv = FindViewById<LinearLayout>(Resource.Id.btnScanInventory);
            if (btnScanInv != null) btnScanInv.Click += (s, e) => LoadFragment(new ScanInventoryFragment(), "Cold Inventory Audit");

            var btnSet = FindViewById<LinearLayout>(Resource.Id.btnSettings);
            if (btnSet != null) btnSet.Click += (s, e) => LoadFragment(new SettingsFragment(), "Server Configuration");
        }

        private void LoadFragment(Fragment fragment, string title)
        {
            actionBar = ActionBar;
            if (actionBar != null)
            {
                actionBar.Show();
                actionBar.Title = title;
                actionBar.SetDisplayHomeAsUpEnabled(true);
            }

            FragmentManager.BeginTransaction()
                .Replace(Android.Resource.Id.Content, fragment)
                .AddToBackStack(null)
                .Commit();
        }

        private bool _barcodeScannerOpen = true;

        public void EnableBarcodeScanner(bool enable)
        {
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    if (enable)
                    {
                        if (!_barcodeScannerOpen)
                        {
                            bool ok = barcodeDecoder.Open(this);
                            if (ok)
                            {
                                barcodeDecoder.SetDecodeCallback(new BarcodeDecodeCallback(this));
                                _barcodeScannerOpen = true;
                                Android.Util.Log.Debug("MainActivity", "Barcode Scanner opened.");
                            }
                        }
                    }
                    else
                    {
                        if (_barcodeScannerOpen)
                        {
                            barcodeDecoder.Close();
                            _barcodeScannerOpen = false;
                            Android.Util.Log.Debug("MainActivity", "Barcode Scanner closed.");
                        }
                    }
                }
                catch (Exception ex)
                {
                    Android.Util.Log.Error("MainActivity", "EnableBarcodeScanner error: " + ex.Message);
                }
            });
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (uhfAPI != null) uhfAPI.Free();
            if (barcodeDecoder != null) barcodeDecoder.Close();
        }

        public override bool OnKeyDown(Keycode keyCode, KeyEvent e)
        {
            // Scan trigger keys (typical Chainway C72 physical button triggers)
            if ((e.KeyCode.GetHashCode() == 139 || e.KeyCode.GetHashCode() == 280 || e.KeyCode.GetHashCode() == 293) && e.RepeatCount == 0)
            {
                var frag = FragmentManager.FindFragmentById(Android.Resource.Id.Content) as IScannableFragment;
                if (frag != null)
                {
                    frag.scan();
                    return true;
                }
            }
            return base.OnKeyDown(keyCode, e);
        }

        public override bool OnOptionsItemSelected(IMenuItem item)
        {
            if (item.ItemId == Android.Resource.Id.Home)
            {
                if (FragmentManager.BackStackEntryCount > 0)
                {
                    FragmentManager.PopBackStack();
                    return true;
                }
                LoadDashboard();
                return true;
            }
            return base.OnOptionsItemSelected(item);
        }

        public class BarcodeDecodeCallback : Java.Lang.Object, IDecodeCallback
        {
            MainActivity mainActivity;
            public BarcodeDecodeCallback(MainActivity mainActivity)
            {
                this.mainActivity = mainActivity;
            }
            public void OnDecodeComplete(BarcodeEntity entity)
            {
                if (entity.BarcodeData != null)
                {
                    mainActivity.RunOnUiThread(() =>
                    {
                        var frag = mainActivity.FragmentManager.FindFragmentById(Android.Resource.Id.Content) as IScannableFragment;
                        if (frag != null)
                        {
                            frag.OnBarcodeScanned(entity.BarcodeData);
                        }
                    });
                }
            }
        }
    }
}

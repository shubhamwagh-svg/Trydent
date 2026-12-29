using Android.App;
using Android.OS;
using Android.Views;
using Android.Widget;
using System;
using System.Collections.Generic;
using System.Linq;
using Resource = AssetTrackingRfid.Resource;

namespace demo_uhf_uart
{
    public class CheckoutDetails_Fragment : Fragment
    {
        private MainActivity mContext;
        private AutoCompleteTextView acTruck, acCrew, acSite;
        private Button btnStartScanning;
        private string mCheckoutType;
        private List<RfidApiService.DropdownItem> _trucks;
        private List<RfidApiService.DropdownItem> _crews;
        private List<RfidApiService.DropdownItem> _sites;

        public static CheckoutDetails_Fragment NewInstance(string checkoutType)
        {
            var frag = new CheckoutDetails_Fragment();
            var b = new Bundle();
            b.PutString("checkout_type", checkoutType);
            frag.Arguments = b;
            return frag;
        }

        public override void OnCreate(Bundle savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            if (Arguments != null)
            {
                mCheckoutType = Arguments.GetString("checkout_type");
            }
        }

        [Obsolete]
        public override View OnCreateView(LayoutInflater inflater, ViewGroup container, Bundle savedInstanceState)
        {
            return inflater.Inflate(Resource.Layout.checkout_details_fragment, container, false);
        }

        [Obsolete]
        public override void OnActivityCreated(Bundle savedInstanceState)
        {
            base.OnActivityCreated(savedInstanceState);
            mContext = (MainActivity)Activity;

            acTruck = View.FindViewById<AutoCompleteTextView>(Resource.Id.acTruck);
            acCrew = View.FindViewById<AutoCompleteTextView>(Resource.Id.acCrew);
            acSite = View.FindViewById<AutoCompleteTextView>(Resource.Id.acSite);
            btnStartScanning = View.FindViewById<Button>(Resource.Id.btnStartScanning);

            // Make it show dropdown on touch/focus for better UX
            acTruck.Touch += (s, e) => { if (e.Event.Action == MotionEventActions.Up) acTruck.ShowDropDown(); e.Handled = false; };
            acCrew.Touch += (s, e) => { if (e.Event.Action == MotionEventActions.Up) acCrew.ShowDropDown(); e.Handled = false; };
            acSite.Touch += (s, e) => { if (e.Event.Action == MotionEventActions.Up) acSite.ShowDropDown(); e.Handled = false; };

            // Fetch dropdown data from API instead of mock data
            _ = LoadApiDataAsync();

            acTruck.ItemClick += async (s, e) =>
            {
                string selectedTruckText = acTruck.Text;
                var selectedTruck = _trucks?.FirstOrDefault(t => t.Text == selectedTruckText);

                if (selectedTruck != null && !string.IsNullOrEmpty(selectedTruck.Id))
                {
                    var details = await mContext.ApiService.GetTruckDetailsAsync(selectedTruck.Id);
                    if (details != null)
                    {
                        mContext.RunOnUiThread(() =>
                        {
                            if (!string.IsNullOrEmpty(details.driverName))
                            {
                                acCrew.Text = details.driverName;
                            }
                            else if (!string.IsNullOrEmpty(details.driverId))
                            {
                                var matchingCrew = _crews?.FirstOrDefault(c => c.Id == details.driverId);
                                if (matchingCrew != null)
                                    acCrew.Text = matchingCrew.Text;
                            }

                            if (!string.IsNullOrEmpty(details.siteId))
                            {
                                var matchingSite = _sites?.FirstOrDefault(sit => sit.Id == details.siteId);
                                if (matchingSite != null)
                                    acSite.Text = matchingSite.Text;
                            }
                        });
                    }
                }
            };

            btnStartScanning.Click += async (s, e) =>
            {
                string truckVal = acTruck.Text?.Trim() ?? "";
                string crewVal = acCrew.Text?.Trim() ?? "";
                string siteVal = acSite.Text?.Trim() ?? "";

                if (string.IsNullOrEmpty(truckVal) || string.IsNullOrEmpty(crewVal) || string.IsNullOrEmpty(siteVal))
                {
                    Toast.MakeText(mContext, "Please select Truck, Crew, and Site", ToastLength.Short).Show();
                    return;
                }

                var selectedTruck = _trucks?.FirstOrDefault(t => t.Text == truckVal);
                var selectedCrew = _crews?.FirstOrDefault(c => c.Text == crewVal);
                var selectedSite = _sites?.FirstOrDefault(s => s.Text == siteVal);

                string driverId = selectedCrew?.Id ?? "";
                string siteId = selectedSite?.Id ?? mContext.ApiService.SiteId ?? "";

                // Show loading indication
                btnStartScanning.Enabled = false;
                btnStartScanning.Text = "Creating...";

                // Call the API to create the scan
                string truckId = selectedTruck?.Id ?? "";
                bool success = await mContext.ApiService.CreateTruckScanAsync(truckId, truckVal, crewVal, driverId, siteId);

                // Restore button state
                btnStartScanning.Enabled = true;
                btnStartScanning.Text = "Start Scanning";

                if (success)
                {
                    string liveHeader = "Live Scanning (Check-Out)";
                    mContext.OpenCheckoutScanScreen(liveHeader, truckVal, crewVal);
                }
                else
                {
                    Toast.MakeText(mContext, "Failed to create truck scan. Check logs.", ToastLength.Long).Show();
                }
            };
        }

        public override void OnResume()
        {
            base.OnResume();
            if (mContext != null && mContext.ActionBar != null)
            {
                mContext.ActionBar.Title = "Check-Out Details";
            }
        }

        private async System.Threading.Tasks.Task LoadApiDataAsync()
        {
            try
            {
                var trucksTask = mContext.ApiService.GetTrucksDropdownAsync();
                var crewsTask = mContext.ApiService.GetDriversAsync();
                var sitesTask = mContext.ApiService.GetSitesAsync();

                await System.Threading.Tasks.Task.WhenAll(trucksTask, crewsTask, sitesTask);

                _trucks = await trucksTask;
                _crews = await crewsTask;
                _sites = await sitesTask;

                mContext.RunOnUiThread(() =>
                {
                    if (acTruck != null && _trucks != null)
                        acTruck.Adapter = new ArrayAdapter<RfidApiService.DropdownItem>(mContext, Android.Resource.Layout.SimpleDropDownItem1Line, _trucks);
                    if (acCrew != null && _crews != null)
                        acCrew.Adapter = new ArrayAdapter<RfidApiService.DropdownItem>(mContext, Android.Resource.Layout.SimpleDropDownItem1Line, _crews);
                    if (acSite != null && _sites != null)
                        acSite.Adapter = new ArrayAdapter<RfidApiService.DropdownItem>(mContext, Android.Resource.Layout.SimpleDropDownItem1Line, _sites);
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine("Error loading dropdown data: " + ex.Message);
            }
        }
    }
}

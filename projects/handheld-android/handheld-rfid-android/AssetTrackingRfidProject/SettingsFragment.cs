using Android.App;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Widget;
using System;

namespace AssetTrackingRfid
{
    public class SettingsFragment : Fragment
    {
        private EditText etBaseUrl;
        private Button btnSave;
        private MainActivity mContext;

        public override View OnCreateView(LayoutInflater inflater, ViewGroup container, Bundle savedInstanceState)
        {
            return inflater.Inflate(Resource.Layout.settings_layout, container, false);
        }

        public override void OnActivityCreated(Bundle savedInstanceState)
        {
            base.OnActivityCreated(savedInstanceState);
            mContext = (MainActivity)Activity;

            etBaseUrl = View.FindViewById<EditText>(Resource.Id.etBaseUrl);
            btnSave = View.FindViewById<Button>(Resource.Id.btnSave);

            // Load saved settings
            var prefs = mContext.GetSharedPreferences("SlitsPrefs", FileCreationMode.Private);
            string defaultUrl = mContext.ApiService.BaseUrl;
            string savedUrl = prefs.GetString("ApiBaseUrl", defaultUrl);
            etBaseUrl.Text = savedUrl;

            btnSave.Click += (s, e) =>
            {
                string url = etBaseUrl.Text.Trim();
                if (string.IsNullOrEmpty(url))
                {
                    Toast.MakeText(mContext, "URL cannot be empty", ToastLength.Short).Show();
                    return;
                }

                // Ensure trailing slash is removed
                if (url.EndsWith("/"))
                {
                    url = url.Substring(0, url.Length - 1);
                }

                var editor = prefs.Edit();
                editor.PutString("ApiBaseUrl", url);
                editor.Apply();

                mContext.ApiService.UpdateBaseUrl(url);

                Toast.MakeText(mContext, "Connection settings saved", ToastLength.Short).Show();
                if (string.IsNullOrEmpty(mContext.ApiService.Token))
                {
                    mContext.ShowLoginScreen();
                }
                else
                {
                    mContext.LoadDashboard();
                }
            };
        }
    }
}

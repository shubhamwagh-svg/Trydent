using Android.App;
using Android.Views;
using Android.Widget;
using System;

namespace AssetTrackingRfid
{
    public static class SweetAlert
    {
        public enum AlertType
        {
            Success,
            Error,
            Warning,
            Info
        }

        public static void Show(Activity context, string title, string message, AlertType type = AlertType.Info, Action onConfirm = null)
        {
            if (context == null) return;

            context.RunOnUiThread(() =>
            {
                try
                {
                    Dialog dialog = new Dialog(context);
                    dialog.RequestWindowFeature((int)WindowFeatures.NoTitle);
                    dialog.SetContentView(Resource.Layout.sweet_alert_layout);
                    dialog.Window.SetBackgroundDrawable(new Android.Graphics.Drawables.ColorDrawable(Android.Graphics.Color.Transparent));
                    dialog.SetCancelable(true);

                    ImageView ivIcon = dialog.FindViewById<ImageView>(Resource.Id.ivSweetAlertIcon);
                    TextView tvTitle = dialog.FindViewById<TextView>(Resource.Id.tvSweetAlertTitle);
                    TextView tvMessage = dialog.FindViewById<TextView>(Resource.Id.tvSweetAlertMessage);
                    Button btnConfirm = dialog.FindViewById<Button>(Resource.Id.btnSweetAlertConfirm);
                    Button btnCancel = dialog.FindViewById<Button>(Resource.Id.btnSweetAlertCancel);

                    // Set Icon based on Type
                    int iconRes = Resource.Drawable.sweet_info;
                    switch (type)
                    {
                        case AlertType.Success:
                            iconRes = Resource.Drawable.sweet_success;
                            break;
                        case AlertType.Error:
                            iconRes = Resource.Drawable.sweet_error;
                            break;
                        case AlertType.Warning:
                            iconRes = Resource.Drawable.sweet_warning;
                            break;
                        case AlertType.Info:
                            iconRes = Resource.Drawable.sweet_info;
                            break;
                    }
                    ivIcon.SetImageResource(iconRes);

                    tvTitle.Text = title;
                    tvMessage.Text = message;

                    btnConfirm.Click += (s, e) =>
                    {
                        dialog.Dismiss();
                        onConfirm?.Invoke();
                    };

                    btnCancel.Visibility = ViewStates.Gone;

                    dialog.Show();
                }
                catch (Exception ex)
                {
                    Android.Util.Log.Error("SweetAlert", "Error showing custom dialog: " + ex.Message);
                    // Fallback to standard Toast
                    Toast.MakeText(context, $"{title}: {message}", ToastLength.Long).Show();
                }
            });
        }

        public static void ShowConfirm(Activity context, string title, string message, Action onConfirm, Action onCancel = null)
        {
            if (context == null) return;

            context.RunOnUiThread(() =>
            {
                try
                {
                    Dialog dialog = new Dialog(context);
                    dialog.RequestWindowFeature((int)WindowFeatures.NoTitle);
                    dialog.SetContentView(Resource.Layout.sweet_alert_layout);
                    dialog.Window.SetBackgroundDrawable(new Android.Graphics.Drawables.ColorDrawable(Android.Graphics.Color.Transparent));
                    dialog.SetCancelable(false);

                    ImageView ivIcon = dialog.FindViewById<ImageView>(Resource.Id.ivSweetAlertIcon);
                    TextView tvTitle = dialog.FindViewById<TextView>(Resource.Id.tvSweetAlertTitle);
                    TextView tvMessage = dialog.FindViewById<TextView>(Resource.Id.tvSweetAlertMessage);
                    Button btnConfirm = dialog.FindViewById<Button>(Resource.Id.btnSweetAlertConfirm);
                    Button btnCancel = dialog.FindViewById<Button>(Resource.Id.btnSweetAlertCancel);

                    ivIcon.SetImageResource(Resource.Drawable.sweet_warning);
                    tvTitle.Text = title;
                    tvMessage.Text = message;

                    btnConfirm.Text = "Confirm";
                    btnConfirm.Click += (s, e) =>
                    {
                        dialog.Dismiss();
                        onConfirm?.Invoke();
                    };

                    btnCancel.Text = "Cancel";
                    btnCancel.Visibility = ViewStates.Visible;
                    btnCancel.Click += (s, e) =>
                    {
                        dialog.Dismiss();
                        onCancel?.Invoke();
                    };

                    dialog.Show();
                }
                catch (Exception ex)
                {
                    Android.Util.Log.Error("SweetAlert", "Error showing custom confirm dialog: " + ex.Message);
                    // Fallback to standard Alert
                    new AlertDialog.Builder(context)
                        .SetTitle(title)
                        .SetMessage(message)
                        .SetPositiveButton("Confirm", (s, e) => onConfirm?.Invoke())
                        .SetNegativeButton("Cancel", (s, e) => onCancel?.Invoke())
                        .Show();
                }
            });
        }
    }
}

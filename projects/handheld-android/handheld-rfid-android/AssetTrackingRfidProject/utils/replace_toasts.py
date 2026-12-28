import re
import os

files = [
    r'c:\Tata_Mg\handheld-android\handheld-rfid-android\AssetTrackingRfidProject\RfidRegistryFragment.cs',
    r'c:\Tata_Mg\handheld-android\handheld-rfid-android\AssetTrackingRfidProject\PosCheckoutFragment.cs',
    r'c:\Tata_Mg\handheld-android\handheld-rfid-android\AssetTrackingRfidProject\LocationMappingFragment.cs'
]

def replace_toast(match):
    # match.group(1) is the string/variable passed to Toast
    msg = match.group(1).strip()
    
    # Determine alert type and title
    if 'failed' in msg.lower() or 'invalid' in msg.lower() or 'error' in msg.lower() or 'not available' in msg.lower() or 'not for location' in msg.lower() or 'no tag' in msg.lower():
        title = '"Error"'
        alert_type = 'SweetAlert.AlertType.Error'
    elif 'success' in msg.lower() or 'mapped!' in msg.lower() or 'completed successfully' in msg.lower():
        title = '"Success"'
        alert_type = 'SweetAlert.AlertType.Success'
    elif 'please' in msg.lower() or 'required' in msg.lower() or 'ensure' in msg.lower():
        title = '"Warning"'
        alert_type = 'SweetAlert.AlertType.Warning'
    else:
        title = '"Info"'
        alert_type = 'SweetAlert.AlertType.Info'
        
    return f'SweetAlert.Show(mContext, {title}, {msg}, {alert_type});'

for filepath in files:
    with open(filepath, 'r', encoding='utf-8') as f:
        content = f.read()

    # Regex to find Toast.MakeText(mContext, <message>, ToastLength.XXX).Show();
    # <message> can be a string literal, interpolated string, or variable
    # We use non-greedy matching .*?
    pattern = r'Toast\.MakeText\(mContext,\s*(.*?),\s*ToastLength\.(?:Short|Long)\)\.Show\(\);'
    
    new_content = re.sub(pattern, replace_toast, content)
    
    with open(filepath, 'w', encoding='utf-8') as f:
        f.write(new_content)

print("Toasts replaced with SweetAlert.")

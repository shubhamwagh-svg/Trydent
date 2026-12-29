import re

files = [
    r'c:\Tata_Mg\handheld-android\handheld-rfid-android\AssetTrackingRfidProject\Resources\layout\rfid_registry_layout.axml',
    r'c:\Tata_Mg\handheld-android\handheld-rfid-android\AssetTrackingRfidProject\Resources\layout\pos_checkout_layout.axml',
    r'c:\Tata_Mg\handheld-android\handheld-rfid-android\AssetTrackingRfidProject\Resources\layout\location_mapping_layout.axml'
]

replacements = {
    '#FFFFFF': '#0B0F19',
    '#333333': '#F9FAFB',
    '#000000': '#F9FAFB',
    '#999999': '#9CA3AF',
    '#F5F5F5': '#1E293B',
    '@drawable/login_input_outline': '@drawable/sweet_input_selector',
    '@drawable/vibrant_blue_button': '@drawable/sweet_login_btn_bg',
    '@drawable/pill_button_blue': '@drawable/sweet_login_btn_bg',
    '@drawable/login_button_teal': '@drawable/sweet_login_btn_bg',
    '#F0F4FF': '#1E293B',
    '#3F51B5': '#0EA5E9',
    '#555555': '#9CA3AF',
    '#FAFAFA': '#0B0F19',
    '#DDEEFF': '#334155',
    'textColor="#0B0F19"': 'textColor="#FFFFFF"', # fix for button text
}

for f in files:
    with open(f, 'r', encoding='utf-8') as file:
        content = file.read()
    
    for old, new in replacements.items():
        content = content.replace(old, new)
        
    with open(f, 'w', encoding='utf-8') as file:
        file.write(content)

print('Updated layout colors.')

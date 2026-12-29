
import xml.etree.ElementTree as ET
import sys

def check_csproj(filepath):
    print(f"Checking {filepath}...")
    try:
        tree = ET.parse(filepath)
        root = tree.getroot()
        ns = {'ns': 'http://schemas.microsoft.com/developer/msbuild/2003'}
        
        compiles = []
        resources = []
        
        for item_group in root.findall('ns:ItemGroup', ns):
            for compile_item in item_group.findall('ns:Compile', ns):
                include = compile_item.get('Include')
                if include in compiles:
                    print(f"DUPLICATE COMPILE: {include}")
                compiles.append(include)
            
            for resource_item in item_group.findall('ns:AndroidResource', ns):
                include = resource_item.get('Include')
                if include in resources:
                    print(f"DUPLICATE RESOURCE: {include}")
                resources.append(include)
                
        print("Done.")
    except Exception as e:
        print(f"ERROR: {e}")

check_csproj(r'c:\Users\Shrad\Downloads\handheld-rfid-android (1)\handheld-rfid-android\UHF\AssetTrackingRfid.csproj')
check_csproj(r'c:\Users\Shrad\Downloads\handheld-rfid-android (1)\handheld-rfid-android\UHF\demo_uhf_uart.csproj')

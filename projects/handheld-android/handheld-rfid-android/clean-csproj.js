const fs = require('fs');
const path = require('path');

const csprojPath = path.join(__dirname, 'AssetTrackingRfidProject', 'AssetTrackingRfid.csproj');
console.log('Reading csproj: ' + csprojPath);
let content = fs.readFileSync(csprojPath, 'utf8');

// Files to remove
const compilesToRemove = [
    '<Compile Include="CheckoutType_Fragment.cs" />',
    '<Compile Include="CheckoutDetails_Fragment.cs" />',
    '<Compile Include="CheckoutSummary_Fragment.cs" />',
    '<Compile Include="CheckinType_Fragment.cs" />',
    '<Compile Include="CheckinDetails_Fragment.cs" />',
    '<Compile Include="CheckinSummary_Fragment.cs" />',
    '<Compile Include="Equipment_Fragment.cs" />',
    '<Compile Include="EquipmentAdapter.cs" />',
    '<Compile Include="ViewTrackingActivity.cs" />'
];

const resourcesToRemove = [
    '<AndroidResource Include="Resources\\layout\\checkout_type_fragment.axml" />',
    '<AndroidResource Include="Resources\\layout\\checkin_type_fragment.axml" />',
    '<AndroidResource Include="Resources\\layout\\checkout_details_fragment.axml" />',
    '<AndroidResource Include="Resources\\layout\\checkout_summary_fragment.axml" />',
    '<AndroidResource Include="Resources\\layout\\checkin_details_fragment.axml" />',
    '<AndroidResource Include="Resources\\layout\\checkin_summary_fragment.axml" />',
    '<AndroidResource Include="Resources\\layout\\checkin_summary_item.axml" />',
    '<AndroidResource Include="Resources\\layout\\summary_item.axml" />',
    '<AndroidResource Include="Resources\\layout\\equipment_fragment.axml" />',
    '<AndroidResource Include="Resources\\layout\\equipment_list_item.axml" />',
    '<AndroidResource Include="Resources\\layout\\equipment_details_dialog.axml" />',
    '<AndroidResource Include="Resources\\layout\\activity_view_tracking.axml" />'
];

// Files to add
const compilesToAdd = [
    '    <Compile Include="IScannableFragment.cs" />',
    '    <Compile Include="SettingsFragment.cs" />',
    '    <Compile Include="StripBindingFragment.cs" />',
    '    <Compile Include="BoxMatingFragment.cs" />',
    '    <Compile Include="CartonMatingFragment.cs" />',
    '    <Compile Include="LocationMappingFragment.cs" />',
    '    <Compile Include="LocationReplacementFragment.cs" />'
];

const resourcesToAdd = [
    '    <AndroidResource Include="Resources\\layout\\strip_binding_layout.axml" />',
    '    <AndroidResource Include="Resources\\layout\\box_mating_layout.axml" />',
    '    <AndroidResource Include="Resources\\layout\\carton_mating_layout.axml" />',
    '    <AndroidResource Include="Resources\\layout\\location_mapping_layout.axml" />',
    '    <AndroidResource Include="Resources\\layout\\location_replacement_layout.axml" />',
    '    <AndroidResource Include="Resources\\layout\\settings_layout.axml" />'
];

// 1. Remove deleted files
let removedCompileCount = 0;
for (const item of compilesToRemove) {
    if (content.includes(item)) {
        content = content.replace(item, '');
        removedCompileCount++;
    }
}

let removedResourceCount = 0;
for (const item of resourcesToRemove) {
    if (content.includes(item)) {
        content = content.replace(item, '');
        removedResourceCount++;
    }
}

// 2. Add new compiles
const compileAnchor = '<Compile Include="MainActivity.cs" />';
if (content.includes(compileAnchor)) {
    const addString = compileAnchor + '\n' + compilesToAdd.join('\n');
    content = content.replace(compileAnchor, addString);
}

// 3. Add new resources
const resourceAnchor = '<AndroidResource Include="Resources\\layout\\Main.axml" />';
if (content.includes(resourceAnchor)) {
    const addString = resourceAnchor + '\n' + resourcesToAdd.join('\n');
    content = content.replace(resourceAnchor, addString);
}

fs.writeFileSync(csprojPath, content, 'utf8');
console.log(`Removed ${removedCompileCount} compiles, ${removedResourceCount} resources.`);
console.log(`Added ${compilesToAdd.length} compiles, ${resourcesToAdd.length} resources.`);
console.log('csproj updated successfully!');

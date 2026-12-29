const fs = require('fs');
const path = require('path');

const csprojPath = path.join(__dirname, 'AssetTrackingRfidProject', 'AssetTrackingRfid.csproj');
console.log('Reading csproj: ' + csprojPath);
let content = fs.readFileSync(csprojPath, 'utf8');

// Files to remove
const compilesToRemove = [
    '<Compile Include="TagAssign_Fragment.cs" />',
    '<Compile Include="Filter_Fragment.cs" />',
    '<Compile Include="Scan_Fragment.cs" />',
    '<Compile Include="Set_Fragment.cs" />',
    '<Compile Include="Read_Fragment.cs" />',
    '<Compile Include="Write_Fragment.cs" />'
];

const resourcesToRemove = [
    '<AndroidResource Include="Resources\\layout\\popwindow_filter2.axml">',
    '      <SubType>Designer</SubType>',
    '    </AndroidResource>',
    '<AndroidResource Include="Resources\\layout\\popwindow_filter2.axml" />',
    '<AndroidResource Include="Resources\\layout\\Scan_Fragment.axml" />',
    '<AndroidResource Include="Resources\\layout\\WriteData_Fragment.axml" />',
    '<AndroidResource Include="Resources\\layout\\ReadData_Fragment.axml" />',
    '<AndroidResource Include="Resources\\layout\\TagAssign_Fragment.axml" />',
    '<AndroidResource Include="Resources\\layout\\Set_Fragment.axml">',
    '      <SubType>Designer</SubType>',
    '    </AndroidResource>',
    '<AndroidResource Include="Resources\\layout\\Set_Fragment.axml" />'
];

// Clean compile items
let removedCompileCount = 0;
for (const item of compilesToRemove) {
    if (content.includes(item)) {
        content = content.replace(item, '');
        removedCompileCount++;
    }
}

// Clean resource items
let removedResourceCount = 0;
for (const item of resourcesToRemove) {
    while (content.includes(item)) {
        content = content.replace(item, '');
        removedResourceCount++;
    }
}

fs.writeFileSync(csprojPath, content, 'utf8');
console.log(`Cleaned ${removedCompileCount} compiles, ${removedResourceCount} resource tags from csproj.`);

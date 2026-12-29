# Run in PowerShell 7. Supply all desired credentials each time.
param([Parameter(Mandatory)][string]$PublicKeyPath)
$ErrorActionPreference = 'Stop'
$key = Get-Content -LiteralPath $PublicKeyPath -Raw
if ($key -match 'PRIVATE KEY' -or $key -notmatch 'BEGIN (RSA )?PUBLIC KEY') { throw 'Supply Admin RSA public PEM only' }
kubectl config current-context
if ($LASTEXITCODE -ne 0 -or (Read-Host 'Confirm dev cluster by typing cfs-alerts') -ne 'cfs-alerts') {throw 'Cancelled'}
function Publish-AlertsSecret($name,$values) {
    $data = @{}
    foreach ($entry in $values.GetEnumerator()) {
        $data[$entry.Key] = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($entry.Value))
    }
    @{apiVersion='v1';kind='Secret';metadata=@{name=$name;namespace='cfs'};type='Opaque';data=$data} |
        ConvertTo-Json -Depth 6 -Compress | kubectl apply --server-side --field-manager=alerts-setup -f -
    if ($LASTEXITCODE -ne 0) { throw "Failed to apply $name" }
}
$values=@{}
foreach ($db in 'Alerts','Gate','YardOps','Admin') {
    $value=Read-Host "Full Npgsql connection string for $db" -MaskInput
    if ([string]::IsNullOrWhiteSpace($value)) {throw "Missing $db"}
    $values["ConnectionStrings__$db"]=$value
}
$value=Read-Host 'Azure SignalR connection string or blank for local hub' -MaskInput
if ($value) {$values['Azure__SignalR__ConnectionString']=$value}
$user=Read-Host 'SMTP username or blank to skip'
if ($user) {
    $values['Notifications__Email__UserName']=$user
    $values['Notifications__Email__FromAddress']=$user
    $values['Notifications__Email__Password']=Read-Host 'SMTP app password' -MaskInput
}
Publish-AlertsSecret 'cfs-alerts-jwt-public' @{'cfs-admin-rsa-1-public.pem'=$key}
Publish-AlertsSecret 'cfs-alerts-secrets' $values

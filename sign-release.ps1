param([string]$Exe = "$PSScriptRoot\MD Filter.exe")
$ErrorActionPreference = "Stop"
$c = New-Object System.Security.Cryptography.CspParameters(24)
$c.KeyContainerName = "MDFilterRelease20261219"
$key = New-Object System.Security.Cryptography.RSACryptoServiceProvider(3072,$c)
if (!(Get-Content "$PSScriptRoot\UpdateManager.cs" -Raw).Contains($key.ToXmlString($false))) { throw "Signing key mismatch" }
$v = [Reflection.AssemblyName]::GetAssemblyName($Exe).Version.ToString(3)
$msg = "v$v|" + (Get-FileHash $Exe -Algorithm SHA256).Hash
$sig = $key.SignData([Text.Encoding]::ASCII.GetBytes($msg), "SHA256")
($msg + "|" + [Convert]::ToBase64String($sig)) | Set-Content "$PSScriptRoot\latest.txt" -Encoding ASCII

$ErrorActionPreference = 'Stop'
$proj = $PSScriptRoot
$root = Split-Path -Parent $proj
$src = Join-Path $proj 'src'
$lib = Join-Path $root ('WebView2' + [char]0x7248 + '\lib')
$cfDll = Join-Path $proj 'assets\cf_account_switch.dll'
$icon = Join-Path $proj 'ashby.ico'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out = Join-Path $proj 'Ashby.exe'
$buildDir = Join-Path $env:TEMP ('ashby_build_' + [Guid]::NewGuid().ToString('N'))
$tmpOut = Join-Path $buildDir 'Ashby.exe'

if (-not (Test-Path -LiteralPath $cfDll)) { throw "Missing shared account DLL: $cfDll" }
if (-not (Test-Path -LiteralPath $icon)) { throw "Missing icon: $icon" }
New-Item -ItemType Directory -Path $buildDir -Force | Out-Null

$srcs = @(
  (Join-Path $src 'ArkCfAccounts.cs'),
  (Join-Path $src 'CfModsClient.cs'),
  (Join-Path $src 'AccountShareClient.cs'),
  (Join-Path $src 'ArkCloudTransport.cs'),
  (Join-Path $src 'StandaloneCore.cs'),
  (Join-Path $src 'HostApp.cs')
)
$args2 = @(
  '-nologo', '-target:winexe', '-optimize+', '-platform:x64', '-codepage:65001', "-out:$tmpOut",
  '-r:System.dll', '-r:System.Core.dll', '-r:System.Windows.Forms.dll', '-r:System.Drawing.dll',
  '-r:System.Web.Extensions.dll', '-r:System.Security.dll', '-r:System.IO.Compression.dll', '-r:System.IO.Compression.FileSystem.dll',
  "-r:$(Join-Path $lib 'Microsoft.Web.WebView2.Core.dll')",
  "-r:$(Join-Path $lib 'Microsoft.Web.WebView2.WinForms.dll')",
  "-win32icon:$icon",
  "-resource:$(Join-Path $src 'index.html'),index.html",
  "-resource:$(Join-Path $src 'app.js'),app.js",
  "-resource:$(Join-Path $proj 'ashby_logo.png'),ashby_logo.png",
  "-resource:$(Join-Path $proj 'assets\share_public_key.xml'),share_public_key.xml",
  "-resource:$(Join-Path $lib 'lucide.min.js'),lucide.min.js",
  "-resource:$(Join-Path $lib 'WebView2Loader.dll'),WebView2Loader.dll",
  "-resource:$(Join-Path $lib 'Microsoft.Web.WebView2.Core.dll'),Microsoft.Web.WebView2.Core.dll",
  "-resource:$(Join-Path $lib 'Microsoft.Web.WebView2.WinForms.dll'),Microsoft.Web.WebView2.WinForms.dll",
  "-resource:$cfDll,cf_account_switch.dll",
  "-resource:$icon,app.ico"
)
$args2 += $srcs

try {
  $gc = [System.Globalization.CultureInfo]::InvariantCulture
  & $csc @args2
  if ($LASTEXITCODE -ne 0) { throw "csc failed: $LASTEXITCODE" }

  if (Test-Path -LiteralPath $out) {
    $old = Join-Path $proj ('Ashby.old.' + (Get-Date -Format 'yyyyMMddHHmmss') + '.exe')
    Move-Item -LiteralPath $out -Destination $old -Force
  }
  Move-Item -LiteralPath $tmpOut -Destination $out -Force
}
finally {
  if (Test-Path -LiteralPath $buildDir) { Remove-Item -LiteralPath $buildDir -Recurse -Force -ErrorAction SilentlyContinue }
}
Get-Item -LiteralPath $out | Select-Object Name, Length, LastWriteTime | Format-Table -AutoSize

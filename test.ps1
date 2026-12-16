[Net.ServicePointManager]::ServerCertificateValidationCallback = { $true }
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$base = "https://192.168.1.191:7225"
$user = "kav"
$pw   = Read-Host "Password"

function B64Url([byte[]]$b) { [Convert]::ToBase64String($b).TrimEnd('=').Replace('+','-').Replace('/','_') }

function Call($Uri, $Body, $Session) {
  try {
    $r = Invoke-WebRequest -Method Post -Uri $Uri -Body $Body -ContentType "application/json" -WebSession $Session -UseBasicParsing
    return @{ Status = [int]$r.StatusCode; Content = $r.Content }
  } catch {
    $resp = $_.Exception.Response
    if ($null -eq $resp) { throw }
    $reader = New-Object IO.StreamReader($resp.GetResponseStream())
    return @{ Status = [int]$resp.StatusCode; Content = $reader.ReadToEnd() }
  }
}

$rng = [Security.Cryptography.RandomNumberGenerator]::Create()
$bytes = New-Object byte[] 32
$rng.GetBytes($bytes)
$secret = B64Url $bytes
$sha = [Security.Cryptography.SHA256]::Create()
$challenge = B64Url ($sha.ComputeHash([Text.Encoding]::ASCII.GetBytes($secret)))

$web = New-Object Microsoft.PowerShell.Commands.WebRequestSession
$json = @{ UserName = $user; Password = $pw; PkceChallenge = $challenge } | ConvertTo-Json
$r = Call "$base/api/auth_cookie/portal_login" $json $web
"Login status: $($r.Status)"
$r.Content

if ($r.Status -eq 202) {
  $id   = ($r.Content | ConvertFrom-Json).ChallengeId
  $code = Read-Host "Code from the email"
  $v = @{ ChallengeId = $id; Code = $code; Secret = $secret; RememberDevice = $true } | ConvertTo-Json
  $r2 = Call "$base/api/auth_cookie/mfa/verify" $v $web
  "Verify status: $($r2.Status)"
  $r2.Content.Substring(0, [Math]::Min(300, $r2.Content.Length))
  "Cookies: " + (($web.Cookies.GetCookies($base) | ForEach-Object { $_.Name }) -join ", ")
    "Cookies at the auth path: " + (($web.Cookies.GetCookies("$base/api/auth_cookie") | ForEach-Object { $_.Name }) -join ", ")

  # Second login in the same session: the mf_td cookie should skip the code.
  $second = @{ UserName = $user; Password = $pw } | ConvertTo-Json
  $r3 = Call "$base/api/auth_cookie/portal_login" $second $web
  "Second login status: $($r3.Status)  (200 = no code asked, 202 = code asked again)"
  $r3.Content.Substring(0, [Math]::Min(120, $r3.Content.Length))
}

[CmdletBinding()]
param(
    [string]$BaseUrl = "http://localhost:8088",
    [string]$EnvFile = ".env",
    [string]$Email
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Get-OptionalPropertyValue {
    param(
        [object]$Obj,
        [string[]]$CandidateNames
    )
    if ($null -eq $Obj -or ($Obj -is [string]) -or ($Obj -is [ValueType])) {
        return $null
    }
    $propNames = @($Obj.PSObject.Properties.Name)
    foreach ($name in $CandidateNames) {
        if ($propNames -contains $name) {
            $val = $Obj.$name
            if (-not [string]::IsNullOrWhiteSpace([string]$val)) {
                return [string]$val
            }
        }
    }
    return $null
}

$services = @("app1", "app2", "app3", "warehouse", "order-worker", "nginx", "rabbitmq", "soketi")
$secretKeysFromEnv = @(
    "JWT_KEY",
    "SMTP_PASSWORD",
    "PUSHER_APP_SECRET",
    "APP_DB_PASSWORD",
    "WAREHOUSE_DB_PASSWORD",
    "USERS_DB_PASSWORD",
    "PRODUCTS_DB_PASSWORD",
    "ORDERS_DB_PASSWORD",
    "NOTIFICATIONS_DB_PASSWORD",
    "CART_DB_PASSWORD",
    "REPLICATOR_PASSWORD",
    "RABBITMQ_PASSWORD",
    "REDIS_PASSWORD",
    "GRAFANA_ADMIN_PASSWORD"
)

if ([string]::IsNullOrWhiteSpace($Email)) {
    $Email = Read-Host "Demo account email"
}

$securePassword = Read-Host "Demo account password" -AsSecureString
$bstr = [System.Runtime.InteropServices.Marshal]::SecureStringToBSTR($securePassword)
$plainPassword = $null

try {
    $plainPassword = [System.Runtime.InteropServices.Marshal]::PtrToStringAuto($bstr)

    # 1) Login via Nginx and keep token in memory
    $loginBody = @{
        email    = $Email
        password = $plainPassword
    } | ConvertTo-Json

    $loginResponse = Invoke-RestMethod -Uri "$BaseUrl/api/v1/users/login" `
        -Method Post `
        -ContentType "application/json" `
        -Body $loginBody

    $token = $null
    if ($loginResponse -is [string]) {
        $token = $loginResponse
    } else {
        $token = Get-OptionalPropertyValue -Obj $loginResponse -CandidateNames @("token", "accessToken", "access_token", "jwt", "bearerToken")
        if (-not $token) {
            $nestedData = Get-OptionalPropertyValue -Obj $loginResponse -CandidateNames @("data", "result", "payload")
            if ($null -eq $nestedData -and $null -ne $loginResponse -and ($loginResponse.PSObject.Properties.Name -contains "data")) {
                $token = Get-OptionalPropertyValue -Obj $loginResponse.data -CandidateNames @("token", "accessToken", "access_token", "jwt", "bearerToken")
            }
        }
    }

    if ([string]::IsNullOrWhiteSpace($token)) {
        $foundKeys = if ($loginResponse -is [string]) { "(string response)" } else { ($loginResponse.PSObject.Properties.Name -join ", ") }
        throw "Login succeeded, but token field not found. Response keys: $foundKeys"
    }

    $headers = @{ Authorization = "Bearer $token" }

    # 2) Execute sample requests (read products + create order) to generate logs
    $productsResponse = Invoke-RestMethod -Uri "$BaseUrl/api/v1/products" -Method Get -Headers $headers -ErrorAction SilentlyContinue
    $sampleProductId = $null

    if ($productsResponse -is [System.Array] -and $productsResponse.Count -gt 0) {
        $sampleProductId = Get-OptionalPropertyValue -Obj $productsResponse[0] -CandidateNames @("id", "productId")
    } elseif ($null -ne $productsResponse -and -not ($productsResponse -is [string])) {
        $itemsProp = Get-OptionalPropertyValue -Obj $productsResponse -CandidateNames @("items")
        if ($null -ne $itemsProp -and ($productsResponse.PSObject.Properties.Name -contains "items") -and @($productsResponse.items).Count -gt 0) {
            $sampleProductId = Get-OptionalPropertyValue -Obj @($productsResponse.items)[0] -CandidateNames @("id", "productId")
        } elseif ($productsResponse.PSObject.Properties.Name -contains "data") {
            $d = $productsResponse.data
            if ($d -is [System.Array] -and $d.Count -gt 0) {
                $sampleProductId = Get-OptionalPropertyValue -Obj $d[0] -CandidateNames @("id", "productId")
            } elseif ($null -ne $d -and -not ($d -is [string]) -and ($d.PSObject.Properties.Name -contains "items") -and @($d.items).Count -gt 0) {
                $sampleProductId = Get-OptionalPropertyValue -Obj @($d.items)[0] -CandidateNames @("id", "productId")
            }
        }
    }

    if ($sampleProductId) {
        $orderBody = @{
            items = @(
                @{
                    productId = $sampleProductId
                    quantity  = 1
                }
            )
        } | ConvertTo-Json -Depth 4

        try {
            $null = Invoke-RestMethod -Uri "$BaseUrl/api/v1/orders" `
                -Method Post `
                -Headers $headers `
                -ContentType "application/json" `
                -Body $orderBody
        } catch {
            Write-Verbose "Sample order request returned non-2xx: $($_.Exception.Message)"
        }
    }

    Start-Sleep -Seconds 2

    # 3) Collect logs per service without color codes
    $serviceLogs = @{}
    foreach ($svc in $services) {
        $svcOutput = docker compose logs --no-color $svc 2>&1
        $serviceLogs[$svc] = ($svcOutput -join "`n")
    }

    # 4) Load secret values from .env without printing values
    $envMap = @{}
    if (Test-Path -Path $EnvFile) {
        foreach ($line in Get-Content -Path $EnvFile) {
            if ($line -match '^\s*([A-Z0-9_]+)\s*=\s*(.*)\s*$') {
                $k = $matches[1]
                $v = $matches[2].Trim()
                if (($v.StartsWith('"') -and $v.EndsWith('"')) -or ($v.StartsWith("'") -and $v.EndsWith("'"))) {
                    if ($v.Length -ge 2) {
                        $v = $v.Substring(1, $v.Length - 2)
                    }
                }
                $envMap[$k] = $v
            }
        }
    }

    # Build checks list (label -> secret value; never printed)
    $checks = [System.Collections.Generic.List[hashtable]]::new()

    if (-not [string]::IsNullOrEmpty($plainPassword)) {
        $checks.Add(@{ Name = "DEMO_PASSWORD"; Value = $plainPassword })
    }

    $checks.Add(@{ Name = "JWT_TOKEN_FULL"; Value = $token })

    if ($token.Length -ge 20) {
        $startIndex = [Math]::Floor($token.Length / 2) - 10
        if ($startIndex -lt 0) { $startIndex = 0 }
        $tokenSlice20 = $token.Substring($startIndex, 20)
        $checks.Add(@{ Name = "JWT_TOKEN_SLICE_20"; Value = $tokenSlice20 })
    } else {
        $checks.Add(@{ Name = "JWT_TOKEN_SLICE_20"; Value = $token })
    }

    foreach ($key in $secretKeysFromEnv) {
        if ($envMap.ContainsKey($key) -and -not [string]::IsNullOrEmpty($envMap[$key])) {
            $checks.Add(@{ Name = $key; Value = $envMap[$key] })
        }
    }

    # 5) Scan logs and print PASS / FAIL with matched service names only
    $failedCount = 0
    Write-Host "=== Secrets Log Scan Results ==="

    foreach ($check in $checks) {
        $label = $check.Name
        $secretVal = $check.Value
        $matchedServices = [System.Collections.Generic.List[string]]::new()

        foreach ($svc in $services) {
            $logText = $serviceLogs[$svc]
            if (-not [string]::IsNullOrEmpty($logText) -and $logText.IndexOf($secretVal, [System.StringComparison]::Ordinal) -ge 0) {
                $matchedServices.Add($svc)
            }
        }

        if ($matchedServices.Count -gt 0) {
            $failedCount++
            $svcList = ($matchedServices -join ", ")
            Write-Host "[FAIL] $label -> found in: $svcList"
        } else {
            Write-Host "[PASS] $label -> not found in scanned services"
        }
    }

    if ($failedCount -gt 0) {
        exit 1
    }

    exit 0
}
finally {
    if ($bstr -ne [IntPtr]::Zero) {
        [System.Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
    }
    $plainPassword = $null
}

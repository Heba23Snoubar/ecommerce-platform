[CmdletBinding()]
param(
    [string]$Since = "10m",

    [string[]]$Services = @("app1", "app2", "app3", "order-worker", "warehouse")
)

$requiredFields = @("Timestamp", "level", "service", "message")
$maxInvalidPreviewLength = 240
$overallInvalidCount = 0
$overallCommandFailure = $false
$overallLogLineCount = 0

foreach ($service in $Services) {
    $validCount = 0
    $invalidCount = 0
    $invalidExamples = [System.Collections.Generic.List[string]]::new()

    $lines = @(& docker compose logs --no-color --timestamps --since $Since $service 2>&1)
    $composeExitCode = $LASTEXITCODE

    if ($composeExitCode -ne 0) {
        $overallCommandFailure = $true
        $invalidCount++
        $details = ($lines | ForEach-Object { [string]$_ }) -join " "
        if ($details.Length -gt $maxInvalidPreviewLength) {
            $details = $details.Substring(0, $maxInvalidPreviewLength) + "..."
        }
        $invalidExamples.Add("docker compose logs failed (exit $composeExitCode): $details")
    }
    else {
        if ($lines.Count -eq 0) {
            Write-Host ("[{0}] no log lines found in the last {1}" -f $service, $Since)
        }

        foreach ($rawLine in $lines) {
            $overallLogLineCount++
            $line = [string]$rawLine

            # Remove the Compose container prefix, e.g. "app1-1 | ".
            if ($line -match '^\s*[^|]+\|\s?(?<content>.*)$') {
                $line = $Matches.content
            }

            # --timestamps adds a Docker timestamp before the service payload.
            $line = $line -replace '^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d+)?(?:Z|[+-]\d{2}:?\d{2})\s+', ''

            $problems = [System.Collections.Generic.List[string]]::new()
            $record = $null
            try {
                $record = ConvertFrom-Json -InputObject $line -ErrorAction Stop
            }
            catch {
                $problems.Add("invalid JSON")
            }

            if ($problems.Count -eq 0) {
                if ($null -eq $record -or $record -is [System.Array] -or $record -is [string] -or $record -is [ValueType]) {
                    $problems.Add("JSON value is not an object")
                }
                else {
                    $propertyNames = @($record.PSObject.Properties | ForEach-Object { $_.Name })
                    foreach ($field in $requiredFields) {
                        if ($propertyNames -cnotcontains $field) {
                            $problems.Add("missing required field '$field'")
                        }
                        elseif ($null -eq $record.PSObject.Properties[$field].Value) {
                            $problems.Add("required field '$field' is null")
                        }
                    }
                }
            }

            if ($problems.Count -eq 0) {
                $validCount++
            }
            else {
                $invalidCount++
                if ($invalidExamples.Count -lt 3) {
                    $preview = $line -replace '\s+', ' '
                    if ($preview.Length -gt $maxInvalidPreviewLength) {
                        $preview = $preview.Substring(0, $maxInvalidPreviewLength) + "..."
                    }
                    $invalidExamples.Add("$($problems -join '; '): $preview")
                }
            }
        }
    }

    $overallInvalidCount += $invalidCount
    Write-Host ("[{0}] valid={1} invalid={2}" -f $service, $validCount, $invalidCount)
    foreach ($example in $invalidExamples) {
        Write-Host ("  invalid: {0}" -f $example)
    }
}

if ($overallLogLineCount -eq 0) {
    Write-Host "No log lines were available for validation. Increase -Since or generate fresh service activity."
    exit 2
}

if ($overallCommandFailure -or $overallInvalidCount -gt 0) {
    exit 1
}

exit 0

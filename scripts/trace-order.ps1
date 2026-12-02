[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateNotNullOrEmpty()]
    [string]$CorrelationId,

    [string]$Since = "30m"
)

$services = @("nginx", "app1", "app2", "app3", "warehouse", "order-worker")

# Preserve a clear failure when Compose cannot retrieve logs (for example, when
# the project is not running), rather than reporting a misleading empty trace.
$logLines = @(& docker compose logs --no-color --timestamps --since $Since @services 2>&1)
$composeExitCode = $LASTEXITCODE
if ($composeExitCode -ne 0) {
    $details = ($logLines | ForEach-Object { [string]$_ }) -join [Environment]::NewLine
    throw "docker compose logs failed with exit code $composeExitCode.`n$details"
}

$matches = foreach ($rawLine in $logLines) {
    $line = [string]$rawLine
    if ($line -notmatch [regex]::Escape($CorrelationId)) {
        continue
    }

    # Compose prefixes lines with a container name (for example, "app1-1 |").
    # Resolve both current Compose names and the older project_service_1 form.
    $service = "unknown"
    $message = $line
    if ($line -match '^\s*(?<container>[^|]+?)\s+\|\s?(?<message>.*)$') {
        $container = $Matches.container.Trim()
        $message = $Matches.message
        foreach ($candidate in $services) {
            if ($container -eq $candidate -or
                $container -match "(?:^|[_-])$([regex]::Escape($candidate))(?:[_-]\d+)?$") {
                $service = $candidate
                break
            }
        }
    }

    $eventTime = [DateTimeOffset]::MinValue

    # Structured application logs carry an ISO-8601 timestamp in JSON.
    try {
        $entry = $message | ConvertFrom-Json -ErrorAction Stop
        if ($entry.timestamp) {
            $parsedTime = [DateTimeOffset]::MinValue
            if ([DateTimeOffset]::TryParse([string]$entry.timestamp, [ref]$parsedTime)) {
                $eventTime = $parsedTime
            }
        }
    }
    catch {
        # Nginx and other plain-text logs are handled by the patterns below.
    }

    if ($eventTime -eq [DateTimeOffset]::MinValue) {
        # Also recognize Docker's optional --timestamps prefix and ISO timestamps
        # embedded in plain-text messages.
        if ($message -match '(?<time>\d{4}-\d{2}-\d{2}[T ]\d{2}:\d{2}:\d{2}(?:\.\d+)?(?:Z|[+-]\d{2}:?\d{2})?)') {
            $parsedTime = [DateTimeOffset]::MinValue
            if ([DateTimeOffset]::TryParse($Matches.time, [ref]$parsedTime)) {
                $eventTime = $parsedTime
            }
        }
        # Nginx common-log timestamp, e.g. [02/Dec/2026:14:05:01 +0000].
        elseif ($message -match '\[(?<time>\d{2}/[A-Za-z]{3}/\d{4}:\d{2}:\d{2}:\d{2} [+-]\d{4})\]') {
            $parsedTime = [DateTimeOffset]::MinValue
            $format = 'dd/MMM/yyyy:HH:mm:ss zzz'
            $normalized = $Matches.time -replace '([+-]\d{2})(\d{2})$', '$1:$2'
            if ([DateTimeOffset]::TryParseExact(
                    $normalized, $format, [Globalization.CultureInfo]::InvariantCulture,
                    [Globalization.DateTimeStyles]::AssumeUniversal, [ref]$parsedTime)) {
                $eventTime = $parsedTime
            }
        }
    }

    [pscustomobject]@{
        Time    = $eventTime
        Service = $service
        Message = $message
    }
}

if (-not $matches) {
    Write-Host "No log lines containing correlation ID '$CorrelationId' were found in the last $Since."
    exit 0
}

$matches |
    Sort-Object -Property Time |
    ForEach-Object {
        $timeText = if ($_.Time -eq [DateTimeOffset]::MinValue) { "time unavailable" } else { $_.Time.ToString("o") }
        "[$timeText] [$($_.Service)] $($_.Message)"
    }
    
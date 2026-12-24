# Compare the select server and the IOCP server on this PC (run build.bat first)
#   -Interval 0      send the next request as soon as the reply arrives (throughput)
#   -Interval 1000   every connection sends once per second (many mostly idle connections)
#   -Disk            save every request to a file (each save waits for the disk)
param(
    [int[]]$Connections = @(50, 500, 1000, 2000, 5000),
    [string[]]$Modes = @("select", "iocp"),
    [int]$Interval = 1000,
    [int]$Seconds = 3,
    [int]$Workers = 4,
    [switch]$Disk
)

$bin = Join-Path $PSScriptRoot "..\bin\Release"
$port = 7790
$data = Join-Path $env:TEMP "rank_bench.txt"

foreach ($count in $Connections) {
    foreach ($mode in $Modes) {
        $serverArgs = "--mode $mode --port $port --workers $Workers"
        $unique = 0
        if ($Disk) {
            if (Test-Path $data) { Remove-Item $data }
            $serverArgs += " --data `"$data`""
            $unique = 1
        }

        $server = Start-Process (Join-Path $bin "BenchServer.exe") $serverArgs -PassThru -WindowStyle Hidden
        Start-Sleep -Milliseconds 300
        $result = & (Join-Path $bin "LoadClient.exe") --port $port --connections $count --seconds $Seconds --interval $Interval --unique $unique --pid $server.Id
        "{0,-6} {1}" -f $mode, $result
        Stop-Process -Id $server.Id
        $server.WaitForExit()
    }
}

if ($Disk -and (Test-Path $data)) { Remove-Item $data }

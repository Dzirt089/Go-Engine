<#
.SYNOPSIS
    Параллельный запуск заданий --strength для калибровки рангов T-088.

.DESCRIPTION
    Читает CSV заданий с колонками size,level,profile,games,seed,outName, один раз последовательно
    прогревает стенд (распаковка KataGo) и запускает задания пулом не более -Parallel процессов.
    У каждого процесса свой --out и свой лог; при ошибке любого задания возвращает код 1.
    Запускать нужно после одной сборки решения; сборку и тесты в той же рабочей копии
    одновременно не запускать.

.PARAMETER JobsPath
    Путь к CSV заданий: size,level,profile,games,seed,outName.

.PARAMETER OutputDirectory
    Каталог CSV-результатов (в него пишется --out каждого задания).

.PARAMETER LogDirectory
    Каталог логов процессов.

.PARAMETER EigenThreads
    Число потоков Eigen для KataGo; записывается в отчёт как условие измерения.

.PARAMETER Parallel
    Сколько процессов запускать одновременно.

.EXAMPLE
    pwsh -NoProfile -File docs/tasks/T-088-data/run-strength-batch.ps1 -JobsPath jobs.csv -OutputDirectory artifacts/rank-calibration/out -LogDirectory artifacts/rank-calibration/logs -EigenThreads 8 -Parallel 2
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)] [string] $JobsPath,
    [Parameter(Mandatory = $true)] [string] $OutputDirectory,
    [Parameter(Mandatory = $true)] [string] $LogDirectory,
    [int] $EigenThreads = 1,
    [int] $Parallel = 1
)

$ErrorActionPreference = 'Stop'

if ($EigenThreads -lt 1 -or $EigenThreads -gt 64) {
    Write-Error "-EigenThreads: ожидается число от 1 до 64, получено «$EigenThreads»"
    exit 1
}

if ($Parallel -lt 1) {
    Write-Error "-Parallel: ожидается число не меньше 1, получено «$Parallel»"
    exit 1
}

$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
$exe = Join-Path $root 'src/GoEngine.App.Desktop/bin/Debug/net8.0/GoEngine.App.Desktop.exe'

if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) {
    Write-Error "Не найден $exe. Соберите решение: dotnet build src/GoEngine.sln --nologo"
    exit 1
}

if (-not (Test-Path -LiteralPath $JobsPath -PathType Leaf)) {
    Write-Error "Не найден CSV заданий: $JobsPath"
    exit 1
}

New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
New-Item -ItemType Directory -Path $LogDirectory -Force | Out-Null

$jobs = @(Import-Csv -LiteralPath $JobsPath)
if ($jobs.Count -eq 0) {
    Write-Error "CSV заданий пуст: $JobsPath"
    exit 1
}

$required = @('size', 'level', 'profile', 'games', 'seed', 'outName')
foreach ($job in $jobs) {
    foreach ($column in $required) {
        if ([string]::IsNullOrWhiteSpace($job.$column)) {
            Write-Error "В строке CSV нет колонки $column (ожидаются: $($required -join ','))"
            exit 1
        }
    }
}

$duplicates = $jobs | Group-Object outName | Where-Object { $_.Count -gt 1 }
if ($duplicates) {
    Write-Error "Имена outName повторяются: $($duplicates.Name -join ', ')"
    exit 1
}

Write-Host "Go Engine: прогрев стенда (последовательный, 1 партия 9×9 против rank_20k)"

$warmupOut = Join-Path $OutputDirectory 'warmup.csv'
$warmupLog = Join-Path $LogDirectory 'warmup.log'
$warmupErr = Join-Path $LogDirectory 'warmup.err.log'
$warmupArgs = @(
    '--strength', '--size', '9', '--level', 'Kyu30', '--profile', 'rank_20k',
    '--games', '1', '--seed', '20261218', '--eigen-threads', "$EigenThreads", '--out', $warmupOut
)
$warmup = Start-Process -FilePath $exe -ArgumentList $warmupArgs -PassThru -NoNewWindow `
    -RedirectStandardOutput $warmupLog -RedirectStandardError $warmupErr
$warmup.WaitForExit()

if (Test-Path -LiteralPath $warmupErr) {
    $warmupErrorText = Get-Content -LiteralPath $warmupErr -Raw -ErrorAction SilentlyContinue
    if (-not [string]::IsNullOrWhiteSpace($warmupErrorText)) {
        Add-Content -LiteralPath $warmupLog -Value $warmupErrorText
    }
    Remove-Item -LiteralPath $warmupErr -ErrorAction SilentlyContinue
}

if ($warmup.ExitCode -ne 0) {
    Write-Host "WARMUP: FAIL (код $($warmup.ExitCode)); см. $warmupLog" -ForegroundColor Red
    exit 1
}

Write-Host 'WARMUP: OK'

function Start-StrengthJob {
    param([pscustomobject] $Job)

    $outPath = Join-Path $OutputDirectory $Job.outName
    $logPath = Join-Path $LogDirectory ($Job.outName + '.log')
    $errPath = Join-Path $LogDirectory ($Job.outName + '.err.log')
    $arguments = @(
        '--strength', '--size', $Job.size, '--level', $Job.level, '--profile', $Job.profile,
        '--games', $Job.games, '--seed', $Job.seed, '--eigen-threads', "$EigenThreads", '--out', $outPath
    )
    $process = Start-Process -FilePath $exe -ArgumentList $arguments -PassThru -NoNewWindow `
        -RedirectStandardOutput $logPath -RedirectStandardError $errPath

    return [pscustomobject]@{
        Job = $Job
        Process = $process
        Log = $logPath
        Err = $errPath
        Out = $outPath
    }
}

$pending = [System.Collections.Generic.Queue[object]]::new()
foreach ($job in $jobs) {
    $pending.Enqueue($job)
}

$running = @()
$results = @()

while ($pending.Count -gt 0 -or $running.Count -gt 0) {
    while ($running.Count -lt $Parallel -and $pending.Count -gt 0) {
        $job = $pending.Dequeue()
        $entry = Start-StrengthJob -Job $job
        $running += $entry
        Write-Host "START $($job.outName) (size=$($job.size) level=$($job.level) profile=$($job.profile) games=$($job.games) seed=$($job.seed))"
    }

    Start-Sleep -Milliseconds 250

    foreach ($entry in @($running)) {
        if (-not $entry.Process.HasExited) {
            continue
        }

        $code = $entry.Process.ExitCode
        if (Test-Path -LiteralPath $entry.Err) {
            $errorText = Get-Content -LiteralPath $entry.Err -Raw -ErrorAction SilentlyContinue
            if (-not [string]::IsNullOrWhiteSpace($errorText)) {
                Add-Content -LiteralPath $entry.Log -Value $errorText
            }
            Remove-Item -LiteralPath $entry.Err -ErrorAction SilentlyContinue
        }

        $status = if ($code -eq 0) { 'OK' } else { 'FAIL' }
        Write-Host "$status $($entry.Job.outName) (код $code)"
        $results += [pscustomobject]@{ Name = $entry.Job.outName; Code = $code; Status = $status }
        $running = @($running | Where-Object { $_ -ne $entry })
    }
}

$failed = @($results | Where-Object { $_.Code -ne 0 })
Write-Host "Go Engine: заданий $($results.Count), OK $($results.Count - $failed.Count), FAIL $($failed.Count)."

if ($failed.Count -gt 0) {
    exit 1
}

exit 0

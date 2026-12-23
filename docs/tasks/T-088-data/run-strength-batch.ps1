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

.PARAMETER ExePath
    Необязательный путь к GoEngine.App.Desktop.exe. Без него скрипт ищет сборку Debug, затем
    Release под net8.0 относительно корня репозитория.

.PARAMETER WarmupTimeoutSeconds
    Таймаут последовательного прогрева в секундах (по умолчанию 600).

.EXAMPLE
    pwsh -NoProfile -File docs/tasks/T-088-data/run-strength-batch.ps1 -JobsPath jobs.csv -OutputDirectory artifacts/rank-calibration/out -LogDirectory artifacts/rank-calibration/logs -EigenThreads 8 -Parallel 2
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)] [string] $JobsPath,
    [Parameter(Mandatory = $true)] [string] $OutputDirectory,
    [Parameter(Mandatory = $true)] [string] $LogDirectory,
    [int] $EigenThreads = 1,
    [int] $Parallel = 1,
    [string] $ExePath = '',
    [int] $WarmupTimeoutSeconds = 600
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

if ($WarmupTimeoutSeconds -lt 1) {
    Write-Error "-WarmupTimeoutSeconds: ожидается число не меньше 1, получено «$WarmupTimeoutSeconds»"
    exit 1
}

$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))

function Resolve-DesktopExe {
    if (-not [string]::IsNullOrWhiteSpace($ExePath)) {
        $candidate = $ExePath
        if (-not [System.IO.Path]::IsPathRooted($candidate)) {
            $candidate = Join-Path (Get-Location).Path $candidate
        }

        if (-not (Test-Path -LiteralPath $candidate -PathType Leaf)) {
            $candidateFromRoot = Join-Path $root $ExePath
            if (Test-Path -LiteralPath $candidateFromRoot -PathType Leaf) {
                $candidate = $candidateFromRoot
            }
            else {
                return $null
            }
        }

        return (Resolve-Path -LiteralPath $candidate).Path
    }

    $candidates = @(
        (Join-Path $root 'src/GoEngine.App.Desktop/bin/Debug/net8.0/GoEngine.App.Desktop.exe'),
        (Join-Path $root 'src/GoEngine.App.Desktop/bin/Release/net8.0/GoEngine.App.Desktop.exe')
    )

    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) {
            return $candidate
        }
    }

    return $null
}

$exe = Resolve-DesktopExe
if ($null -eq $exe) {
    Write-Error "Не найден GoEngine.App.Desktop.exe. Укажите -ExePath или соберите решение: dotnet build src/GoEngine.sln --nologo"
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

$reserved = @($jobs | Where-Object { $_.outName.Trim() -ieq 'warmup.csv' })
if ($reserved.Count -gt 0) {
    Write-Error "Имя outName «warmup.csv» зарезервировано для прогрева"
    exit 1
}

function ConvertTo-ProcessArgument {
    param([Parameter(Mandatory = $true)] [string] $Value)

    if ($Value -notmatch '[\s"]') {
        return $Value
    }

    $escaped = $Value -replace '(\\*)"', '$1$1\"'
    $escaped = $escaped -replace '(\\+)$', '$1$1'

    return '"' + $escaped + '"'
}

function Start-StrengthProcess {
    param(
        [Parameter(Mandatory = $true)] [string[]] $Arguments,
        [Parameter(Mandatory = $true)] [string] $StdOut,
        [Parameter(Mandatory = $true)] [string] $StdErr
    )

    $quoted = @($Arguments | ForEach-Object { ConvertTo-ProcessArgument -Value $_ })

    return Start-Process -FilePath $exe -ArgumentList ($quoted -join ' ') -PassThru -NoNewWindow `
        -RedirectStandardOutput $StdOut -RedirectStandardError $StdErr
}

function Stop-ProcessTree {
    param([System.Diagnostics.Process] $Process)

    if ($null -eq $Process) {
        return
    }

    try {
        if ($Process.HasExited) {
            return
        }
    }
    catch {
        return
    }

    if ($env:OS -eq 'Windows_NT') {
        try {
            & taskkill.exe /PID $Process.Id /T /F 2>$null | Out-Null
        }
        catch {
            # Нет taskkill или процесс уже завершился — ниже пробуем Stop-Process.
        }
    }

    try {
        if (-not $Process.HasExited) {
            Stop-Process -Id $Process.Id -Force -ErrorAction SilentlyContinue
        }
    }
    catch {
        # Процесс мог завершиться между проверкой и остановкой.
    }
}

function Merge-ErrorLog {
    param([string] $LogPath, [string] $ErrPath)

    if (-not (Test-Path -LiteralPath $ErrPath -PathType Leaf)) {
        return
    }

    $errorText = Get-Content -LiteralPath $ErrPath -Raw -ErrorAction SilentlyContinue
    if (-not [string]::IsNullOrWhiteSpace($errorText)) {
        Add-Content -LiteralPath $LogPath -Value $errorText
    }

    Remove-Item -LiteralPath $ErrPath -ErrorAction SilentlyContinue
}

function Test-ResultCsv {
    param([string] $Path)

    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        return $false
    }

    return ((Get-Item -LiteralPath $Path).Length -gt 0)
}

function Start-StrengthJob {
    param([pscustomobject] $Job)

    $outPath = Join-Path $OutputDirectory $Job.outName
    $logPath = Join-Path $LogDirectory ($Job.outName + '.log')
    $errPath = Join-Path $LogDirectory ($Job.outName + '.err.log')
    $arguments = @(
        '--strength', '--size', $Job.size, '--level', $Job.level, '--profile', $Job.profile,
        '--games', $Job.games, '--seed', $Job.seed, '--eigen-threads', "$EigenThreads", '--out', $outPath
    )
    $process = Start-StrengthProcess -Arguments $arguments -StdOut $logPath -StdErr $errPath

    return [pscustomobject]@{
        Job = $Job
        Process = $process
        Log = $logPath
        Err = $errPath
        Out = $outPath
    }
}

function Invoke-Batch {
    $warmup = $null
    $running = @()

    try {
        Write-Host "Go Engine: прогрев стенда (последовательный, 1 партия 9×9 против rank_20k)"

        $warmupOut = Join-Path $OutputDirectory 'warmup.csv'
        $warmupLog = Join-Path $LogDirectory 'warmup.log'
        $warmupErr = Join-Path $LogDirectory 'warmup.err.log'
        $warmupArgs = @(
            '--strength', '--size', '9', '--level', 'Kyu30', '--profile', 'rank_20k',
            '--games', '1', '--seed', '20261218', '--eigen-threads', "$EigenThreads", '--out', $warmupOut
        )
        $warmup = Start-StrengthProcess -Arguments $warmupArgs -StdOut $warmupLog -StdErr $warmupErr

        if (-not $warmup.WaitForExit($WarmupTimeoutSeconds * 1000)) {
            Stop-ProcessTree -Process $warmup
            Write-Host "WARMUP: FAIL (таймаут $WarmupTimeoutSeconds с); см. $warmupLog" -ForegroundColor Red
            return 1
        }

        Merge-ErrorLog -LogPath $warmupLog -ErrPath $warmupErr

        if ($warmup.ExitCode -ne 0) {
            Write-Host "WARMUP: FAIL (код $($warmup.ExitCode)); см. $warmupLog" -ForegroundColor Red
            return 1
        }

        if (-not (Test-ResultCsv -Path $warmupOut)) {
            Write-Host "WARMUP: FAIL (CSV не создан или пуст: $warmupOut); см. $warmupLog" -ForegroundColor Red
            return 1
        }

        Write-Host 'WARMUP: OK'

        $pending = [System.Collections.Generic.Queue[object]]::new()
        foreach ($job in $jobs) {
            $pending.Enqueue($job)
        }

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
                Merge-ErrorLog -LogPath $entry.Log -ErrPath $entry.Err

                $status = 'OK'
                $reason = ''
                if ($code -ne 0) {
                    $status = 'FAIL'
                    $reason = "код $code"
                }
                elseif (-not (Test-ResultCsv -Path $entry.Out)) {
                    $status = 'FAIL'
                    $reason = "CSV не создан или пуст: $($entry.Out)"
                }

                if ($status -eq 'OK') {
                    Write-Host "$status $($entry.Job.outName) (код $code)"
                }
                else {
                    Write-Host "$status $($entry.Job.outName) ($reason)" -ForegroundColor Red
                }

                $results += [pscustomobject]@{ Name = $entry.Job.outName; Code = $code; Status = $status; Reason = $reason }
                $running = @($running | Where-Object { $_ -ne $entry })
            }
        }

        $failed = @($results | Where-Object { $_.Status -ne 'OK' })
        Write-Host "Go Engine: заданий $($results.Count), OK $($results.Count - $failed.Count), FAIL $($failed.Count)."

        if ($failed.Count -gt 0) {
            return 1
        }

        return 0
    }
    finally {
        foreach ($entry in @($running)) {
            Stop-ProcessTree -Process $entry.Process
        }

        Stop-ProcessTree -Process $warmup
    }
}

$exitCode = Invoke-Batch
exit $exitCode

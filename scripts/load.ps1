#Requires -Version 7
<#
.SYNOPSIS
    Genera carga constante (modelo abierto) contra el Caller y resume latencias y resultados.

.DESCRIPTION
    Dispara requests a un ritmo fijo SIN esperar a que terminen los anteriores. Así, si el
    Downstream se pone lento, los requests en vuelo se acumulan como pasaría con usuarios reales,
    en vez de que la carga baje sola (que es lo que ocultaría la falla en cascada).

    Al final imprime: conteo por resultado (código HTTP, timeout del cliente o error de red),
    p50/p95/p99/máx de latencia, y guarda el detalle en CSV y el resumen en TXT en docs/evidence/.

.PARAMETER Rps
    Requests por segundo.

.PARAMETER DurationSeconds
    Duración de la carga en segundos.

.PARAMETER Target
    quotes: GET /api/quotes/{id}. orders: POST /api/orders.

.PARAMETER WithIdempotencyKey
    Solo con -Target orders: manda un Idempotency-Key único por request.

.PARAMETER TimeoutSeconds
    Paciencia del generador de carga por request (no es un timeout del Caller). Lo que tarde más
    se cuenta como "client-timeout".

.PARAMETER Label
    Nombre corto del escenario para los archivos de evidencia (por ejemplo "fase0-down").

.PARAMETER NoSave
    No guarda archivos, solo imprime el resumen.

.EXAMPLE
    ./scripts/load.ps1 -Rps 20 -DurationSeconds 30 -Label fase0-sano

.EXAMPLE
    ./scripts/load.ps1 -Rps 10 -DurationSeconds 20 -Target orders -WithIdempotencyKey -Label fase2-orders
#>
[CmdletBinding()]
param(
    [ValidateRange(1, 2000)] [int] $Rps = 20,
    [ValidateRange(1, 3600)] [int] $DurationSeconds = 30,
    [ValidateSet('quotes', 'orders')] [string] $Target = 'quotes',
    [string] $BaseUrl = 'http://localhost:5000',
    [switch] $WithIdempotencyKey,
    [ValidateRange(1, 600)] [int] $TimeoutSeconds = 30,
    [string] $Label = '',
    [string] $OutDir = (Join-Path $PSScriptRoot '..' 'docs' 'evidence'),
    [switch] $NoSave
)

$ErrorActionPreference = 'Stop'

if (-not ('ResilienceLab.LoadRunner' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ResilienceLab
{
    public sealed class Sample
    {
        public int Index;
        public double StartOffsetMs;
        public double LatencyMs;
        public string Outcome = "";
    }

    public static class LoadRunner
    {
        // Programa los disparos a ritmo fijo y no espera a cada request antes del siguiente.
        public static List<Sample> Run(string baseUrl, string target, int rps, int durationSeconds,
                                       int timeoutSeconds, bool withIdempotencyKey)
        {
            var handler = new SocketsHttpHandler
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(2),
                MaxConnectionsPerServer = int.MaxValue,
            };
            using var client = new HttpClient(handler)
            {
                BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/"),
                Timeout = Timeout.InfiniteTimeSpan,
            };

            var total = rps * durationSeconds;
            var interval = 1000.0 / rps;
            var samples = new ConcurrentBag<Sample>();
            var inFlight = new List<Task>(total);
            var clock = Stopwatch.StartNew();

            for (var i = 0; i < total; i++)
            {
                var due = i * interval;
                var wait = due - clock.Elapsed.TotalMilliseconds;
                if (wait > 1) Thread.Sleep(TimeSpan.FromMilliseconds(wait));

                var index = i;
                inFlight.Add(Task.Run(() => SendOne(client, target, index, clock, timeoutSeconds, withIdempotencyKey, samples)));
            }

            Task.WaitAll(inFlight.ToArray());
            return new List<Sample>(samples);
        }

        private static async Task SendOne(HttpClient client, string target, int index, Stopwatch clock,
                                          int timeoutSeconds, bool withIdempotencyKey, ConcurrentBag<Sample> samples)
        {
            var sample = new Sample { Index = index, StartOffsetMs = clock.Elapsed.TotalMilliseconds };
            var start = Stopwatch.GetTimestamp();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
            try
            {
                using var request = BuildRequest(target, index, withIdempotencyKey);
                using var response = await client.SendAsync(request, cts.Token);
                await response.Content.ReadAsByteArrayAsync(cts.Token);
                sample.Outcome = ((int)response.StatusCode).ToString();
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                sample.Outcome = "client-timeout";
            }
            catch (HttpRequestException ex)
            {
                sample.Outcome = "network-error:" + (ex.HttpRequestError.ToString());
            }
            catch (Exception ex)
            {
                sample.Outcome = "error:" + ex.GetType().Name;
            }
            sample.LatencyMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            samples.Add(sample);
        }

        private static HttpRequestMessage BuildRequest(string target, int index, bool withIdempotencyKey)
        {
            if (target == "orders")
            {
                var request = new HttpRequestMessage(HttpMethod.Post, "api/orders")
                {
                    Content = new StringContent("{\"productId\":\"p-" + (index % 50) + "\",\"quantity\":1}", Encoding.UTF8, "application/json"),
                };
                if (withIdempotencyKey) request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
                return request;
            }

            return new HttpRequestMessage(HttpMethod.Get, "api/quotes/item-" + (index % 100));
        }
    }
}
'@
}

function Get-Percentile([double[]] $sorted, [double] $p) {
    if ($sorted.Count -eq 0) { return [double]::NaN }
    $rank = [math]::Ceiling($p / 100 * $sorted.Count) - 1
    return $sorted[[math]::Max(0, [math]::Min($rank, $sorted.Count - 1))]
}

function Format-Stats([string] $name, [double[]] $values) {
    $sorted = $values | Sort-Object
    if (-not $sorted) { return "{0,-10} sin datos" -f $name }
    '{0,-10} n={1,-6} p50={2,8:N1} ms  p95={3,8:N1} ms  p99={4,8:N1} ms  max={5,8:N1} ms' -f `
        $name, $sorted.Count, (Get-Percentile $sorted 50), (Get-Percentile $sorted 95), (Get-Percentile $sorted 99), $sorted[-1]
}

if ($WithIdempotencyKey -and $Target -ne 'orders') {
    throw '-WithIdempotencyKey solo aplica con -Target orders.'
}

$total = $Rps * $DurationSeconds
Write-Host "Carga: $Rps req/s durante $DurationSeconds s ($total requests) contra $BaseUrl ($Target)." -ForegroundColor Cyan
Write-Host 'Corriendo... (los requests en vuelo se esperan al final)'

$started = Get-Date
$wall = [Diagnostics.Stopwatch]::StartNew()
$samples = [ResilienceLab.LoadRunner]::Run($BaseUrl, $Target, $Rps, $DurationSeconds, $TimeoutSeconds, $WithIdempotencyKey.IsPresent)
$wall.Stop()

$samples = $samples | Sort-Object Index
$ok = $samples | Where-Object { $_.Outcome -match '^2\d\d$' }

$lines = [Collections.Generic.List[string]]::new()
$lines.Add("Escenario : $(if ($Label) { $Label } else { '(sin etiqueta)' })")
$lines.Add("Inicio    : $($started.ToString('yyyy-MM-dd HH:mm:ss'))")
$lines.Add("Carga     : $Rps req/s x $DurationSeconds s = $total requests, target=$Target, idempotencyKey=$($WithIdempotencyKey.IsPresent), timeoutCliente=${TimeoutSeconds}s")
$lines.Add("Duración  : $([math]::Round($wall.Elapsed.TotalSeconds, 1)) s (incluye esperar los requests en vuelo)")
$lines.Add('')
$lines.Add('Resultados:')
foreach ($group in ($samples | Group-Object Outcome | Sort-Object Count -Descending)) {
    $lines.Add(('  {0,-28} {1,7}  ({2,5:P1})' -f $group.Name, $group.Count, ($group.Count / $samples.Count)))
}
$lines.Add('')
$lines.Add('Latencia:')
$lines.Add('  ' + (Format-Stats 'todos' ($samples | ForEach-Object LatencyMs)))
$lines.Add('  ' + (Format-Stats 'éxitos' ($ok | ForEach-Object LatencyMs)))

$summary = $lines -join [Environment]::NewLine
Write-Host ''
Write-Host $summary

if (-not $NoSave) {
    $OutDir = (New-Item -ItemType Directory -Force -Path $OutDir).FullName
    $stamp = $started.ToString('yyyyMMdd-HHmmss')
    $name = if ($Label) { "$stamp-$Label" } else { $stamp }
    $csv = Join-Path $OutDir "$name.csv"
    $txt = Join-Path $OutDir "$name.txt"

    $samples | Select-Object Index,
        @{ n = 'StartOffsetMs'; e = { [math]::Round($_.StartOffsetMs, 1) } },
        @{ n = 'LatencyMs'; e = { [math]::Round($_.LatencyMs, 1) } },
        Outcome |
        Export-Csv -Path $csv -Encoding utf8
    Set-Content -Path $txt -Value $summary -Encoding utf8

    Write-Host ''
    Write-Host "Guardado: $csv" -ForegroundColor Green
    Write-Host "Guardado: $txt" -ForegroundColor Green
}

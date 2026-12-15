# resilience-lab

Laboratorio para practicar resiliencia HTTP en .NET (timeouts, retry, circuit breaker) contra un
servicio downstream que falla a propósito, con evidencia medida antes y después de cada cambio.

> Estado: **proyecto base sin protección**. No hay resiliencia ni métricas todavía: se agregan fase por fase
> (ver [docs/DECISIONS.md](docs/DECISIONS.md) y [docs/LEARNING.md](docs/LEARNING.md)).

## Estructura

| Ruta | Qué es |
| --- | --- |
| `src/Downstream.Api` | Servicio de precios y pedidos con caos configurable en caliente (`POST /chaos`). Puerto 5100. |
| `src/Caller.Api` | API que consume al Downstream con clientes tipados (`IPricesClient`, `IOrdersClient`). Puerto 5000. |
| `tests/Caller.Tests` | Pruebas de los clientes con un `HttpMessageHandler` falso. |
| `tests/Downstream.Tests` | Pruebas de integración del caos y la idempotencia con `WebApplicationFactory`. |
| `scripts/load.ps1` | Carga constante contra el Caller; resume p50/p95/p99 y guarda evidencia. |
| `requests.http` | Llamadas de ejemplo (REST Client de VS Code). |

## Requisitos

- .NET SDK 10 (fijado en `global.json`).
- PowerShell 7 para `load.ps1`.

## Cómo correr

En dos terminales:

```powershell
dotnet run --project src/Downstream.Api
```

```powershell
dotnet run --project src/Caller.Api
```

Probar:

```powershell
Invoke-RestMethod http://localhost:5000/api/quotes/item-1
```

Pruebas:

```powershell
dotnet test
```

## Caos

```powershell
Invoke-RestMethod -Method Post http://localhost:5100/chaos -ContentType application/json -Body '{ "mode": "down" }'
```

| Modo | Efecto | Campos |
| --- | --- | --- |
| `none` | Sano (20 a 50 ms en precios) | |
| `error-rate` | Un % de requests responde 500 | `errorRatePercent`, `seed` |
| `latency` | Retraso fijo o aleatorio | `latencyMs`, `latencyMaxMs`, `seed` |
| `down` | 503 siempre | `retryAfterSeconds` (opcional) |
| `throttle` | 429 con `Retry-After` | `retryAfterSeconds` (2 por defecto) |
| `flapping` | Alterna sano y 503 cada N s, empieza sano | `flappingIntervalSeconds`, `retryAfterSeconds` |
| `connection-reset` | Corta la conexión sin responder (falla de red) | |

Todos aceptan `routes` (por ejemplo `["/api/prices"]`) para limitar el caos a ciertas rutas.

Contadores del lado del Downstream (los intentos de verdad, incluidos los reintentos que el cliente no ve):

- `GET /chaos/stats`: intentos por ruta, por resultado y por `Idempotency-Key`, y pedidos creados.
- `GET /chaos/stats/keys/{key}`: intentos de una llave.
- `POST /chaos/stats/reset`: reinicia los contadores. Hacerlo antes de cada experimento.

Cada respuesta de `/api` trae `X-Attempt-Id` con el número de intento.

## Carga

```powershell
./scripts/load.ps1 -Rps 20 -DurationSeconds 30 -Label fase0-sano
```

```powershell
./scripts/load.ps1 -Rps 10 -DurationSeconds 20 -Target orders -WithIdempotencyKey -Label orders-con-llave
```

Es de modelo abierto: dispara al ritmo pedido sin esperar respuestas, así una caída lenta acumula
requests en vuelo como con usuarios reales. Guarda `docs/evidence/<fecha>-<label>.csv` y `.txt`.
`-TimeoutSeconds` es la paciencia del generador (30 s por defecto), no un timeout del Caller.

Para ver hilos y requests en cola del Caller durante la fase 0 (no hay métricas propias todavía):

```powershell
dotnet-counters monitor -n Caller.Api --counters System.Runtime,Microsoft.AspNetCore.Hosting,System.Net.Http
```

(`dotnet tool install -g dotnet-counters` si no está instalado.)

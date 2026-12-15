# Decisiones

Registro de decisiones del laboratorio. Cada fase agrega su nota con el porqué y la evidencia
(archivo en `docs/evidence/` o captura de Grafana).

## Punto de partida (2026-12-15)

- Dos servicios en vez de uno: la resiliencia se nota cuando hay un downstream real al que se le puede inyectar caos.
- El caos se controla por endpoint (`POST /chaos`) y no por reinicio, para poder cambiar de escenario con la carga corriendo.
- El base se entrega sin paquetes de resiliencia ni de métricas: agregarlos es parte del aprendizaje.
- Las APIs corren con `dotnet run` para depurar fácil. Prometheus y Grafana irán en Docker Compose, armado a mano en la fase 6. El proyecto base no incluye `infra/`.
- Se usa el diagrama y el documento de conceptos de `docs/` como referencia de diseño.

## Proyecto base (2026-12-14)

- **.NET 10 (LTS).** Fijado en `global.json` con `rollForward: latestFeature`. .NET 11 ya existe pero es STS.
- **Contadores del lado del Downstream** (`GET /chaos/stats`). El header `X-Attempt-Id` no basta para contar reintentos: el cliente nunca ve las respuestas intermedias. La cuenta confiable de "cuántos intentos llegaron" es la del servidor, por ruta, por resultado y por `Idempotency-Key`.
- **Modo `connection-reset`.** Los otros modos devuelven códigos HTTP; este corta la conexión para producir una falla de red real (`HttpRequestException`) y poder probar que se reintenta.
- **Semilla (`seed`) en el caos aleatorio.** Para que la comparación fase 0 contra estado final use la misma secuencia de fallas. Con carga concurrente el orden de llegada varía, así que la repetición es aproximada; con requests secuenciales es exacta.
- **Caos por ruta (`routes`).** Permite tumbar precios y dejar pedidos sanos (o al revés), útil para la configuración por dependencia de la fase 5.
- **Dos clientes tipados (`IPricesClient`, `IOrdersClient`) en vez de uno.** GET y POST tienen reglas de reintento distintas; con dos clientes cada uno puede tener su propio pipeline.
- **Idempotencia en el Downstream:** misma llave y mismo contenido → mismo pedido (200 con `Idempotent-Replayed: true`); misma llave con otro contenido → 422. Dos intentos en paralelo con la misma llave crean un solo pedido.
- **Caller sin protección:** reenvía tal cual el código del Downstream (incluidos 429 y 503, sin `Retry-After`). Las excepciones (red, cancelación) salen como 500 ProblemDetails por el manejador global. `HttpClient.Timeout` queda en su valor por defecto (100 s). Decidir qué devolver en cada caso es parte de las fases 1 y 3.
- **Log de llamadas salientes en el cliente tipado** (`OutgoingCall`), no en un `DelegatingHandler`. Mide la operación completa. Al agregar resiliencia hay que decidir si también se quiere un log por intento, y dónde va en el orden del pipeline.
- **`load.ps1` de modelo abierto** con resumen de percentiles y CSV, porque antes de la fase 6 es la única fuente de números.
- **`Directory.Build.props`** con nullable y warnings como errores para todos los proyectos.

## Fase 0: línea base

_Pendiente._

# Conceptos de resiliencia (guía de repaso)

Guía para refrescar y dominar el patrón antes y durante el laboratorio. Está escrita para poder explicarlo en voz alta, no solo para recordarlo. Los nombres de opciones y métricas hay que verificarlos contra la documentación vigente al implementar.

![Pipeline de resiliencia con Polly](diagrams/polly_resilience.png)

## 1. Por qué existe esto

Un servicio A llama a un servicio B. Si B se pone lento, A no falla de inmediato: sus hilos y conexiones quedan esperando. A deja de responder a sus propios clientes, y así la falla sube por la cadena (falla en cascada). La resiliencia busca dos cosas: que un problema pasajero no se note, y que un problema largo no arrastre al resto.

Regla útil: una llamada lenta es peor que una llamada que falla rápido, porque ocupa recursos mientras espera.

## 2. Tipos de falla

- **Transitoria:** se arregla sola en segundos (un timeout aislado, un 503 breve, una conexión reseteada, un 429). Vale la pena reintentar.
- **Persistente:** el servicio está caído o roto (despliegue malo, base de datos caída). Reintentar solo agrega carga. Aquí entra el circuit breaker.
- **Lógica o de cliente (4xx salvo 408 y 429):** el request está mal. No se reintenta nunca, el resultado sería el mismo.

## 3. Timeouts

Dos niveles, con propósitos distintos:

- **Timeout por intento:** corta una llamada individual que se quedó pegada, para que cuente como falla y se pueda reintentar.
- **Timeout total:** tope de toda la operación, reintentos incluidos. Es lo que el cliente del Caller realmente espera.

Condición: el timeout total debe ser mayor que un intento, pero menor que la paciencia del cliente. Con 3 intentos de 2 s y esperas entre ellos, un total de 10 s es razonable, uno de 3 s no deja espacio para reintentar.

Dos trampas: `HttpClient.Timeout` por sí solo cubre todo el request y no distingue intentos, y si el `CancellationToken` no llega hasta el HttpClient, el timeout no corta nada de verdad.

## 4. Retry

- **Backoff exponencial:** esperar cada vez más (por ejemplo base × 2^intento, con un tope). Da tiempo al servicio para recuperarse.
- **Jitter:** agregar aleatoriedad a la espera. Sin jitter, mil clientes que fallaron a la vez reintentan a la vez y vuelven a tumbar al servicio (tormenta de reintentos o thundering herd).
- **Máximo de intentos:** pocos. Tres suele bastar. Más intentos multiplican la carga justo cuando el downstream está mal.
- **Qué se reintenta:** solo fallas transitorias (5xx, 408, 429, errores de red). Nunca un 400, 401, 404.
- **Retry-After:** si el downstream dice cuánto esperar (429 o 503), respetarlo en vez de usar el backoff propio.
- **Idempotencia:** reintentar un GET es seguro. Reintentar un POST puede crear dos pedidos. Solo se reintenta si la operación es idempotente o lleva una llave de idempotencia (`Idempotency-Key`) que el downstream respeta.

Pregunta clásica: si el timeout fue de lectura, ¿el downstream procesó o no el request? No se sabe. Por eso la llave de idempotencia importa.

## 5. Circuit breaker

Protege al downstream (y al propio Caller) cuando la falla ya no es pasajera. Tres estados:

- **Closed (cerrado):** las llamadas pasan. Se miden los resultados.
- **Open (abierto):** se superó el umbral. Las llamadas fallan de inmediato, sin tocar al downstream. Dura un tiempo fijo.
- **Half-open (semiabierto):** pasada la pausa, se deja pasar una llamada de prueba. Si sale bien, vuelve a Closed. Si falla, vuelve a Open.

Parámetros que hay que saber explicar:

- **Failure ratio:** proporción de fallas que abre el circuito (por ejemplo 50%).
- **Minimum throughput:** mínimo de llamadas en la ventana antes de evaluar. Sin esto, 1 falla de 1 llamada abriría el circuito.
- **Sampling duration:** ventana de tiempo sobre la que se mide el ratio.
- **Break duration:** cuánto tiempo permanece abierto antes de probar.

Cuando está abierto hay que decidir qué recibe el cliente: un valor de reserva (cache, valor por defecto) o un error rápido y claro (503 con `Retry-After`). No se encolan llamadas detrás de un servicio muerto.

El estado del breaker vive en memoria y debe compartirse entre requests. Si se crea un pipeline nuevo por cada request, el breaker nunca acumula fallas y no sirve de nada.

## 6. Fallback y degradación

Cuando todo lo demás falla, devolver algo útil y honesto: dato en cache marcado como desactualizado, respuesta parcial, o un error con instrucciones. Debe ser consciente: un fallback que oculta la falla sin avisar daña la observabilidad.

## 7. Orden de las capas

De afuera hacia adentro: timeout total, retry, circuit breaker, timeout por intento. El handler estándar de Microsoft agrega un limitador de tasa al principio.

Por qué ese orden:

- El timeout total envuelve a todo, así el cliente tiene un tope real.
- El retry envuelve al breaker: cada intento pasa por el breaker, y si está abierto el intento falla rápido y el retry decide si espera o se rinde.
- El breaker envuelve al timeout por intento: así los timeouts cuentan como fallas para el breaker.

Trampa frecuente: reintentos anidados. Si el Caller reintenta 3 veces y el downstream, a su vez, reintenta 3 veces contra un tercero, un solo request puede generar 9 llamadas. En cadenas de servicios se reintenta en una sola capa.

## 8. Otras piezas (para saber nombrarlas)

- **Bulkhead:** límite de concurrencia por dependencia, para que una lenta no acapare todos los hilos.
- **Rate limiter:** controla cuántas llamadas salen por segundo.
- **Hedging:** lanzar una segunda llamada si la primera tarda mucho. Solo con operaciones idempotentes.

## 9. Observabilidad con Prometheus y Grafana

Qué medir en un pipeline de resiliencia:

- Resultado de cada llamada saliente: éxito, error, timeout, rechazada por circuito abierto.
- Cantidad de reintentos.
- Estado del breaker (cerrado, abierto, semiabierto) y sus cambios.
- Fallbacks devueltos.
- Latencia por intento y latencia total.

Tipos de métrica en Prometheus:

- **Counter:** solo sube (llamadas, errores, reintentos). Se consulta con `rate()`.
- **Gauge:** sube y baja (estado del breaker, conexiones abiertas).
- **Histogram:** distribución en cubetas (latencia). Permite calcular percentiles.

Ejemplos de consulta (los nombres de métrica son de ejemplo):

- Tasa de errores por segundo: `sum(rate(llamadas_total{resultado="error"}[5m]))`
- Porcentaje de error: el anterior dividido entre `sum(rate(llamadas_total[5m]))`
- P95 de latencia: `histogram_quantile(0.95, sum by (le) (rate(latencia_bucket[5m])))`
- Reintentos por minuto: `sum(rate(reintentos_total[1m])) * 60`

Cuidado con la cardinalidad: no poner IDs de usuario ni de request como etiqueta. Cada valor distinto crea una serie nueva y puede tumbar a Prometheus.

Polly v8 y las métricas nativas de .NET ya emiten telemetría por su cuenta (eventos de estrategia, duración de intentos y de pipeline). Verificar los nombres vigentes antes de construir paneles. Decisión de la fase 6: métricas propias con `prometheus-net` o las nativas por OpenTelemetry.

## 10. Cómo se prueba

- Pruebas unitarias con un `HttpMessageHandler` falso que responde una secuencia programada (por ejemplo 500, 500, 200) y verifica cuántos intentos hubo.
- Para no esperar de verdad, usar `TimeProvider` de prueba que adelante el reloj.
- Pruebas de reglas: un POST sin llave no se reintenta, un 400 no se reintenta, un 429 respeta `Retry-After`, el breaker se abre con el ratio configurado.
- Pruebas de carga con caos controlado (`load.ps1` más los modos de `POST /chaos`) mirando Grafana.

## 11. Cómo medir si la resiliencia ayudó

Para atribuir una mejora de tiempos de respuesta hay que comparar bajo las mismas condiciones, con y sin resiliencia, y mirar los percentiles altos (p95, p99), no solo el promedio. Mecanismos que normalmente explican una mejora: menos hilos esperando a un servicio lento (por los timeouts y el breaker), menos colas largas, errores transitorios absorbidos por retry. Hay que confirmar cuál aplica con datos del propio experimento antes de afirmarlo.

## 12. Cómo contarlo en 90 segundos

Estructura sugerida (llenar con datos propios):

1. Situación: qué servicio llamaba a cuál y qué problema había (lentitud, fallas intermitentes, cascadas).
2. Qué se construyó: una librería compartida con retry y circuit breaker, registrada por DI y configurable por dependencia, usada por varios equipos.
3. Decisiones clave: qué se reintentaba y qué no, cómo se evitó la tormenta de reintentos, cómo se eligieron los umbrales del breaker, qué pasaba con el circuito abierto.
4. Resultado: el dato medido que se puede defender (en el laboratorio, el de Grafana; del trabajo anterior, solo lo que de verdad se midió y cómo).
5. Qué se aprendió o qué se haría distinto.

## 13. Preguntas típicas de entrevista

- ¿Por qué jitter? Para que los clientes no reintenten sincronizados y vuelvan a saturar al servicio.
- ¿Cuándo no se debe reintentar? Con errores de cliente, con operaciones no idempotentes sin llave, y cuando el servicio ya está abierto por breaker.
- ¿Por qué el timeout total y el de intento son distintos? Uno limita lo que espera el cliente, el otro limita una llamada pegada para poder reintentar.
- ¿Qué pasa con un breaker por cliente HTTP si ese cliente llama a varios hosts? Si comparten breaker, la falla de uno abre el circuito para todos. Se separa por dependencia.
- ¿Qué devuelves con el circuito abierto? Depende del caso de negocio: dato en cache marcado, valor por defecto o error rápido con `Retry-After`.
- ¿Cómo evitas reintentos multiplicados en una cadena de servicios? Reintentar en una sola capa, normalmente la más cercana al cliente, y propagar un presupuesto de tiempo.
- ¿Cómo sabes que funciona en producción? Métricas de reintentos, estado del breaker, tasa de errores y latencia p95 y p99, con alertas sobre breaker abierto sostenido.
- ¿Cómo lo pruebas sin esperar? Handler falso con respuestas programadas y reloj de prueba.

## 14. Errores comunes (para revisar en los PR)

- Crear el pipeline o el HttpClient por request, así no se comparte el estado del breaker.
- Reintentar un POST sin llave de idempotencia.
- Olvidar el timeout por intento, con lo cual un intento colgado consume todo el tiempo total.
- Retry y breaker en el orden equivocado.
- Etiquetas de métrica con valores casi infinitos.
- Fallback que traga el error sin dejar rastro.

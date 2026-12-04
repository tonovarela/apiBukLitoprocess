# SPEC 05 — Saldos de vacaciones de los empleados activos desde Buk

> **Estado:** Implementado
> **Depende de:** Ninguna (reutiliza `ResponseListColaborador`, `RestClientService` y `ApiClientNames.Buk`)
> **Fecha:** 2026-12-02
> **Objetivo:** Que `GET /api/colaborador/vacaciones/saldos` descargue de Buk a todos los empleados activos, consulte el saldo de vacaciones de cada uno y devuelva una lista de `SaldoVacacionesDTO` (`id`, `full_name`, `rfc`, `idColaborador`, `stock` y un stock por tipo), lista para guardarse en una tabla de SQL Server.

## Por qué existe esta spec

El 2026-12-02 se generó a mano un Excel (`vacaciones_disponibles.xlsx`) con un script Python fuera de la API. El usuario quiere que esa información termine en una tabla de SQL Server. Esta spec lleva la rutina a la API en C#: obtener, mapear y exponer los datos. El guardado en BD va en una spec aparte (ver *Fuera de alcance*). Aquí solo se define la interfaz del repositorio y su contrato.

La forma de las respuestas se verificó contra Buk el 2026-12-02:

**`GET employees/active?page_size=100`**

- Respondió 200. Trajo 324 empleados en 4 páginas (`pagination.total_pages = 4`), con `id` únicos. El `id` máximo es 5652.
- `pagination.count` es el número de elementos **de esa página**, no el total. `pagination.next` trae la URL de la página siguiente, y `page=N` funciona.
- Con `page_size=1` Buk usó 25 por página. Aplica un mínimo de 25, igual que en la SPEC 02.
- Sin `/mexico` en la ruta (`/api/v1/employees/active`) también responde 200 con los mismos datos. Es lo que pasa con `BukApiSettings__Url_API` sin `/` al final (ver *Riesgos*).
- Sin `Accept: application/json` Buk responde **406**. El cliente `ApiClientNames.Buk` ya manda ese header en `Program.cs`.
- 323 empleados vienen con `status = "activo"` y 1 con `"inactivo"`. Ese es una alta con `current_job.start_date = 2026-12-02` y `active_until = 2027-01-23`. Se toma lo que Buk devuelve, sin filtrar por `status`.

Campos que se usan de cada elemento de `data[]` (ejemplo **sintético**):

```json
{
  "id": 4099,
  "full_name": "Nombre Apellido Apellido",
  "rfc": "XAXX010101000",
  "custom_attributes": { "idColaborador": "3663" }
}
```

- `full_name` mide como máximo 36 caracteres y `rfc` 13. Ninguno viene `null`.
- `custom_attributes.idColaborador` llega como texto numérico. Lo traen los 324, sin repetidos, con 4 dígitos como máximo.

**`GET employees/{id}/vacations_available`**

- Respondió 200 para los 324 empleados.
- Con un `id` que no existe responde **404** con `{"errors":["No se encontró el Colaborador"]}`.
- `employee_id` coincide con el `id` consultado en los 324 casos.
- La respuesta repite datos del empleado (`full_name`, `civil_status`, `current_job`…). Solo se usa `vacations`:

```json
{
  "employee_id": 4099,
  "vacations": [
    { "name": "vacaciones_litoprocess_c1", "stock": 0 },
    { "name": "legales", "stock": 0.2 }
  ]
}
```

Valores observados en `vacations[]`:

| `name`                      | Empleados | `stock` mínimo | `stock` máximo |
| --------------------------- | --------- | -------------- | -------------- |
| `vacaciones_litoprocess_c1` | 305       | -39.6          | 46.8           |
| `legales`                   | 4         | 0.2            | 24.0           |
| `vacaciones_litoprocess`    | 2         | -2.0           | -1.0           |

- 6 empleados traen 2 tipos: `vacaciones_litoprocess_c1` más `legales` o `vacaciones_litoprocess`.
- 19 empleados traen `vacations: []`.
- `stock` llega como número entero o decimal, con 2 decimales como máximo. Puede ser negativo.
- Cada elemento solo trae `name` y `stock`.

## Alcance

**Incluye:**

- Modelo de la respuesta de `vacations_available` en `ResponseApi/ResponseVacacionesDisponibles.cs`.
- DTO nuevo `DTOs/SaldoVacacionesDTO.cs`.
- Mapper `mappers/SaldoVacacionesExtensions.cs`, que arma `SaldoVacacionesDTO` a partir de `ColaboradorResponse` y de la lista de `vacations`.
- Interfaz `repository/interfaces/ISaldoVacacionesRepository.cs` con `GuardarSaldos` y su contrato. **Sin implementación.**
- Servicio nuevo `Services/SaldoVacacionesService.cs` con la lógica: paginar empleados, consultar saldos con concurrencia limitada, mapear y, si hay repositorio, guardar.
- Endpoint `GET api/colaborador/vacaciones/saldos` en `ColaboradorController`.
- Registro de `SaldoVacacionesService` en `Program.cs`.
- Handler de pruebas `FakeBukRutasHttpMessageHandler`, que responde según la URL.
- Pruebas `SaldoVacacionesExtensionsTests.cs` y `SaldoVacacionesServiceTests.cs` con JSON sintético.

**Fuera de alcance (para specs futuras):**

- Crear la tabla en SQL Server, la clase `SaldoVacacionesRepository`, su SQL y su registro en DI. Va en la spec de persistencia.
- Generar el Excel desde la API.
- Historial de saldos (guardar una foto por día).
- Programar la consulta automáticamente (cron, hosted service).
- Filtrar empleados por `status`, empresa, área o tipo de colaborador.
- Traducir o renombrar los tipos de vacación.
- Cambios a `ColaboradorDTO`, `ColaboradorResponse` o `ResponseListColaborador`.

## Modelo de datos

### Respuesta de Buk — `ResponseApi/ResponseVacacionesDisponibles.cs`

Namespace `apiBukLitoprocess.responseApi`. Solo se declaran los campos que se usan.

```csharp
public class ResponseVacacionesDisponibles
{
    [JsonPropertyName("employee_id")] [JsonConverter(typeof(FlexibleLongConverter))]
    public long employee_id { get; set; }

    [JsonPropertyName("vacations")]
    public List<VacacionDisponibleRest>? vacations { get; set; }
}

public class VacacionDisponibleRest
{
    [JsonPropertyName("name")]  public string? name { get; set; }
    [JsonPropertyName("stock")] public decimal? stock { get; set; }
}
```

`stock` es `decimal?` para no arrastrar errores de punto flotante al sumar (`-0.9 + 0.2`). `System.Text.Json` deserializa a `decimal` tanto `0` como `25.0` o `-39.6`.

La lista de empleados se lee con `ResponseListColaborador` / `ColaboradorResponse`, que ya existen y traen `id`, `full_name`, `rfc` y `custom_attributes.idColaborador`.

### `SaldoVacacionesDTO` — `DTOs/SaldoVacacionesDTO.cs`

Namespace `apiBukLitoprocess.DTOs`. Los nombres siguen los campos que pidió el usuario.

```csharp
public class SaldoVacacionesDTO
{
    public required long id { get; set; }
    public required string full_name { get; set; }
    public required string rfc { get; set; }
    public required string idColaborador { get; set; }
    public decimal? stock { get; set; }
    public decimal? stock_vacaciones_litoprocess_c1 { get; set; }
    public decimal? stock_vacaciones_litoprocess { get; set; }
    public decimal? stock_legales { get; set; }
}
```

### Constantes de tipos — en `mappers/SaldoVacacionesExtensions.cs`

```csharp
public static class TiposVacacion
{
    public const string LitoprocessC1 = "vacaciones_litoprocess_c1";
    public const string Litoprocess   = "vacaciones_litoprocess";
    public const string Legales       = "legales";
}
```

### Mapeo → `SaldoVacacionesDTO` — `mappers/SaldoVacacionesExtensions.cs`

| `SaldoVacacionesDTO`              | Origen en Buk | Regla |
| --------------------------------- | ------------- | ----- |
| `id`                              | `employees/active` → `id` | Tal cual. Si viene `null`, el empleado no se mapea (ver servicio) |
| `full_name`                       | `full_name` | `Trim()`. `null` → `""` |
| `rfc`                             | `rfc` | `Trim().ToUpperInvariant()`. `null` → `""` |
| `idColaborador`                   | `custom_attributes.idColaborador` | `Trim()`. `null` → `"0"`, la misma regla que `ColaboradorExtensions` |
| `stock`                           | `vacations[].stock` | Suma de los `stock` no nulos de **todos** los tipos, incluidos los desconocidos. Con `vacations` vacío o `null` → `null` |
| `stock_vacaciones_litoprocess_c1` | `vacations[name = "vacaciones_litoprocess_c1"].stock` | Tal cual. Si el tipo no viene → `null` |
| `stock_vacaciones_litoprocess`    | `vacations[name = "vacaciones_litoprocess"].stock` | Igual |
| `stock_legales`                   | `vacations[name = "legales"].stock` | Igual |

Reglas adicionales:

- `name` se compara con `StringComparer.OrdinalIgnoreCase`, sin `Trim()`.
- Si un tipo se repite en la misma respuesta, su columna lleva la suma de sus `stock` y `stock` los cuenta a todos. Hoy no pasa.
- Un tipo que no está en `TiposVacacion` suma a `stock`, pero no tiene columna propia. El mapper no registra nada en el log; eso lo hace el servicio.
- `stock` no se redondea.

Funciones públicas:

```csharp
public static SaldoVacacionesDTO ToSaldoVacacionesDTO(
    this ColaboradorResponse empleado,
    IReadOnlyCollection<VacacionDisponibleRest>? vacaciones);

public static IEnumerable<string> TiposDesconocidos(
    IReadOnlyCollection<VacacionDisponibleRest>? vacaciones);
```

`ToSaldoVacacionesDTO` asume `empleado.id.HasValue`. Si no lo tiene, lanza `ArgumentException`.

Ejemplos esperados:

| `vacations` | `stock` | `_c1` | `_litoprocess` | `_legales` |
| ----------- | ------- | ----- | -------------- | ---------- |
| `[{c1, 19}]` | `19` | `19` | `null` | `null` |
| `[{c1, -0.9}]` | `-0.9` | `-0.9` | `null` | `null` |
| `[{c1, 25.0}, {vacaciones_litoprocess, -1.0}]` | `24.0` | `25.0` | `-1.0` | `null` |
| `[{c1, 0}, {legales, 0.2}]` | `0.2` | `0` | `null` | `0.2` |
| `[]` | `null` | `null` | `null` | `null` |
| `[{c1, 10}, {otro_tipo, 3}]` | `13` | `10` | `null` | `null` |
| `[{c1, null}]` | `null` | `null` | `null` | `null` |
| `[{c1, null}, {legales, 2}]` | `2` | `null` | `null` | `2` |

Si **todos** los `stock` de la lista son `null`, `stock` es `null`. Si al menos uno trae valor, `stock` es la suma de los que traen valor.

### Interfaz del repositorio — `repository/interfaces/ISaldoVacacionesRepository.cs`

Namespace `apiBukLitoprocess.repository.interfaces`.

```csharp
public interface ISaldoVacacionesRepository
{
    Task GuardarSaldos(List<SaldoVacacionesDTO> saldos);
}
```

**Contrato** (lo implementa la spec de persistencia):

- La tabla guarda la **foto actual** de saldos, una fila por empleado (`id` de Buk).
- `GuardarSaldos` reemplaza la foto completa en **una transacción de todo o nada**. Los empleados que ya no vienen en la lista dejan de estar en la tabla.
- Con la lista vacía, no toca la tabla. Así una respuesta vacía de Buk no borra los saldos.
- Los `stock` `null` se guardan como `NULL`. `""` se guarda como `''`.
- Ante cualquier error hace rollback y relanza la excepción.

Columnas propuestas, a confirmar en la spec de persistencia contra el esquema real:

| Columna                           | Tipo propuesto  | Nulos | Origen |
| --------------------------------- | --------------- | ----- | ------ |
| `id_buk`                          | `int`           | No (PK) | `id` |
| `nombre_completo`                 | `varchar(150)`  | No    | `full_name` |
| `rfc`                             | `varchar(13)`   | No    | `rfc` |
| `id_colaborador`                  | `varchar(20)`   | No    | `idColaborador` |
| `stock`                           | `decimal(9,2)`  | Sí    | `stock` |
| `stock_vacaciones_litoprocess_c1` | `decimal(9,2)`  | Sí    | igual |
| `stock_vacaciones_litoprocess`    | `decimal(9,2)`  | Sí    | igual |
| `stock_legales`                   | `decimal(9,2)`  | Sí    | igual |
| `fecha_actualizacion`             | `datetime`      | No    | Hora de México al guardar |

### Servicio — `Services/SaldoVacacionesService.cs`

Namespace `apiBukLitoprocess.Services`.

```csharp
public class SaldoVacacionesService
{
    public const int MaximoConsultasSimultaneas = 5;

    public SaldoVacacionesService(
        RestClientService restClient,
        ISaldoVacacionesRepository? saldoVacacionesRepository = null);

    public Task<List<SaldoVacacionesDTO>> ObtenerSaldos();
}
```

El repositorio es opcional. Mientras no exista la spec de persistencia, no se registra en DI y el contenedor pasa `null`. El endpoint funciona igual y solo devuelve los datos.

Flujo de `ObtenerSaldos`:

1. Llamar a `ObtenerPaginadoAsync<ResponseListColaborador, ColaboradorResponse, ColaboradorResponse>` con `ApiClientNames.Buk` y estos parámetros:
   - Página 1: `employees/active?page_size=100`.
   - Página N: `employees/active?page={page}&page_size=100`.
   - Elementos: `r => r.data`.
   - Total de páginas: `r => r.pagination?.TotalPages ?? 1`.
   - Mapeo: identidad.
2. Omitir los empleados sin `id`. Si hay alguno, `EventLogger.Warning` con cuántos fueron.
3. Para cada empleado, pedir `employees/{id}/vacations_available` con `GetAsync<ResponseVacacionesDisponibles>`, con máximo `MaximoConsultasSimultaneas` peticiones a la vez (`SemaphoreSlim`).
   - Un **404** se toma como empleado sin saldos: `vacaciones = null`. Se registra con `EventLogger.Warning` indicando el `id`.
   - Cualquier otro código distinto de 2xx, o un error de red, **detiene todo**: la excepción sube y no se guarda nada.
4. Mapear cada empleado con `ToSaldoVacacionesDTO`, **conservando el orden** de `employees/active`.
5. Reunir los tipos que devuelve `TiposDesconocidos` en todos los empleados. Si hay alguno, `EventLogger.Warning` con los nombres y cuántos empleados los traen.
6. Si hay al menos un saldo y el repositorio no es `null`, llamar a `GuardarSaldos(saldos)` una sola vez.
7. Devolver la lista.

El servicio no atrapa excepciones, salvo el 404 del paso 3. Para distinguirlo usa `HttpRequestException` con `StatusCode == HttpStatusCode.NotFound`, que es lo que lanza `EnsureSuccessStatusCode` en `RestClientService.GetAsync`.

### Endpoint — `ColaboradorController`

`[HttpGet("vacaciones/saldos")]` → `GET /api/colaborador/vacaciones/saldos`. No recibe parámetros.

- Se inyecta `SaldoVacacionesService` en el constructor del controller, junto a los servicios actuales.
- Éxito: `200` con `{ success = true, statusCode = 200, total = saldos.Count, data = List<SaldoVacacionesDTO> }`.
- Error: `Console.WriteLine(e.GetBaseException().Message)` y `500` con `{ success = false, statusCode = 500, message = "Internal server error" }`, igual que los demás endpoints del controller.
- La ruta no choca con el `GET vacaciones` que ya existe.

### Registro en DI — `Program.cs`

- Agregar `builder.Services.AddScoped<SaldoVacacionesService>();` junto a los demás servicios.
- **No** registrar `ISaldoVacacionesRepository` en esta spec.

## Plan de implementación

1. **Modelo de respuesta y DTO.** Crear `ResponseApi/ResponseVacacionesDisponibles.cs` y `DTOs/SaldoVacacionesDTO.cs`. Ejecutar `dotnet build`: debe compilar.
2. **Mapper y sus pruebas.**
   - Crear `mappers/SaldoVacacionesExtensions.cs` con `TiposVacacion`, `ToSaldoVacacionesDTO` y `TiposDesconocidos`.
   - Crear `tests/apiBukLitoprocess.Tests/SaldoVacacionesExtensionsTests.cs` con un caso por fila de la tabla de ejemplos.
   - Agregar casos para `full_name` y `rfc` con espacios, `rfc` en minúsculas, `idColaborador` `null` (→ `"0"`), `name` en mayúsculas (`"LEGALES"` cae en `stock_legales`) y empleado sin `id` (lanza `ArgumentException`).
   - Ejecutar `dotnet test`: debe pasar.
3. **Interfaz del repositorio.** Crear `repository/interfaces/ISaldoVacacionesRepository.cs`. Ejecutar `dotnet build`.
4. **Handler de pruebas.** Crear `tests/apiBukLitoprocess.Tests/FakeBukRutasHttpMessageHandler.cs`:
   - Recibe una función `Func<HttpRequestMessage, (HttpStatusCode, string)>`, o un diccionario de *fragmento de URL → respuesta*, con una respuesta por defecto de 404.
   - Guarda las peticiones en una colección segura para hilos (`ConcurrentQueue<string>` con `RequestUri.PathAndQuery`).
   - Lleva el máximo de peticiones simultáneas observadas, para probar el límite de concurrencia. Un `Task.Delay` corto dentro de `SendAsync` ayuda a que se traslapen.
   - No se modifica `FakeBukHttpMessageHandler`.
5. **Servicio y sus pruebas.** Crear `Services/SaldoVacacionesService.cs`. Crear `tests/apiBukLitoprocess.Tests/SaldoVacacionesServiceTests.cs`, armado como `ReclutamientoServiceTests`: `Mock<IHttpClientFactory>` que devuelve un `HttpClient` con el handler nuevo y `BaseAddress` de prueba, más `Mock<ISaldoVacacionesRepository>`. Los casos son:
   - 3 empleados en 1 página, cada uno con su respuesta de vacaciones. Hay 1 petición a `employees/active?page_size=100` y 3 a `employees/{id}/vacations_available`. `GuardarSaldos` se llama 1 vez con 3 elementos, en el mismo orden de Buk.
   - `total_pages = 2`. Hay una petición a `employees/active?page=2&page_size=100` y se consultan los saldos de los empleados de ambas páginas.
   - Un empleado responde 404 en `vacations_available`. La lista trae al empleado con los cuatro `stock` en `null` y `GuardarSaldos` se llama.
   - Un empleado responde 500 en `vacations_available`. Se lanza `HttpRequestException` y `GuardarSaldos` no se llama.
   - `employees/active` responde 500. Se lanza `HttpRequestException` y no hay peticiones a `vacations_available`.
   - `data: []`. No hay peticiones a `vacations_available`, `GuardarSaldos` no se llama y se devuelve una lista vacía.
   - Un empleado con `id: null`. No se consulta su saldo y no aparece en la lista.
   - 20 empleados. El máximo de peticiones simultáneas a `vacations_available` no pasa de 5.
   - Con `saldoVacacionesRepository = null`, el servicio devuelve la lista sin lanzar excepción.
   - El repositorio lanza una excepción. `ObtenerSaldos` la propaga.

   Ejecutar `dotnet test`: debe pasar.
6. **Endpoint y registro en DI.**
   - Agregar el endpoint a `ColaboradorController` e inyectar `SaldoVacacionesService`.
   - Registrar el servicio en `Program.cs`.
   - Ejecutar `dotnet run` y llamar `GET /api/colaborador/vacaciones/saldos`.
   - Comparar el resultado con `vacaciones_disponibles.xlsx` del 2026-12-02 (ver criterios).

## Criterios de aceptación

**Mapper**

- [ ] `dotnet build` compila sin errores y `dotnet test` pasa.
- [ ] `[{c1, 25.0}, {vacaciones_litoprocess, -1.0}]` produce `stock == 24.0m`, `stock_vacaciones_litoprocess_c1 == 25.0m` y `stock_vacaciones_litoprocess == -1.0m`.
- [ ] `[{c1, 0}, {legales, 0.2}]` produce `stock == 0.2m` y `stock_legales == 0.2m`.
- [ ] `vacations: []` produce los cuatro `stock` en `null`.
- [ ] Un tipo desconocido suma a `stock` y `TiposDesconocidos` lo devuelve.
- [ ] `rfc = " xaxx010101000 "` produce `"XAXX010101000"`.
- [ ] `idColaborador = null` produce `"0"`.

**Servicio**

- [ ] Consulta `employees/active?page_size=100` con el cliente `ApiClientNames.Buk` y pagina con `page={page}&page_size=100`.
- [ ] Nunca hay más de 5 peticiones simultáneas a `vacations_available`.
- [ ] Un 404 en `vacations_available` deja al empleado con saldos `null`, y el proceso sigue.
- [ ] Cualquier otro error de Buk detiene el proceso, la excepción se propaga y `GuardarSaldos` no se llama.
- [ ] Con 0 empleados, `GuardarSaldos` no se llama.
- [ ] Sin repositorio registrado, el servicio funciona y devuelve los datos.

**Endpoint (contra Buk real)**

- [ ] La API arranca en Development sin errores de validación de DI, sin `ISaldoVacacionesRepository` registrado.
- [ ] `GET /api/colaborador/vacaciones/saldos` responde 200 con `success = true`.
- [ ] `total` es igual a `data.Length`. El 2026-12-02 eran 324 y el número cambia con altas y bajas.
- [ ] Los `id` de `data` son únicos.
- [ ] Ningún `full_name`, `rfc` ni `idColaborador` es `null`.
- [ ] Para los empleados que siguen activos, `id`, `full_name`, `rfc`, `idColaborador` y los `stock` coinciden con `vacaciones_disponibles.xlsx` del 2026-12-02. La excepción son los saldos que Buk haya movido desde entonces.
- [ ] Con un token inválido en `BukApiSettings__Token`, el endpoint responde 500 con `success = false`.

**Higiene**

- [ ] `ResponseVacacionesDisponibles.cs` no declara `full_name`, `civil_status`, `current_job` ni otros datos del empleado.
- [ ] Ningún archivo de prueba contiene datos reales de Buk (nombres, RFC, ids).
- [ ] No se crea `SaldoVacacionesRepository`, ni SQL, ni tabla.
- [ ] `ColaboradorDTO`, `ColaboradorResponse`, `ResponseListColaborador` y `FakeBukHttpMessageHandler` no se modifican.

## Decisiones

- **Sí:** el resultado se pensó para guardarse en SQL Server, como pidió el usuario. **No:** generar el Excel desde la API. El Excel del 2026-12-02 queda solo como referencia para verificar.
- **Sí:** esta spec define `ISaldoVacacionesRepository` y su contrato. La tabla, el SQL y la clase `SaldoVacacionesRepository` van en una spec aparte, la convención por defecto del proyecto. **No:** implementar el guardado aquí, salvo que el usuario lo pida.
- **Sí:** `stock` es la suma de todos los tipos, y además hay una columna por tipo conocido (`_c1`, `vacaciones_litoprocess`, `legales`). El usuario eligió esta opción. **No:** solo la suma, que esconde los saldos negativos de `vacaciones_litoprocess`. **No:** solo `_c1`, que ignora los días `legales`.
- **Sí:** columnas fijas para los 3 tipos que hoy existen. Un tipo nuevo suma a `stock` y queda en el log como desconocido. **No:** columnas dinámicas, que no caben en una tabla fija de SQL Server.
- **Sí:** `stock` es `null` si el empleado no trae tipos de vacación (19 hoy). **No:** `0`, porque "sin tipo asignado" no es lo mismo que "saldo cero".
- **Sí:** `decimal?` para los saldos. **No:** `double`, por los errores de redondeo al sumar.
- **Sí:** un servicio nuevo, `SaldoVacacionesService`. **No:** agregar otro método a `ColaboradorService`, que ya tiene 7 dependencias y obligaría a armarlas todas en las pruebas.
- **Sí:** el endpoint vive en `ColaboradorController` (`api/colaborador/vacaciones/saldos`), junto al `GET vacaciones` actual. **No:** un controller nuevo.
- **Sí:** se reutiliza `ResponseListColaborador` / `ColaboradorResponse` para `employees/active`. **No:** un modelo nuevo para los mismos datos.
- **Sí:** `employees/active`, como pidió el usuario. **No:** `employees` (todos), que incluye bajas.
- **Sí:** no se filtra por `status`. El endpoint `active` ya decide quién está activo, incluida la alta con `status = "inactivo"` que empieza hoy.
- **Sí:** máximo 5 peticiones simultáneas a `vacations_available`. Con 5 en paralelo, las 324 consultas del 2026-12-02 terminaron sin ningún 429. **No:** las 324 a la vez con `Task.WhenAll`, como hace `ObtenerPaginadoAsync` con las páginas. **No:** una por una, que es lento.
- **Sí:** un 404 en `vacations_available` se toma como "sin saldos" y el proceso sigue. Puede pasar si alguien se da de baja entre las dos llamadas. **No:** detener todo por un solo empleado.
- **Sí:** cualquier otro error detiene todo y no se guarda nada. **No:** guardar una foto incompleta, porque el contrato del repositorio reemplaza la tabla completa y borraría a los empleados que fallaron.
- **Sí:** el repositorio es un parámetro opcional del servicio, para que el endpoint funcione antes de que exista la tabla. La spec de persistencia solo tendrá que registrarlo en DI.
- **Sí:** contrato de **foto completa** (reemplazar la tabla en una transacción). Un saldo es un dato del momento, y los empleados que dejaron de estar activos no deben quedar con saldos viejos. **No:** upsert sin borrado.
- **Sí:** `idColaborador` `null` → `"0"`, la misma regla que `ColaboradorExtensions`. Hoy no pasa.
- **Sí:** reutilizar `ApiClientNames.Buk`, `RestClientService` y `EventLogger`, sin `HttpClient` ni configuración nuevos.

## Riesgos

| Riesgo | Mitigación |
| ------ | ---------- |
| Son 1 + N peticiones a Buk (328 el 2026-12-02), así que el endpoint tarda varios segundos | Se acepta. Es una consulta de lote, no de pantalla. Si molesta, se programa en otra spec. |
| Buk responde 429 por exceso de peticiones | El límite de 5 simultáneas no produjo 429 el 2026-12-02. Si aparece, el proceso falla con 500 sin guardar nada, y se agregan reintentos en otra spec. |
| Aparece un tipo de vacación nuevo | Suma a `stock` y queda un `Warning` en el log con su nombre. Agregarle columna es otra spec. |
| `BukApiSettings__Url_API` no termina en `/`, así que la ruta relativa resuelve a `/api/v1/employees/…` sin `/mexico` | Se verificó el 2026-12-02 que los dos endpoints responden 200 con los mismos datos sin `/mexico`. No se corrige aquí. |
| Un `id` de Buk mayor que `int.MaxValue` al guardar en `id_buk int` | Hoy el máximo es 5652. La spec de persistencia decide si usa `checked` o `bigint`. |
| Un saldo con más de 2 decimales | Hoy el máximo es 2. La spec de persistencia decide la escala de la columna; con `decimal(9,2)`, SQL Server redondea. |
| La respuesta de `vacations_available` repite datos personales del empleado | No se deserializan. Las pruebas usan JSON sintético. |
| `vacaciones_disponibles.xlsx` tiene datos personales y está en la raíz del repo sin commitear | No se versiona. Se mueve fuera del repo o se agrega a `.gitignore` antes de cualquier commit. |

## Lo que **no** está en esta spec

- La tabla de SQL Server, `SaldoVacacionesRepository`, su SQL y su registro en DI.
- El Excel desde la API.
- El historial de saldos.
- La programación automática.
- Filtros por `status`, empresa o área.
- Reintentos ante 429.

Cada uno de esos puntos, si llega a hacerse, irá en su propia spec.

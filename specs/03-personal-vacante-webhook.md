# SPEC 03 — Guardar la vacante del colaborador en `PersonalVacante` al procesar el webhook

> **Estado:** Implementado
> **Depende de:** SPEC 02 (reutiliza `IVacanteRepository` / `VacanteRepository` y su patrón de upsert)
> **Fecha:** 2026-11-30
> **Objetivo:** Que, cuando el webhook (`employee_update` o `job_movement`) actualice o dé de alta a un colaborador, se haga un upsert por `id_colaborador` en `Buk.dbo.PersonalVacante` con la vacante de `#Solicitud`, su clave `personal` de Intelisis y su id de Buk.

## Por qué existe esta spec

Los commits `7667ee0` y `93814c9` agregaron el atributo personalizado `#Solicitud` de Buk a `ResponseColaborador` (`DataCustomAttributes.Solicitud`) y lo mapean a `ColaboradorDTO.Id_Vacante`. Hoy ese valor no se guarda en ningún lado. Esta spec lo guarda en la tabla que relaciona al personal con la vacante (proceso de selección, SPEC 02) por la que entró.

El esquema de la tabla destino se leyó de `INFORMATION_SCHEMA` y `sys.indexes` el 2026-11-30, en la BD del `.env`:

**`Buk.dbo.PersonalVacante`** (0 filas)

| Columna          | Tipo         | Nulos | Llave  |
| ---------------- | ------------ | ----- | ------ |
| `id_vacante`     | `int`        | No    | PK (1) |
| `personal`       | `varchar(5)` | No    | PK (2) |
| `id_colaborador` | `int`        | No    | PK (3) |

- La PK es `PK_PersonalVacante`, `CLUSTERED` y compuesta por las tres columnas, en ese orden.
- No hay columnas `IDENTITY`, ni FKs (en particular, ninguna hacia `Buk.dbo.Vacante`), ni triggers, ni otros índices.
- La clave `personal` más larga que hay hoy en `dbo.Personal` mide 4 caracteres.

Cómo llega hoy el webhook a los dos caminos que toca esta spec (`Services/ColaboradorService.cs`):

- `handleEventWebhook` → `employee_update` / `job_movement` → si `_reingreso.ProcesarAsync` no hizo un reingreso → `ProcesarActualizacionAsync`.
- `ProcesarActualizacionAsync`:
  - **Actualización:** `ObtenerPorUsuario(idBuk)` devuelve el colaborador → `Actualizar` en `dbo.Personal` → `EjecutarAccionesAsync`.
  - **Alta:** `ObtenerPorUsuario(idBuk)` devuelve `null` → `ProcesarJobHireAsync` (inserta en `dbo.Personal` con una clave nueva y luego hace `PATCH` a Buk).
- El evento `job_hire` está en `EventosValidos`, pero el `switch` no lo procesa. Esta spec no lo cambia.

## Alcance

**Incluye:**

- El método `GuardarPersonalVacante` en `IVacanteRepository` y en `VacanteRepository`, con un upsert por `id_colaborador` en `Buk.dbo.PersonalVacante`.
- La extensión `ObtenerIdVacante` en `mappers/ColaboradorExtensions.cs`, que convierte `ColaboradorDTO.Id_Vacante` a `int?`.
- Un parámetro opcional `IVacanteRepository? vacanteRepository = null` al final del constructor de `ColaboradorService`.
- El método privado `GuardarVacanteAsync` en `ColaboradorService`, que se llama en el camino de **actualización** y en el de **alta** de `ProcesarActualizacionAsync`.
- Las pruebas `tests/apiBukLitoprocess.Tests/PersonalVacanteTests.cs` con JSON sintético.
- La verificación contra la BD del `.env`, llamando el webhook dos veces y consultando la tabla.

**Fuera de alcance (para specs futuras):**

- El camino de **reingreso** (`ReingresoColaborador`) y el de **baja** (`job_termination`).
- Procesar el evento `job_hire`, que hoy se acepta pero no hace nada.
- Validar que `id_vacante` exista en `Buk.dbo.Vacante`.
- Borrar la fila de un colaborador cuando `#Solicitud` venga vacío o se elimine en Buk.
- Guardar un historial de vacantes por colaborador.
- Cambios de esquema en `Buk.dbo.PersonalVacante`, como índices o columnas nuevas.
- Cargar de forma masiva la tabla para colaboradores que ya existen, por ejemplo desde `GET /api/colaborador/sync`.
- Agregar la vacante al `detalle` de la bitácora de éxito.
- Cambios a `ResponseColaborador`, a `ColaboradorDTO` o al mapeo de `Id_Vacante`.

## Modelo de datos

No se agregan DTOs ni modelos. Se usan `ColaboradorDTO.Id_Vacante` (`string`, ya existe), `Colaborador.Personal` y el id de Buk del webhook.

### Mapeo a la tabla

| Columna          | Actualización                                 | Alta                                                        |
| ---------------- | --------------------------------------------- | ----------------------------------------------------------- |
| `id_vacante`     | `colaborador.ObtenerIdVacante()`              | `colaborador.ObtenerIdVacante()`                            |
| `personal`       | `colaboradorDB.Personal` (la de Intelisis)    | `colaborador.IdColaborador` (la asignó `RegistrarSiNoExisteAsync`) |
| `id_colaborador` | `checked((int)idEmployeeBuk)`                 | `checked((int)idEmployeeBuk)`                               |

### Conversión de la vacante — `mappers/ColaboradorExtensions.cs`

```csharp
public static int? ObtenerIdVacante(this ColaboradorDTO colaborador);
```

- Se aplica `Trim()` y luego `int.TryParse` con `NumberStyles.None` y `CultureInfo.InvariantCulture`.
- Devuelve el número si la conversión funciona y el valor es mayor que 0. En cualquier otro caso devuelve `null`.

| `Id_Vacante` | Resultado |
| ------------ | --------- |
| `"298"`      | `298`     |
| `" 298 "`    | `298`     |
| `""`         | `null`    |
| `"   "`      | `null`    |
| `"0"`        | `null`    |
| `"-5"`       | `null`    |
| `"12.5"`     | `null`    |
| `"ABC"`      | `null`    |
| `"99999999999"` (desborda `int`) | `null` |

### Interfaz — `repository/interfaces/IVacanteRepository.cs`

Se agrega, sin cambiar `GuardarVacantes`:

```csharp
/// Upsert por id_colaborador en Buk.dbo.PersonalVacante: si el colaborador ya tiene fila,
/// actualiza id_vacante y personal; si no, inserta. Siempre deja una sola fila por colaborador.
Task GuardarPersonalVacante(int idVacante, string personal, int idColaborador);
```

### Implementación — `repository/implementation/VacanteRepository.cs`

- Abre una conexión y una transacción, igual que `GuardarVacantes`.
- Ejecuta el SQL con `ExecuteScalarAsync`, que devuelve cuántas filas actualizó el `UPDATE`.
- Hace `Commit` y deja un `LogInformation`: `"PersonalVacante: {Accion} id_colaborador {IdColaborador}, personal {Personal}, vacante {IdVacante}"`. `{Accion}` vale `"insertada"` si el `UPDATE` devolvió 0 y `"actualizada"` en otro caso.
- Ante cualquier excepción llama a `RevertirTransaccion(tx)`, que ya existe, y relanza con `throw;`.

| Parámetro        | `SqlDbType`  | Valor           | Columna          |
| ---------------- | ------------ | --------------- | ---------------- |
| `@IdVacante`     | `Int`        | `idVacante`     | `id_vacante`     |
| `@Personal`      | `VarChar`, 5 | `personal`      | `personal`       |
| `@IdColaborador` | `Int`        | `idColaborador` | `id_colaborador` |

```sql
DECLARE @actualizadas int;

UPDATE Buk.dbo.PersonalVacante WITH (UPDLOCK, SERIALIZABLE)
SET id_vacante = @IdVacante,
    personal = @Personal
WHERE id_colaborador = @IdColaborador;

SET @actualizadas = @@ROWCOUNT;

IF @actualizadas = 0
    INSERT INTO Buk.dbo.PersonalVacante (id_vacante, personal, id_colaborador)
    VALUES (@IdVacante, @Personal, @IdColaborador);

SELECT @actualizadas;
```

Contrato de `GuardarPersonalVacante`:

- Si el colaborador no tiene fila, se inserta.
- Si ya tiene fila, se actualizan `id_vacante` y `personal`, aunque los valores no hayan cambiado.
- La transacción es necesaria para que `UPDLOCK, SERIALIZABLE` mantenga el bloqueo entre el `UPDATE` y el `INSERT`.

### Servicio — `Services/ColaboradorService.cs`

Constructor:

```csharp
public ColaboradorService(RestClientService restClient,
                          IColaboradorRepository colaboradorRepository,
                          IAusenciaRepository ausenciaRepository,
                          IHistorialRepository historialRepository,
                          IEnumerable<IAccionCambioColaborador>? accionesCambio = null,
                          IReingresoColaborador? reingreso = null,
                          IVacanteRepository? vacanteRepository = null)
```

- Se guarda en `_vacanteRepository` (puede ser `null`). Las pruebas existentes no cambian.
- En la API lo resuelve la DI, porque `IVacanteRepository` ya está registrado en `Program.cs` (SPEC 02).

Método privado nuevo:

```csharp
private async Task GuardarVacanteAsync(long idEmployeeBuk, string eventType, ColaboradorDTO colaborador, string personal)
```

1. Si `_vacanteRepository` es `null`, termina.
2. `int? idVacante = colaborador.ObtenerIdVacante()`.
3. Si es `null`:
   - Si `Id_Vacante` no está vacío ni es solo espacios, se registra `EventLogger.Info("personal_vacante_omitida", new { idEmployeeBuk, valor = colaborador.Id_Vacante })`.
   - Termina sin tocar la tabla.
4. Dentro de un `try`, llama a `_vacanteRepository.GuardarPersonalVacante(idVacante.Value, personal, checked((int)idEmployeeBuk))`.
5. En el `catch (Exception ex)`, registra `RegistrarBitacoraAsync(BitacoraDTO.Error(idEmployeeBuk, eventType, $"Error al guardar PersonalVacante: {ex.GetBaseException().Message}"))`. No relanza la excepción.

Cambios en `ProcesarActualizacionAsync`:

- **Alta:** después de `await ProcesarJobHireAsync(idEmployeeBuk, colaborador);` y antes del `return null;`, se llama `await GuardarVacanteAsync(idEmployeeBuk, eventType, colaborador, colaborador.IdColaborador);`.
- **Actualización:** después de `await EjecutarAccionesAsync(...)`, se llama `await GuardarVacanteAsync(idEmployeeBuk, eventType, colaborador, colaboradorDB.Personal);`.

Resultado del webhook:

- Si el guardado de `PersonalVacante` falla, la actualización o el alta en `dbo.Personal` se conservan, queda una fila `Error` en la bitácora, después queda la fila `OK` habitual y el webhook responde 200.
- Si `ProcesarJobHireAsync` lanza una excepción (por ejemplo, falla el `PATCH` a Buk), no se llega a guardar la vacante y el webhook responde 500 como hoy. El siguiente `employee_update` entra por el camino de actualización y la guarda.

## Plan de implementación

1. **Conversión de la vacante y sus pruebas.**
   - Agregar `ObtenerIdVacante` en `mappers/ColaboradorExtensions.cs`.
   - Crear `tests/apiBukLitoprocess.Tests/PersonalVacanteTests.cs` con un caso por cada fila de la tabla de conversión.
   - Ejecutar `dotnet test`: debe pasar.
2. **Interfaz del repositorio.** Agregar `GuardarPersonalVacante` a `IVacanteRepository` y, por ahora, implementarlo en `VacanteRepository` con un `throw new NotImplementedException()`. Ejecutar `dotnet build`: debe compilar.
3. **Servicio y sus pruebas.**
   - Agregar el parámetro `vacanteRepository` al constructor, el método `GuardarVacanteAsync` y las dos llamadas en `ProcesarActualizacionAsync`.
   - En `PersonalVacanteTests.cs`, agregar casos que llamen a `handleEventWebhook` con `FakeBukHttpMessageHandler`, `Mock<IColaboradorRepository>` y `Mock<IVacanteRepository>`, armados como en `ColaboradorComparadorTests`:
     - **Actualización** (`employee_update`, `ObtenerPorUsuario` devuelve `Personal = "1001"`, `#Solicitud = "298"`, id de Buk `12345`): `GuardarPersonalVacante(298, "1001", 12345)` se llama 1 vez.
     - **Alta** (`ObtenerPorUsuario` devuelve `null`, `ObtenerSiguienteClavePersonal` devuelve `1500`): `GuardarPersonalVacante(298, "1500", 12345)` se llama 1 vez.
     - **`job_movement`** con actualización: también llama a `GuardarPersonalVacante`.
     - **`#Solicitud` vacío o ausente:** `GuardarPersonalVacante` no se llama y el webhook responde 200.
     - **`#Solicitud = "ABC"`:** `GuardarPersonalVacante` no se llama y el webhook responde 200.
     - **El repositorio lanza una excepción:** el webhook responde 200 sin error, `Actualizar` de `dbo.Personal` sí se llamó y `InsertarBitacora` recibe una bitácora con `Estado = "ERROR"` cuyo detalle empieza con `"Error al guardar PersonalVacante"`.
     - **Reingreso** (`ObtenerPorRFC` devuelve un personal de baja y el colaborador está activo): `GuardarPersonalVacante` no se llama.
     - **`job_termination`:** `GuardarPersonalVacante` no se llama.
     - **Sin `IVacanteRepository`** (constructor sin el parámetro): el camino de actualización termina con 200.
   - Ejecutar `dotnet test`: deben pasar todas las pruebas, incluidas las que ya existían.
4. **Repositorio.** Reemplazar el `NotImplementedException` por el SQL, los parámetros, la transacción y el log descritos arriba. Ejecutar `dotnet build`.
5. **Verificación contra la BD del `.env`.**
   - Ejecutar `dotnet run`.
   - Elegir un colaborador de Buk que ya exista en Intelisis (`dbo.Personal.usuario` = id de Buk) y cuyo `#Solicitud` sea numérico. Si no se puede encontrar uno, pedirle el id al usuario.
   - Enviar `POST /api/colaborador/webhook` con `employee_update` para ese id **dos veces**.
   - Consultar `Buk.dbo.PersonalVacante` y `Buk.dbo.BitacoraPersonal` en modo de solo lectura para comprobar los criterios de la BD.
   - No se prueba el camino de alta contra la BD, porque crearía un personal real en Intelisis. Ese camino lo cubren las pruebas del paso 3.

## Criterios de aceptación

**Conversión y servicio**

- [ ] `dotnet build` compila sin errores y `dotnet test` pasa, incluidas las pruebas que ya existían y que no se modificaron.
- [ ] `ObtenerIdVacante` devuelve exactamente lo indicado en cada fila de la tabla de conversión.
- [ ] En la actualización, `GuardarPersonalVacante` recibe `colaboradorDB.Personal`, no `colaborador.IdColaborador`.
- [ ] En el alta, `GuardarPersonalVacante` recibe la clave nueva que devolvió `ObtenerSiguienteClavePersonal`.
- [ ] `id_colaborador` es el `EmployeeId` del webhook.
- [ ] Con `#Solicitud` vacío, ausente o no numérico, `GuardarPersonalVacante` no se llama y el webhook responde 200.
- [ ] Con `#Solicitud = "ABC"` queda un evento `personal_vacante_omitida` en el log. Con `#Solicitud` vacío no queda.
- [ ] Si `GuardarPersonalVacante` lanza una excepción, el webhook responde 200, `dbo.Personal` se actualizó y la bitácora tiene una fila `ERROR` con `"Error al guardar PersonalVacante: ..."`.
- [ ] Ni el reingreso ni `job_termination` llaman a `GuardarPersonalVacante`.
- [ ] Ninguna prueba que ya existía cambia su construcción de `ColaboradorService`.

**API y base de datos (BD del `.env`)**

- [ ] La API arranca en Development sin errores de validación de DI.
- [ ] Después del primer webhook, `Buk.dbo.PersonalVacante` tiene 1 fila para ese `id_colaborador`, con el `id_vacante` igual a `#Solicitud` y `personal` igual a `dbo.Personal.personal` de ese colaborador. El log dice `PersonalVacante: insertada ...`.
- [ ] Después del segundo webhook sigue habiendo 1 sola fila para ese `id_colaborador` y el log dice `PersonalVacante: actualizada ...`.
- [ ] `SELECT COUNT(*), COUNT(DISTINCT id_colaborador) FROM Buk.dbo.PersonalVacante` devuelve dos números iguales.
- [ ] En `Buk.dbo.BitacoraPersonal`, las dos llamadas quedaron con estado `OK` y sin filas `ERROR` de `PersonalVacante`.

**Higiene**

- [ ] `PersonalVacanteTests.cs` no contiene datos reales de Buk ni de Intelisis.
- [ ] No se modifican `ResponseColaborador.cs`, `ColaboradorDTO.cs`, `ReingresoColaborador.cs` ni `Program.cs`.
- [ ] `GuardarVacantes` y su SQL no cambian.

## Decisiones

- **Sí:** se guarda en los caminos de actualización y de alta de `ProcesarActualizacionAsync`, como decidió el usuario. **No:** en el reingreso ni en la baja.
- **Sí:** una sola vacante por colaborador, identificada por `id_colaborador` (id de Buk). Si ya existe, se hace `UPDATE` de `id_vacante` y `personal`, y si no, `INSERT`. **No:** historial de vacantes. **No:** identificar la fila por `personal`.
- **Sí:** `UPDATE` y, si no actualizó nada, `INSERT`, con `UPDLOCK, SERIALIZABLE` dentro de una transacción, igual que en la SPEC 02. **No:** `MERGE`. **No:** `DELETE` + `INSERT`.
- **Sí:** con `#Solicitud` vacío o no numérico se omite sin tocar la tabla y, si no es numérico, queda registrado en el log. **No:** borrar la fila existente. **No:** registrarlo como error en la bitácora.
- **Sí:** si falla el guardado, se registra un error en la bitácora y el webhook continúa con 200, igual que `EjecutarAccionesAsync`. **No:** fallar el webhook con 500, porque `dbo.Personal` ya quedó actualizado y no hay una transacción compartida.
- **Sí:** el método vive en `IVacanteRepository` / `VacanteRepository`, como decidió el usuario. **No:** un repositorio nuevo. **No:** `IColaboradorRepository`.
- **Sí:** en la actualización, `personal` sale de `colaboradorDB.Personal`, que es la clave real en Intelisis. **No:** `colaborador.IdColaborador`, que viene de un atributo de Buk y puede estar vacío o desfasado.
- **Sí:** no se valida que la vacante exista en `Buk.dbo.Vacante`, como decidió el usuario. Una vacante que aún no se sincroniza no bloquea el registro.
- **Sí:** `vacanteRepository` es un parámetro opcional al final del constructor, siguiendo el patrón de `accionesCambio` y `reingreso`. Así no se tocan las pruebas existentes y la DI lo resuelve porque ya está registrado. **No:** un parámetro obligatorio, que obligaría a cambiar tres archivos de pruebas.
- **Sí:** la conversión vive en `ObtenerIdVacante` dentro de `ColaboradorExtensions`, para probarla sin el servicio. **No:** cambiar `ColaboradorDTO.Id_Vacante` a `int?`, porque esta spec no toca el DTO.
- **Sí:** solo se aceptan enteros positivos sin signo ni decimales (`NumberStyles.None`). Un valor que desborda `int` se trata como no numérico.
- **Sí:** el id de Buk se convierte a `int` con `checked`. Si desborda, la `OverflowException` cae en el `catch` de `GuardarVacanteAsync` y queda en la bitácora.
- **Sí:** se verifica contra la BD del `.env` con el camino de actualización. El usuario autorizó escribir en ella. **No:** probar el alta contra la BD, porque crearía un personal real.
- **Sí:** la persistencia va en esta misma spec, porque guardar en la tabla es justamente lo que pidió el usuario.

## Riesgos

| Riesgo | Mitigación |
| ------ | ---------- |
| Si `IVacanteRepository` dejara de estar registrado en DI, el parámetro opcional quedaría en `null` y la vacante dejaría de guardarse sin avisar | Hoy está registrado (SPEC 02). La verificación contra la BD lo detecta. |
| La PK empieza por `id_vacante` y no hay índice por `id_colaborador`, así que el `UPDATE ... WHERE id_colaborador` recorre la tabla y `SERIALIZABLE` bloquea un rango amplio | Se acepta. La tabla tiene una fila por colaborador y los webhooks llegan de uno en uno. Un índice por `id_colaborador` iría en otra spec. |
| Una fila agregada a mano con el mismo `id_colaborador` y otro `id_vacante` haría que el `UPDATE` intente dejar dos filas iguales, y la PK lo rechazaría | La tabla hoy está vacía y solo la escribe esta API. Si ocurre, queda como `ERROR` en la bitácora y el webhook sigue con 200. |
| Una clave `personal` de más de 5 caracteres se recortaría en silencio por el tamaño del parámetro | La más larga hoy mide 4. Si crece, se ajusta la columna en otra spec. |
| `#Solicitud` cambia de formato en Buk (por ejemplo, `"VAC-298"`) | Se omite y queda en el log como `personal_vacante_omitida`. No se guarda un valor incorrecto. |
| Si `#Solicitud` se borra en Buk, la fila anterior se queda en la tabla | Se acepta, por decisión del usuario. El borrado iría en otra spec. |
| El alta falla en el `PATCH` a Buk después de insertar en `dbo.Personal` | La vacante no se guarda en ese webhook, pero el siguiente `employee_update` entra por el camino de actualización y la guarda. |
| La verificación escribe filas reales en `Buk.dbo.PersonalVacante` | El usuario lo autorizó. Es el mismo dato que guardará el webhook en uso normal. |

## Lo que **no** está en esta spec

- El reingreso, la baja y el evento `job_hire`.
- Validar la vacante contra `Buk.dbo.Vacante`.
- Borrar filas o guardar historial de vacantes.
- Cambios de esquema en `Buk.dbo.PersonalVacante`.
- La carga masiva para colaboradores que ya existen.
- Agregar la vacante a la bitácora de éxito.
- Cambios a `ResponseColaborador`, `ColaboradorDTO` o `Program.cs`.

Cada uno de esos puntos, si llega a hacerse, irá en su propia spec.

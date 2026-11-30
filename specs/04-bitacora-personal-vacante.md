# SPEC 04 — Registrar en `BitacoraPersonal` el resultado de guardar `PersonalVacante`

> **Estado:** Implementado
> **Depende de:** SPEC 03 (modifica `GuardarVacanteAsync` y `GuardarPersonalVacante`)
> **Fecha:** 2026-11-30
> **Objetivo:** Que cada vez que el webhook pase por `GuardarVacanteAsync` quede una fila propia en `Buk.dbo.BitacoraPersonal`, con el resultado de `PersonalVacante`: insertada, actualizada, omitida o con error.

## Por qué existe esta spec

En la SPEC 03, el guardado en `Buk.dbo.PersonalVacante` solo deja rastro en la bitácora cuando falla (`ERROR`, `"Error al guardar PersonalVacante: ..."`). Cuando funciona, solo queda el `LogInformation` de `VacanteRepository`. Cuando `#Solicitud` no es numérico, solo queda el `EventLogger` `personal_vacante_omitida`. Cuando viene vacío, no queda nada. Esta spec hace que todos esos casos queden en `Buk.dbo.BitacoraPersonal`, que es donde se consulta lo que hizo cada webhook.

La SPEC 03 dejó fuera de alcance agregar la vacante al detalle de la bitácora de éxito. Esta spec no lo hace así. Agrega una fila **propia**, separada de la fila `OK` del webhook.

El esquema de la tabla se leyó de `INFORMATION_SCHEMA` y `sys.indexes` el 2026-11-30, en la BD del `.env`, en modo de solo lectura:

**`Buk.dbo.BitacoraPersonal`** (1579 filas)

| Columna              | Tipo          | Nulos | Default     | Llave |
| -------------------- | ------------- | ----- | ----------- | ----- |
| `id`                 | `varchar(36)` | No    | `newid()`   | PK    |
| `id_colaborador_buk` | `int`         | Sí    |             |       |
| `evento`             | `varchar(50)` | Sí    |             |       |
| `estado`             | `varchar(50)` | Sí    |             |       |
| `detalle`            | `text`        | Sí    |             |       |
| `fecha_registro`     | `datetime`    | Sí    | `getdate()` |       |

- La PK es `PK_BitacoraPersonal`, `CLUSTERED`.
- La escribe `ColaboradorRepository.InsertarBitacora` a través de `ColaboradorService.RegistrarBitacoraAsync`, que no relanza las excepciones. Ninguna de las dos cambia.
- Ese día, `Buk.dbo.PersonalVacante` tenía 1 fila: la de la verificación de la SPEC 03.

## Alcance

**Incluye:**

- El enum nuevo `DTOs/ResultadoPersonalVacante.cs` (`Insertada`, `Actualizada`).
- Cambiar el tipo de retorno de `IVacanteRepository.GuardarPersonalVacante` y de `VacanteRepository.GuardarPersonalVacante`, de `Task` a `Task<ResultadoPersonalVacante>`.
- Hacer que `ColaboradorService.GuardarVacanteAsync` registre en la bitácora los casos insertada, actualizada, `#Solicitud` no numérico y `#Solicitud` vacío o ausente.
- Quitar el `EventLogger.Info("personal_vacante_omitida", ...)` de `GuardarVacanteAsync`.
- Ajustar `tests/apiBukLitoprocess.Tests/PersonalVacanteTests.cs` al nuevo comportamiento y agregarle casos.
- La verificación contra la BD del `.env` con el mismo colaborador de la SPEC 03.

**Fuera de alcance (para specs futuras):**

- Cambiar el SQL de `GuardarPersonalVacante` o detectar el caso "sin cambios".
- Registrar en la bitácora el reingreso, la baja o el evento `job_hire` en relación con la vacante. Esos caminos siguen sin llamar a `GuardarVacanteAsync`.
- Agregar la vacante al `detalle` de la fila `OK` del webhook.
- Cambios de esquema en `Buk.dbo.BitacoraPersonal` o en `Buk.dbo.PersonalVacante`.
- Cambios a `BitacoraDTO`, `BitacoraEstado`, `InsertarBitacora` o `RegistrarBitacoraAsync`.
- Quitar o cambiar el `LogInformation` de `VacanteRepository.GuardarPersonalVacante`.
- Cualquier cambio a `GuardarVacantes` (sincronización de vacantes, SPEC 02).
- Editar el archivo `specs/03-personal-vacante-webhook.md`.

## Modelo de datos

### Enum — `DTOs/ResultadoPersonalVacante.cs`

```csharp
namespace apiBukLitoprocess.DTOs;

public enum ResultadoPersonalVacante
{
    Insertada,
    Actualizada
}
```

### Interfaz — `repository/interfaces/IVacanteRepository.cs`

```csharp
/// Upsert por id_colaborador en Buk.dbo.PersonalVacante: si el colaborador ya tiene fila,
/// actualiza id_vacante y personal; si no, inserta. Siempre deja una sola fila por colaborador.
/// Devuelve si la fila se insertó o se actualizó.
Task<ResultadoPersonalVacante> GuardarPersonalVacante(int idVacante, string personal, int idColaborador);
```

### Implementación — `repository/implementation/VacanteRepository.cs`

- El SQL, los parámetros, la transacción, el `LogInformation` y el manejo de errores no cambian.
- Después del `Commit` y del `LogInformation`, devuelve `ResultadoPersonalVacante.Insertada` si el `UPDATE` devolvió 0, y `ResultadoPersonalVacante.Actualizada` en otro caso.

### Filas en la bitácora — `Services/ColaboradorService.cs`

Todas las filas usan `id_colaborador_buk = idEmployeeBuk` y `evento = eventType`, que es el evento del webhook (`employee_update` o `job_movement`). Se escriben con `RegistrarBitacoraAsync` y las factorías que ya existen en `BitacoraDTO`.

| Caso | Factoría | `estado` | `detalle` |
| ---- | -------- | -------- | --------- |
| `GuardarPersonalVacante` devolvió `Insertada` | `BitacoraDTO.Exito` | `OK` | `PersonalVacante insertada: vacante {idVacante}, personal {personal}` |
| `GuardarPersonalVacante` devolvió `Actualizada` | `BitacoraDTO.Exito` | `OK` | `PersonalVacante actualizada: vacante {idVacante}, personal {personal}` |
| `ObtenerIdVacante()` devolvió `null` y `Id_Vacante` no está vacío ni es solo espacios | `BitacoraDTO.Omitido` | `OMITIDO` | `PersonalVacante omitida: #Solicitud no numérico ({colaborador.Id_Vacante})` |
| `Id_Vacante` es `null`, vacío o solo espacios | `BitacoraDTO.Omitido` | `OMITIDO` | `PersonalVacante omitida: sin #Solicitud` |
| `GuardarPersonalVacante` lanzó una excepción (ya existe) | `BitacoraDTO.Error` | `ERROR` | `Error al guardar PersonalVacante: {ex.GetBaseException().Message}` |

Ejemplos con datos sintéticos:

```text
OK       PersonalVacante insertada: vacante 298, personal 1001
OK       PersonalVacante actualizada: vacante 298, personal 1001
OMITIDO  PersonalVacante omitida: #Solicitud no numérico (ABC)
OMITIDO  PersonalVacante omitida: sin #Solicitud
ERROR    Error al guardar PersonalVacante: <mensaje>
```

### Flujo nuevo de `GuardarVacanteAsync`

La firma no cambia: `private async Task GuardarVacanteAsync(long idEmployeeBuk, string eventType, ColaboradorDTO colaborador, string personal)`.

1. Si `_vacanteRepository` es `null`, termina **sin** escribir en la bitácora.
2. `int? idVacante = colaborador.ObtenerIdVacante()`.
3. Si es `null`:
   - Si `Id_Vacante` está vacío o es solo espacios, registra la fila `OMITIDO` `"... sin #Solicitud"`.
   - Si no, registra la fila `OMITIDO` `"... #Solicitud no numérico (...)"`.
   - Termina sin tocar `PersonalVacante`. Ya **no** llama a `EventLogger`.
4. Dentro del `try`, guarda el resultado de `GuardarPersonalVacante(idVacante.Value, personal, checked((int)idEmployeeBuk))` y registra la fila `OK` que le corresponde.
5. El `catch (Exception ex)` no cambia.

El registro de la fila `OK` del paso 4 va **dentro** del `try`, después del guardado. `RegistrarBitacoraAsync` no relanza las excepciones, así que una falla al escribir esa fila no hace que se registre también un `ERROR` de `PersonalVacante`.

### Orden de las filas de un webhook

En el camino de actualización quedan, en este orden:

1. Las filas `ERROR` de `EjecutarAccionesAsync`, si las hay.
2. La fila de `PersonalVacante` (`OK`, `OMITIDO` o `ERROR`).
3. La fila `OK` del webhook que ya existe hoy, con `"Cambios: ..."` o con `null`.

En el camino de alta queda la fila de `PersonalVacante` y después la fila `OK` del webhook.

## Plan de implementación

1. **Enum y repositorio.**
   - Crear `DTOs/ResultadoPersonalVacante.cs`.
   - Cambiar el retorno a `Task<ResultadoPersonalVacante>` en `IVacanteRepository` y en `VacanteRepository`, y devolver el valor según el `UPDATE`.
   - `GuardarVacanteAsync` sigue haciendo `await` sin usar el resultado.
   - Ejecutar `dotnet build` y `dotnet test`: deben compilar y pasar sin cambiar ninguna prueba. Moq devuelve `default` para el enum.
2. **Filas `OK`.**
   - En `GuardarVacanteAsync`, registrar la fila `OK` de insertada o actualizada dentro del `try`.
   - En `PersonalVacanteTests.cs`, agregar:
     - **Actualizada:** `employee_update`, `ObtenerPorUsuario` devuelve `Personal = "2002"`, `#Solicitud = "298"`, y `GuardarPersonalVacante` devuelve `Actualizada`. `InsertarBitacora` recibe 1 vez una bitácora con `Estado = "OK"`, `Evento = "employee_update"`, `IdEmpleado = 12345` y `Detalle = "PersonalVacante actualizada: vacante 298, personal 2002"`.
     - **Insertada:** el mismo caso, pero `GuardarPersonalVacante` devuelve `Insertada`. `Detalle = "PersonalVacante insertada: vacante 298, personal 2002"`.
     - **`job_movement`:** la fila de la vacante lleva `Evento = "job_movement"`.
     - **Alta:** `ObtenerPorUsuario` devuelve `null`, `ObtenerSiguienteClavePersonal` devuelve `1500` y `GuardarPersonalVacante` devuelve `Insertada`. `Detalle = "PersonalVacante insertada: vacante 298, personal 1500"`.
     - **Ambas filas `OK`:** en la actualización, `InsertarBitacora` recibe exactamente 2 bitácoras `OK`: la de la vacante primero y la del webhook después. Se comprueba el orden con una lista que captura las llamadas (`Callback`).
   - Ejecutar `dotnet test`: debe pasar.
3. **Filas `OMITIDO` y salida de `EventLogger`.**
   - En `GuardarVacanteAsync`, registrar las dos filas `OMITIDO` y quitar la llamada a `EventLogger.Info("personal_vacante_omitida", ...)`.
   - En `PersonalVacanteTests.cs`:
     - Reemplazar `SolicitudVaciaOAusente_NoGuardaNiRegistraLog` por `SolicitudVaciaOAusente_NoGuardaYRegistraOmitido` (casos `null`, `""` y `"   "`). `GuardarPersonalVacante` no se llama, el webhook responde 200 e `InsertarBitacora` recibe 1 vez `Estado = "OMITIDO"` y `Detalle = "PersonalVacante omitida: sin #Solicitud"`.
     - Reemplazar `SolicitudNoNumerica_NoGuardaYRegistraLog` por `SolicitudNoNumerica_NoGuardaYRegistraOmitido`. Con `#Solicitud = "ABC"`, `GuardarPersonalVacante` no se llama, el webhook responde 200 e `InsertarBitacora` recibe 1 vez `Estado = "OMITIDO"` y `Detalle = "PersonalVacante omitida: #Solicitud no numérico (ABC)"`.
     - Quitar `ConConsolaCapturada`, la clase `ConsolaCollection` y el atributo `[Collection("Consola")]`, porque ya no los usa ninguna prueba.
     - Agregar a `RepositorioFalla_WebhookContinuaYRegistraErrorEnBitacora` que no se registró ninguna bitácora con `Detalle` que empiece con `"PersonalVacante "`.
     - Agregar a `SinVacanteRepository_ActualizacionTerminaCon200` que no se registró ninguna bitácora con `Detalle` que contenga `"PersonalVacante"`.
     - Agregar a `Reingreso_NoGuarda` y a `JobTermination_NoGuarda` la misma comprobación.
   - Ejecutar `dotnet test`: deben pasar todas las pruebas.
4. **Verificación contra la BD del `.env`.**
   - Leer en modo de solo lectura el `id_colaborador` de la única fila de `Buk.dbo.PersonalVacante`, que es el colaborador de la verificación de la SPEC 03.
   - Arrancar la API con el código nuevo usando `dotnet run`. Si el puerto 5003 está ocupado por otra instancia, pedirle al usuario que la detenga.
   - Enviar `POST /api/colaborador/webhook` con `employee_update` para ese id **dos veces**.
   - Consultar `Buk.dbo.BitacoraPersonal` y `Buk.dbo.PersonalVacante` en modo de solo lectura para comprobar los criterios de la BD.
   - No se prueban contra la BD los casos insertada, omitida ni de alta. Los cubren las pruebas de los pasos 2 y 3.

## Criterios de aceptación

**Repositorio, servicio y pruebas**

- [ ] `dotnet build` compila sin errores y `dotnet test` pasa.
- [ ] `IVacanteRepository.GuardarPersonalVacante` devuelve `Task<ResultadoPersonalVacante>`, y `VacanteRepository` devuelve `Insertada` cuando el `UPDATE` afectó 0 filas y `Actualizada` en otro caso.
- [ ] El SQL de `GuardarPersonalVacante` es idéntico al de la SPEC 03.
- [ ] Con `#Solicitud` numérico, la bitácora recibe 1 fila `OK` con `evento` igual al del webhook y el `detalle` exacto de la tabla, según el resultado.
- [ ] En el alta, el `detalle` lleva la clave nueva que devolvió `ObtenerSiguienteClavePersonal`.
- [ ] En la actualización, la fila de la vacante se registra antes que la fila `OK` del webhook.
- [ ] Con `#Solicitud` vacío, de solo espacios o ausente, la bitácora recibe 1 fila `OMITIDO` con `"PersonalVacante omitida: sin #Solicitud"`.
- [ ] Con `#Solicitud = "ABC"`, la bitácora recibe 1 fila `OMITIDO` con `"PersonalVacante omitida: #Solicitud no numérico (ABC)"`.
- [ ] El texto `personal_vacante_omitida` no aparece en ningún archivo `.cs` del proyecto ni de las pruebas.
- [ ] Si `GuardarPersonalVacante` lanza una excepción, solo queda la fila `ERROR` de la SPEC 03. No queda ninguna fila `"PersonalVacante insertada"` ni `"PersonalVacante actualizada"`.
- [ ] Sin `IVacanteRepository`, en el reingreso y en `job_termination` no queda ninguna fila con `"PersonalVacante"` en el `detalle`.
- [ ] `ColaboradorComparadorTests.cs`, `JobTerminationConceptoBajaTests.cs` y el resto de las pruebas que no son de `PersonalVacanteTests.cs` no cambian.

**API y base de datos (BD del `.env`)**

- [ ] La API arranca en Development sin errores de validación de DI.
- [ ] Después de los dos webhooks hay 2 filas nuevas en `Buk.dbo.BitacoraPersonal` para ese `id_colaborador_buk` con `evento = 'employee_update'`, `estado = 'OK'` y `detalle` que empieza con `PersonalVacante actualizada: vacante `. Su `vacante` y su `personal` coinciden con la fila de `Buk.dbo.PersonalVacante`.
- [ ] Cada una de esas filas tiene, con un `fecha_registro` igual o posterior, su fila `OK` del webhook.
- [ ] No hay filas nuevas `ERROR` ni `OMITIDO` con `PersonalVacante` en el `detalle` para ese colaborador.
- [ ] `Buk.dbo.PersonalVacante` sigue teniendo 1 sola fila para ese `id_colaborador`, y `SELECT COUNT(*), COUNT(DISTINCT id_colaborador) FROM Buk.dbo.PersonalVacante` devuelve dos números iguales.

**Higiene**

- [ ] `PersonalVacanteTests.cs` no contiene datos reales de Buk ni de Intelisis.
- [ ] No se modifican `BitacoraDTO.cs`, `ColaboradorRepository.cs`, `IColaboradorRepository.cs`, `ReingresoColaborador.cs` ni `Program.cs`.
- [ ] `GuardarVacantes` y su SQL no cambian.

## Decisiones

- **Sí:** una fila propia en la bitácora para la vacante, con `evento` igual al del webhook, como decidió el usuario. Sigue el patrón de las filas `ERROR` de `EjecutarAccionesAsync` y de la SPEC 03. **No:** un `evento` nuevo como `personal_vacante`, que mezclaría eventos internos con los de Buk. **No:** agregar el texto al `detalle` de la fila `OK` del webhook, que obligaría a cambiar lo que devuelve `ProcesarActualizacionAsync`.
- **Sí:** se registran los cuatro casos: insertada, actualizada, no numérico y vacío, como decidió el usuario. **Sí:** el caso vacío también, aunque agrega una fila en casi todos los webhooks de actualización.
- **Sí:** `OMITIDO` para los dos casos omitidos. **No:** `ERROR`, porque no es una falla. La SPEC 03 ya descartó registrar el caso no numérico como error.
- **Sí:** se registra `actualizada` aunque los valores no hayan cambiado, como decidió el usuario. **No:** cambiar el SQL para distinguir "sin cambios". **No:** omitir la fila cuando nada cambió.
- **Sí:** se quita `EventLogger.Info("personal_vacante_omitida", ...)`, como decidió el usuario. La bitácora lo reemplaza. Esto deja sin efecto el criterio y la mitigación de la SPEC 03 que hablaban de ese evento, sin editar el archivo de la SPEC 03.
- **Sí:** se conserva el `LogInformation` de `VacanteRepository`, porque el usuario no pidió quitarlo y no estorba.
- **Sí:** el prefijo `PersonalVacante` en el `detalle`, que ya usa el error de la SPEC 03, como eligió el usuario. Así se filtra con `LIKE '%PersonalVacante%'`.
- **Sí:** el enum `ResultadoPersonalVacante` en `DTOs/`, como eligió el usuario. **No:** `Task<bool>`, porque el significado de `true` no se ve en el llamador.
- **Sí:** el mismo texto `"#Solicitud no numérico (...)"` para `"0"`, negativos, decimales y valores que desbordan `int`, porque la SPEC 03 ya los trata a todos como no numéricos. El valor se escribe tal como viene en `Id_Vacante`. `BitacoraDTO` lo recorta a 500 caracteres.
- **Sí:** sin `IVacanteRepository` no se escribe nada, porque no se intentó guardar.
- **Sí:** la fila `OK` de la vacante se registra dentro del `try`. **No:** después del `try`, porque no cambia el resultado y deja más lejos el uso del valor devuelto.
- **Sí:** se modifican y se renombran las dos pruebas de `PersonalVacanteTests.cs` que comprobaban el `EventLogger`, y se quita la captura de consola. Son de la SPEC 03 y su comportamiento cambia a propósito. **No:** tocar los archivos de pruebas de otras specs.
- **Sí:** se verifica contra la BD con el mismo colaborador de la SPEC 03, como decidió el usuario. Solo se ve el caso `actualizada`, y no se crean filas nuevas en `PersonalVacante`. **No:** usar otro colaborador para ver `insertada` en la BD.

## Riesgos

| Riesgo | Mitigación |
| ------ | ---------- |
| El caso `sin #Solicitud` agrega una fila `OMITIDO` en casi todos los webhooks de actualización, y la bitácora crece más rápido | Se acepta, por decisión del usuario. Cada fila es pequeña. Si estorba, se puede dejar de registrar ese caso en otra spec. |
| Moq devuelve `default(ResultadoPersonalVacante)` (`Insertada`) cuando una prueba no configura el retorno, y una prueba podría pasar con el texto equivocado | Las pruebas del paso 2 configuran el retorno de forma explícita con `ReturnsAsync`. |
| Si falla la escritura de la fila `OK` de la vacante, no queda rastro en la bitácora | `RegistrarBitacoraAsync` lo deja en `EventLogger.Error`, como en cualquier otra fila. `PersonalVacante` sí quedó guardada. |
| Quitar `personal_vacante_omitida` deja sin rastro en el log de archivo los valores no numéricos | La fila `OMITIDO` en la bitácora tiene el mismo dato (`idEmployeeBuk` y el valor). |
| La verificación escribe filas reales en `Buk.dbo.BitacoraPersonal` y actualiza una fila de `PersonalVacante` con el mismo valor | El usuario autorizó escribir en esta BD en la SPEC 03. Son los mismos datos que produce el webhook en uso normal. |
| El puerto 5003 está ocupado por otra instancia de la API al verificar | Se le pide al usuario que la detenga antes de arrancar la nueva. |

## Lo que **no** está en esta spec

- Cambios al SQL de `GuardarPersonalVacante` o detectar el caso "sin cambios".
- Registrar la vacante en el reingreso, en la baja o en `job_hire`.
- Agregar la vacante al `detalle` de la fila `OK` del webhook.
- Cambios de esquema en `Buk.dbo.BitacoraPersonal` o en `Buk.dbo.PersonalVacante`.
- Cambios a `BitacoraDTO`, a `InsertarBitacora` o al `LogInformation` del repositorio.
- Editar el archivo de la SPEC 03.

Cada uno de esos puntos, si llega a hacerse, irá en su propia spec.

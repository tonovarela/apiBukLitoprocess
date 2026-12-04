# SPEC 06 — Guardar los saldos de vacaciones en `Buk.dbo.SaldoVacaciones`

> **Estado:** Implementada
> **Depende de:** SPEC 05 (implementa `ISaldoVacacionesRepository` y su contrato)
> **Fecha:** 2026-12-04
> **Objetivo:** Que `GET /api/colaborador/vacaciones/saldos` reemplace el contenido de `Buk.dbo.SaldoVacaciones` con los saldos que trae de Buk, mediante una clase nueva `SaldoVacacionesRepository` registrada en DI.

## Por qué existe esta spec

La SPEC 05 dejó listos el servicio `SaldoVacacionesService`, el endpoint y la interfaz `ISaldoVacacionesRepository`, con su contrato. La tabla, el SQL y la clase del repositorio quedaron para una spec aparte, que es esta. El servicio ya llama a `GuardarSaldos` cuando el repositorio no es `null` y hay al menos un saldo. Solo falta implementarlo y registrarlo.

El esquema de la tabla se leyó de `INFORMATION_SCHEMA`, `sys.indexes`, `sys.objects`, `sys.triggers` y `sys.sql_modules` el 2026-12-04, en la BD del `.env`, en modo de solo lectura:

**`Buk.dbo.SaldoVacaciones`** (0 filas, creada el 2026-12-04 a las 11:44)

| Columna          | Tipo           | Nulos | Default | Llave |
| ---------------- | -------------- | ----- | ------- | ----- |
| `id_colaborador` | `int`          | Sí    |         |       |
| `rfc`            | `varchar(14)`  | Sí    |         |       |
| `num_empleado`   | `varchar(50)`  | Sí    |         |       |
| `stock`          | `decimal(6,2)` | Sí    |         |       |
| `stock_legales`  | `decimal(6,2)` | Sí    |         |       |
| `stock_lito`     | `decimal(6,2)` | Sí    |         |       |
| `stock_lito_c1`  | `decimal(6,2)` | Sí    |         |       |

- No tiene PK, índices, restricciones ni triggers.
- Ninguna vista, procedimiento ni función de `Buk` la menciona.
- No tiene columna para `full_name` ni para la fecha de actualización. La SPEC 05 había propuesto `nombre_completo` y `fecha_actualizacion`, "a confirmar contra el esquema real". El esquema real no las tiene y no se agregan (ver *Decisiones*).

## Alcance

**Incluye:**

- La clase nueva `repository/implementation/SaldoVacacionesRepository.cs`, que implementa `ISaldoVacacionesRepository`.
- El registro `AddScoped<ISaldoVacacionesRepository, SaldoVacacionesRepository>()` en `Program.cs`.
- La verificación contra la BD del `.env`: se llama al endpoint y se revisa la tabla con consultas de solo lectura.

**Fuera de alcance (para specs futuras):**

- Cualquier cambio de esquema en `Buk.dbo.SaldoVacaciones`: agregar PK, `nombre_completo`, `fecha_actualizacion` o cambiar tipos.
- Guardar `full_name`. Sigue en la respuesta del endpoint, pero no en la tabla.
- Historial de saldos (una foto por día).
- Programar la consulta automáticamente (cron, hosted service).
- Un endpoint aparte para guardar, o un parámetro para consultar sin guardar.
- Cambios a `SaldoVacacionesService`, `SaldoVacacionesDTO`, `SaldoVacacionesExtensions`, `ISaldoVacacionesRepository`, el endpoint o las pruebas de la SPEC 05.
- Pruebas unitarias del repositorio. Ningún repositorio del proyecto las tiene; se cubre con la verificación contra la BD.

## Modelo de datos

No se introducen estructuras nuevas en C#. Se usa `SaldoVacacionesDTO` de la SPEC 05 tal cual.

### Mapeo `SaldoVacacionesDTO` → `Buk.dbo.SaldoVacaciones`

| Columna          | Origen en el DTO                  | Parámetro                                   | Regla |
| ---------------- | --------------------------------- | ------------------------------------------- | ----- |
| `id_colaborador` | `id` (id de Buk)                  | `@IdColaborador` `SqlDbType.Int`            | `checked((int)s.id)`. Si no cabe en `int`, lanza `OverflowException` |
| `rfc`            | `rfc`                             | `@Rfc` `SqlDbType.VarChar, 14`              | Tal cual. `""` se guarda como `''` |
| `num_empleado`   | `idColaborador`                   | `@NumEmpleado` `SqlDbType.VarChar, 50`      | Tal cual. `"0"` se guarda como `'0'` |
| `stock`          | `stock`                           | `@Stock` `SqlDbType.Decimal` (6, 2)         | `null` → `DBNull.Value` |
| `stock_legales`  | `stock_legales`                   | `@StockLegales` `SqlDbType.Decimal` (6, 2)  | Igual |
| `stock_lito`     | `stock_vacaciones_litoprocess`    | `@StockLito` `SqlDbType.Decimal` (6, 2)     | Igual |
| `stock_lito_c1`  | `stock_vacaciones_litoprocess_c1` | `@StockLitoC1` `SqlDbType.Decimal` (6, 2)   | Igual |

`full_name` no se escribe.

`id_colaborador` guarda el id de Buk, igual que `Buk.dbo.PersonalVacante.id_colaborador`. El atributo `custom_attributes.idColaborador` de Buk va en `num_empleado`.

### Repositorio — `repository/implementation/SaldoVacacionesRepository.cs`

Namespace `apiBukLitoprocess.repository.implementation`. Sigue el patrón de `VacanteRepository`.

```csharp
public class SaldoVacacionesRepository : ISaldoVacacionesRepository
{
    public SaldoVacacionesRepository(
        DbConnectionFactory dbConnectionFactory,
        ILogger<SaldoVacacionesRepository> logger);

    public Task GuardarSaldos(List<SaldoVacacionesDTO> saldos);
}
```

Flujo de `GuardarSaldos`:

1. Si `saldos.Count == 0`, termina sin abrir conexión.
2. Abre la conexión con `DbConnectionFactory.CreateConnection()` y empieza una transacción.
3. Ejecuta `DELETE FROM Buk.dbo.SaldoVacaciones WITH (TABLOCKX);` y guarda las filas borradas.
4. Prepara un `SqlCommand` con este SQL y declara los 7 parámetros una vez:

   ```sql
   INSERT INTO Buk.dbo.SaldoVacaciones
       (id_colaborador, rfc, num_empleado, stock, stock_legales, stock_lito, stock_lito_c1)
   VALUES
       (@IdColaborador, @Rfc, @NumEmpleado, @Stock, @StockLegales, @StockLito, @StockLitoC1);
   ```

5. Por cada saldo, asigna los valores según la tabla de mapeo y ejecuta `ExecuteNonQueryAsync`, en el orden de la lista.
6. Hace `Commit`.
7. Registra `_logger.LogInformation("SaldoVacaciones: {Insertadas} insertadas, {Borradas} borradas", ...)`.
8. Ante cualquier excepción, revierte la transacción y relanza. Para revertir usa el mismo método privado `RevertirTransaccion` de `VacanteRepository`: solo hace `Rollback` si `tx.Connection` no es `null`, y registra con `LogError` el error del propio `Rollback` sin lanzarlo.

`RevertirTransaccion` se copia a la clase nueva. No se extrae a una clase común.

El `TABLOCKX` del `DELETE` deja la tabla bloqueada hasta el `Commit`. Si llegan dos llamadas al mismo tiempo, la segunda espera a la primera y la tabla nunca queda con filas de las dos.

### Registro en DI — `Program.cs`

Agregar `builder.Services.AddScoped<ISaldoVacacionesRepository, SaldoVacacionesRepository>();` junto a los demás repositorios.

`SaldoVacacionesService` recibe el repositorio por su parámetro opcional, que ya existe. El contenedor solo usa el `null` por defecto cuando el servicio no está registrado.

## Plan de implementación

1. **Repositorio.**
   - Crear `repository/implementation/SaldoVacacionesRepository.cs`.
   - Ejecutar `dotnet build` y `dotnet test`: deben compilar y pasar sin cambiar ninguna prueba.
2. **Registro en DI.**
   - Agregar el registro en `Program.cs`.
   - Ejecutar `dotnet build` y `dotnet test`: deben compilar y pasar.
3. **Verificación contra la BD del `.env`.**
   - Consultar `SELECT COUNT(*) FROM Buk.dbo.SaldoVacaciones` en modo de solo lectura para saber cuántas filas hay antes.
   - Arrancar la API con el código nuevo usando `dotnet run`. Si el puerto 5003 está ocupado por otra instancia, pedirle al usuario que la detenga.
   - Llamar `GET /api/colaborador/vacaciones/saldos` y guardar la respuesta en el scratchpad.
   - Consultar la tabla en modo de solo lectura y comparar con la respuesta (ver criterios).
   - Llamar el endpoint una **segunda vez** y comprobar que el número de filas es igual a `total` y no el doble.

## Criterios de aceptación

**Código**

- [ ] `dotnet build` compila sin errores y `dotnet test` pasa sin cambiar ninguna prueba.
- [ ] `SaldoVacacionesRepository` implementa `ISaldoVacacionesRepository` y está registrado con `AddScoped` en `Program.cs`.
- [ ] Con la lista vacía, `GuardarSaldos` no abre conexión.
- [ ] El `DELETE` usa `WITH (TABLOCKX)` y se ejecuta en la misma transacción que los `INSERT`.
- [ ] Los `stock` `null` se envían como `DBNull.Value`.
- [ ] `id` se convierte con `checked((int)...)`.
- [ ] Ante una excepción se llama a `RevertirTransaccion` y la excepción se relanza.

**API y base de datos (BD del `.env`)**

- [ ] La API arranca en Development sin errores de validación de DI.
- [ ] `GET /api/colaborador/vacaciones/saldos` responde 200 con `success = true`.
- [ ] `SELECT COUNT(*) FROM Buk.dbo.SaldoVacaciones` es igual a `total` de la respuesta.
- [ ] `SELECT COUNT(*), COUNT(DISTINCT id_colaborador) FROM Buk.dbo.SaldoVacaciones` devuelve dos números iguales.
- [ ] Ninguna fila tiene `id_colaborador`, `rfc` o `num_empleado` en `NULL`.
- [ ] Para cada elemento de `data`, la fila con `id_colaborador = id` tiene el mismo `rfc`, `num_empleado = idColaborador`, `stock`, `stock_legales = stock_legales`, `stock_lito = stock_vacaciones_litoprocess` y `stock_lito_c1 = stock_vacaciones_litoprocess_c1`. Un `stock` `null` en la respuesta es `NULL` en la tabla.
- [ ] Hay filas con los cuatro `stock` en `NULL`: los empleados sin tipos de vacación (19 el 2026-12-02).
- [ ] Después de la segunda llamada, `COUNT(*)` sigue siendo igual a `total` de esa llamada.

**Higiene**

- [ ] No hay `ALTER TABLE`, `CREATE TABLE` ni ningún otro cambio de esquema.
- [ ] No se modifican `SaldoVacacionesService.cs`, `SaldoVacacionesDTO.cs`, `SaldoVacacionesExtensions.cs`, `ISaldoVacacionesRepository.cs`, `ColaboradorController.cs` ni las pruebas.
- [ ] Ningún archivo nuevo del repo contiene datos reales de Buk. Las respuestas guardadas en la verificación quedan en el scratchpad.

## Decisiones

- **Sí:** `id_colaborador` guarda el id de Buk y `num_empleado` guarda `custom_attributes.idColaborador`, como eligió el usuario. Es la misma convención de `Buk.dbo.PersonalVacante.id_colaborador`. **No:** guardar `idColaborador` en `id_colaborador`.
- **Sí:** se usa la tabla tal cual, sin cambios de esquema, como eligió el usuario. Se escriben solo las 7 columnas que existen. **No:** agregar `nombre_completo`, `fecha_actualizacion` ni PK. Esto reemplaza las columnas propuestas en la SPEC 05, sin editar el archivo de la SPEC 05.
- **Sí:** `full_name` no se guarda. Sigue en la respuesta del endpoint.
- **Sí:** reemplazar la foto con `DELETE` + un `INSERT` parametrizado por fila, en una transacción, como eligió el usuario. Es el mismo patrón de `VacanteRepository`, y con ~324 filas tarda poco. **No:** `SqlBulkCopy`, que no se parece a los repositorios actuales. **No:** `TRUNCATE`, que pide permiso `ALTER` sobre la tabla. **No:** upsert, porque la tabla no tiene llave y el contrato de la SPEC 05 pide quitar a los empleados que ya no vienen.
- **Sí:** `TABLOCKX` en el `DELETE`, para que dos llamadas simultáneas no dejen filas duplicadas. La tabla no tiene PK que lo impida.
- **Sí:** se copia `RevertirTransaccion` de `VacanteRepository`. **No:** extraerlo a una clase común, porque eso cambiaría `VacanteRepository`, que está fuera de alcance.
- **Sí:** se mantiene que el `GET` guarde en la BD, como decidió la SPEC 05. Esta spec solo registra el repositorio.
- **Sí:** se verifica contra la BD del `.env`, escribiendo filas reales en `Buk.dbo.SaldoVacaciones`, como eligió el usuario. Hoy la tabla está vacía.
- **Sí:** no se agregan pruebas unitarias del repositorio. `SaldoVacacionesServiceTests` ya prueba cuándo se llama a `GuardarSaldos`, y el SQL se prueba contra la BD.

## Riesgos

| Riesgo | Mitigación |
| ------ | ---------- |
| La tabla no tiene PK, así que la BD no impide filas duplicadas | El repositorio borra todo antes de insertar, con `TABLOCKX`. El criterio de `COUNT(DISTINCT id_colaborador)` lo comprueba. |
| Un saldo fuera de `decimal(6,2)` (mayor que 9999.99 o menor que -9999.99) | Hoy el rango es de -39.6 a 46.8. Si pasa, el `INSERT` falla, se hace rollback y el endpoint responde 500 sin tocar la tabla. |
| Un saldo con más de 2 decimales | Hoy el máximo es 2. La columna es `decimal(6,2)`, así que el valor se ajusta a 2 decimales al guardar. Si importa, se cambia el tipo en otra spec. |
| Un `id` de Buk mayor que `int.MaxValue` | Hoy el máximo es 5652. `checked` lanza `OverflowException`, se hace rollback y no se toca la tabla. |
| Mientras corre la transacción, la tabla queda bloqueada para quien la lea | Son ~324 inserts en una sola conexión. Se acepta. |
| Un error a la mitad deja la tabla vacía | No pasa: el `DELETE` y los `INSERT` están en la misma transacción, y el rollback devuelve las filas anteriores. |
| La verificación escribe datos personales reales (RFC) en la BD del `.env` | Es el propósito de la tabla, y el usuario autorizó escribir en ella. Las respuestas del endpoint se guardan solo en el scratchpad. |
| El puerto 5003 está ocupado por otra instancia de la API al verificar | Se le pide al usuario que la detenga antes de arrancar la nueva. |

## Lo que **no** está en esta spec

- Cambios de esquema en `Buk.dbo.SaldoVacaciones`.
- Guardar `full_name` o la fecha de actualización.
- El historial de saldos.
- La programación automática.
- Un endpoint aparte para guardar o para consultar sin guardar.
- Pruebas unitarias del repositorio.
- Editar el archivo de la SPEC 05.

Cada uno de esos puntos, si llega a hacerse, irá en su propia spec.

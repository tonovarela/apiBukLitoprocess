# SPEC 07 — Carpetas de código y namespaces en minúsculas

> **Estado:** Implementado
> **Depende de:** Ninguna
> **Fecha:** 2026-12-07
> **Objetivo:** Que todas las carpetas de código de la API estén en minúsculas y que cada namespace sea `apiBukLitoprocess.` seguido de la ruta de su carpeta, sin cambiar el comportamiento de la API.

## Por qué existe esta spec

Hoy las carpetas y los namespaces mezclan estilos. Algunas carpetas son PascalCase (`DTOs/`, `Services/`, `Controllers/`) y otras minúsculas (`helpers/`, `mappers/`, `repository/`). Además, tres archivos declaran un namespace que no corresponde a su carpeta:

- `Payloads/WebhookPayload.cs` y `Payloads/WebhookPayloadBody.cs` declaran `apiBukLitoprocess.Clases`.
- `Services/RestClientService.cs` declara `apiBukLitoprocess.Clases`.

Esta spec deja una sola regla: la carpeta va en minúsculas y el namespace repite la carpeta. La única excepción es `responseApi`, que conserva su camelCase porque así es su namespace actual.

El inventario se tomó del repo el 2026-12-07. El proyecto vive en macOS, con un sistema de archivos que no distingue mayúsculas (`git config core.ignorecase` = `true`). La imagen Docker se construye en Linux, que sí las distingue.

## Alcance

**Incluye:**

- Renombrar con `git mv` las carpetas de la tabla *Carpetas*.
- Cambiar la declaración `namespace` de cada archivo `.cs` de esas carpetas según la tabla *Namespaces*.
- Actualizar todos los `using apiBukLitoprocess...` de la API (`Program.cs` incluido) y del proyecto de pruebas.
- Agregar `using apiBukLitoprocess.payloads;` donde se usen `WebhookPayload` o `WebhookPayloadBody`.
- Ajustar `using` en quien use `RestClientService` desde fuera de `apiBukLitoprocess.services`.
- Actualizar la sección *Estructura del proyecto* de `README.md`.
- Cambiar `Data/*.sql` por `data/*.sql` en `.dockerignore`.
- Un solo commit con todo el cambio.

**Fuera de alcance (para specs futuras):**

- `Properties/`. `dotnet run` busca `Properties/launchSettings.json` con esa forma exacta, y en Linux dejaría de encontrarlo.
- La carpeta `tests/apiBukLitoprocess.Tests/` y su namespace `apiBukLitoprocess.Tests`. Coinciden con `AssemblyName`, `InternalsVisibleTo` y el `.sln`.
- La raíz `apiBukLitoprocess`: nombre del `.csproj`, del ensamblado, del `.sln`, `RootNamespace` y el `Dockerfile`.
- Renombrar archivos `.cs`, clases, interfaces o miembros.
- Mover clases entre carpetas.
- Editar las specs 01–06. Siguen con las rutas viejas como registro histórico.
- Cambiar los `<Folder Include>` del `.csproj`. Ya apuntan a `clases/`, `conf/`, `helpers/`, `payloads/`, `repository/...` y `responseApi/`, que son los nombres nuevos.
- Carpetas que ya están en minúsculas: `conf/`, `helpers/`, `mappers/`, `repository/`, `logs/`, `references/`, `scripts/`, `specs/`, `tests/`, `wwwroot/`.
- Construir la imagen Docker como parte de la verificación.
- Agregar un `.editorconfig` o un analizador que obligue la convención.

## Modelo de datos

Esta spec no introduce estructuras de datos. Solo mueve carpetas y cambia namespaces.

### Carpetas

| Carpeta actual          | Carpeta nueva           |
| ----------------------- | ----------------------- |
| `Clases/`               | `clases/`               |
| `Controllers/`          | `controllers/`          |
| `DTOs/`                 | `dtos/`                 |
| `Data/`                 | `data/`                 |
| `Models/`               | `models/`               |
| `Payloads/`             | `payloads/`             |
| `ResponseApi/`          | `responseApi/`          |
| `Services/`             | `services/`             |
| `Services/Acciones/`    | `services/acciones/`    |
| `Services/Reingreso/`   | `services/reingreso/`   |

### Namespaces

| Archivos                               | Namespace actual                         | Namespace nuevo                          |
| -------------------------------------- | ---------------------------------------- | ---------------------------------------- |
| `clases/EventLogger.cs`                | `apiBukLitoprocess.Clases`               | `apiBukLitoprocess.clases`               |
| `controllers/*.cs` (2)                 | `apiBukLitoprocess.Controllers`          | `apiBukLitoprocess.controllers`          |
| `dtos/*.cs` (10)                       | `apiBukLitoprocess.DTOs`                 | `apiBukLitoprocess.dtos`                 |
| `data/DbConnectionFactory.cs`          | `apiBukLitoprocess.Data`                 | `apiBukLitoprocess.data`                 |
| `models/*.cs` (2)                      | `apiBukLitoprocess.Models`               | `apiBukLitoprocess.models`               |
| `payloads/*.cs` (2)                    | `apiBukLitoprocess.Clases`               | `apiBukLitoprocess.payloads`             |
| `responseApi/*.cs` (12)                | `apiBukLitoprocess.responseApi`          | Sin cambio                               |
| `services/RestClientService.cs`        | `apiBukLitoprocess.Clases`               | `apiBukLitoprocess.services`             |
| `services/*.cs` (los otros 4)          | `apiBukLitoprocess.Services`             | `apiBukLitoprocess.services`             |
| `services/acciones/*.cs` (7)           | `apiBukLitoprocess.Services.Acciones`    | `apiBukLitoprocess.services.acciones`    |
| `services/reingreso/*.cs` (2)          | `apiBukLitoprocess.Services.Reingreso`   | `apiBukLitoprocess.services.reingreso`   |

`conf`, `helpers`, `mappers`, `repository.implementation` y `repository.interfaces` ya cumplen la regla y no cambian.

Cada archivo conserva su forma de declarar el namespace (con `;` o con llaves). No se reformatea nada más.

### Renombrado en macOS

Con `core.ignorecase = true`, `git mv DTOs dtos` no cambia nada. Cada carpeta se renombra en dos pasos con un nombre intermedio:

```bash
git mv DTOs dtos_tmp && git mv dtos_tmp dtos
```

`Services/` se renombra primero. Después se renombran sus subcarpetas, ya dentro de `services/`.

## Plan de implementación

Todo el plan termina en **un solo commit**. Cada paso deja la solución compilando y con las pruebas pasando.

1. **Línea base.**
   - Ejecutar `dotnet build` y `dotnet test`: deben pasar.
   - Arrancar la API en Development con `dotnet run` (puerto 5003). Guardar `GET /swagger/v1/swagger.json` en el scratchpad como `swagger-antes.json`. Detener la API.
   - Si el puerto 5003 está ocupado por otra instancia, pedirle al usuario que la detenga.
2. **Renombrar carpetas.**
   - Aplicar la tabla *Carpetas* con `git mv` en dos pasos.
   - Ejecutar `dotnet build` y `dotnet test`. Deben pasar sin tocar código, porque C# no liga el namespace a la carpeta.
3. **Namespaces de `clases`, `controllers`, `dtos`, `data` y `models`.**
   - Cambiar las declaraciones `namespace` y los `using` correspondientes en la API y en las pruebas.
   - Ejecutar `dotnet build` y `dotnet test`.
4. **Namespaces de `services`, `services.acciones` y `services.reingreso`.**
   - Cambiar las declaraciones `namespace`, incluido `RestClientService.cs` (de `Clases` a `services`).
   - Actualizar los `using`. Donde `using apiBukLitoprocess.clases;` solo se usaba para `RestClientService`, cambiarlo por `using apiBukLitoprocess.services;` o quitarlo si el archivo ya está en `apiBukLitoprocess.services`.
   - Ejecutar `dotnet build` y `dotnet test`.
5. **Namespace de `payloads`.**
   - Cambiar las declaraciones de `WebhookPayload.cs` y `WebhookPayloadBody.cs` a `apiBukLitoprocess.payloads`.
   - Agregar `using apiBukLitoprocess.payloads;` en `controllers/ColaboradorController.cs`, `services/ColaboradorService.cs`, `ColaboradorComparadorTests.cs`, `PersonalVacanteTests.cs` y `JobTerminationConceptoBajaTests.cs`. Agregarlo también en cualquier otro archivo que el compilador señale.
   - Quitar `using apiBukLitoprocess.clases;` donde ya no se use.
   - Ejecutar `dotnet build` y `dotnet test`.
6. **Documentación y Docker.**
   - En `README.md`, cambiar `Services/` por `services/` y `DTOs/` por `dtos/` en *Estructura del proyecto*.
   - En `.dockerignore`, cambiar `Data/*.sql` por `data/*.sql`.
7. **Comprobación final y commit.**
   - Borrar `bin/` y `obj/` de la API y de `tests/apiBukLitoprocess.Tests/`.
   - Ejecutar `dotnet build` y `dotnet test`.
   - Arrancar la API en Development, guardar `swagger.json` como `swagger-despues.json` y compararlo con `swagger-antes.json`. Detener la API.
   - Hacer un solo commit con todo el cambio.

## Criterios de aceptación

**Compilación y pruebas**

- [ ] `dotnet build` compila sin errores y sin advertencias nuevas respecto de la línea base.
- [ ] `dotnet test` pasa con el mismo número de pruebas que en la línea base.
- [ ] Ninguna prueba cambió su lógica. Solo cambiaron líneas `using`.

**Carpetas**

- [ ] `git ls-files` no lista rutas que empiecen con `Clases/`, `Controllers/`, `DTOs/`, `Data/`, `Models/`, `Payloads/`, `ResponseApi/` o `Services/`.
- [ ] `git ls-files` lista los mismos archivos que antes bajo `clases/`, `controllers/`, `dtos/`, `data/`, `models/`, `payloads/`, `responseApi/`, `services/`, `services/acciones/` y `services/reingreso/`.
- [ ] Fuera de `Properties/` y `tests/apiBukLitoprocess.Tests/`, ninguna carpeta versionada tiene mayúsculas, salvo `responseApi/`.
- [ ] `git show --stat -M HEAD` muestra cada archivo movido como renombrado, no como borrado más alta.

**Namespaces**

- [ ] `grep -rE '^namespace apiBukLitoprocess\.[A-Z]' --include='*.cs'` (sin `bin/` ni `obj/`) solo encuentra `apiBukLitoprocess.Tests`.
- [ ] `grep -rE 'apiBukLitoprocess\.(Clases|Controllers|DTOs|Data|Models|Services)\b' --include='*.cs'` (sin `bin/` ni `obj/`) no encuentra nada.
- [ ] Cada archivo `.cs` de la API declara el namespace que le asigna la tabla *Namespaces*.
- [ ] `WebhookPayload` y `WebhookPayloadBody` están en `apiBukLitoprocess.payloads`.
- [ ] `RestClientService` está en `apiBukLitoprocess.services`.

**API**

- [ ] La API arranca en Development sin errores de validación de DI.
- [ ] `swagger-despues.json` tiene los mismos `paths`, con los mismos métodos, que `swagger-antes.json`.

**Higiene**

- [ ] `README.md` menciona `services/` y `dtos/`, no `Services/` ni `DTOs/`.
- [ ] `.dockerignore` dice `data/*.sql`.
- [ ] No cambiaron `Properties/`, `tests/apiBukLitoprocess.Tests/apiBukLitoprocess.Tests.csproj`, `apiBukLitoprocess.csproj`, `apiBukLitoprocess.sln`, `Dockerfile` ni `specs/01`–`specs/06`.
- [ ] Todo el cambio está en un solo commit.

## Decisiones

- **Sí:** la raíz `apiBukLitoprocess` se queda y cada segmento después repite la carpeta, como eligió el usuario. **No:** todo en minúsculas (`apibuklitoprocess.dtos`), porque obliga a tocar `RootNamespace`, ensamblado, `.csproj`, `.sln` y `Dockerfile`.
- **Sí:** solo carpetas de código, como eligió el usuario. **No:** `Properties/`, que dotnet busca con esa forma exacta. **No:** `tests/apiBukLitoprocess.Tests/`, que es la carpeta del proyecto de pruebas y está atada al `.sln`.
- **Sí:** `responseApi` conserva el camelCase en carpeta y namespace, como eligió el usuario. Es la única carpeta con mayúscula. **No:** `responseapi`.
- **Sí:** `dtos` en minúsculas estrictas.
- **Sí:** los payloads pasan a `apiBukLitoprocess.payloads` y `RestClientService` a `apiBukLitoprocess.services`, como eligió el usuario. Así el namespace siempre coincide con la carpeta. **No:** dejarlos en `apiBukLitoprocess.clases`.
- **Sí:** el namespace del proyecto de pruebas se queda en `apiBukLitoprocess.Tests`, como eligió el usuario. Coincide con su carpeta, `AssemblyName` e `InternalsVisibleTo`.
- **Sí:** las specs 01–06 no se editan, como eligió el usuario. Son el registro de cuándo y cómo se implementó cada cosa.
- **Sí:** se verifica con build, pruebas y arranque de la API comparando `swagger.json`, como eligió el usuario. No se llaman endpoints que escriban en la BD. **No:** construir la imagen Docker en esta spec.
- **Sí:** un solo commit, como eligió el usuario. **No:** un commit por carpeta.
- **Sí:** `git mv` en dos pasos con un nombre intermedio, para que git registre el cambio de mayúsculas en macOS y conserve el historial de cada archivo.
- **Sí:** los `<Folder Include>` del `.csproj` no se tocan. Ya coinciden con los nombres nuevos.

## Riesgos

| Riesgo | Mitigación |
| ------ | ---------- |
| En macOS, `git mv` de solo mayúsculas no registra el cambio y el repo queda con las rutas viejas. En Linux (Docker) el build seguiría viendo `DTOs/` | Renombrado en dos pasos. El criterio de `git ls-files` lo comprueba. |
| Quedan rutas mezcladas en el índice de git (`Services/x.cs` y `services/y.cs`) | Mismo criterio de `git ls-files`: ninguna ruta empieza con la carpeta vieja. |
| `bin/` y `obj/` guardan rutas viejas y el build usa archivos en caché | Se borran antes de la comprobación final. |
| Un nombre simple como `data`, `models` o `services` choca con el segmento del namespace nuevo | C# resuelve primero variables locales, parámetros y miembros. Si el compilador marca una ambigüedad, se califica el nombre en ese archivo. |
| Un `using` que solo servía para `RestClientService` o los payloads queda sin uso | El paso 4 y el paso 5 los quitan. El criterio de advertencias nuevas lo detecta. |
| Las specs 01–06 citan rutas que ya no existen | Decisión explícita: son históricas. Esta spec documenta el cambio de nombres. |
| El puerto 5003 está ocupado al arrancar la API | Se le pide al usuario que detenga la otra instancia. |

## Lo que **no** está en esta spec

- Renombrar `Properties/`.
- Renombrar `tests/apiBukLitoprocess.Tests/` o cambiar su namespace.
- Cambiar la raíz `apiBukLitoprocess`, el ensamblado, el `.csproj`, el `.sln` o el `Dockerfile`.
- Renombrar archivos, clases o miembros.
- Editar las specs 01–06.
- Construir la imagen Docker.
- Agregar reglas automáticas para la convención.

Cada uno de esos puntos, si llega a hacerse, irá en su propia spec.

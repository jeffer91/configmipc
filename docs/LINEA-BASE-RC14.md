# B1.0 — Línea base técnica de ConfigMiPC

Fecha de registro: 2026-12-05.
Rama de trabajo: `main`. No se crean ramas adicionales.

## Referencia anterior a la reestructuración

- Versión: `1.0.0-rc.14`.
- Commit: `b375d3a1b59b91fdd50741be642d3a8f021f2d71`.
- Etiqueta publicada y verificada: `build-b375d3a1b59b91fdd50741be642d3a8f021f2d71`.
- Etiqueta de recuperación prevista: `base-rc14`. La CI 121 confirmó el commit original pero la API rechazó crear el alias (HTTP 403). El trabajo `record-baseline` ahora usa permisos de solo lectura, verifica la etiqueta publicada y verifica el alias si existe; no crea, mueve ni elimina referencias. El alias permanece pendiente de creación manual por el propietario.
- [CI original n.º 115](https://github.com/jeffer91/configmipc/actions/runs/47232943091).
- [Paquete RC14 publicado](https://github.com/jeffer91/configmipc/releases/tag/build-b375d3a1b59b91fdd50741be642d3a8f021f2d71).

## Mediciones originales de CI

| Indicador | Resultado |
|---|---|
| Trabajo build | Aprobado |
| Trabajo distribute | Aprobado |
| Comprobaciones PASS de humo | 213 |
| Duración observada del log build | 160,7 s |
| Intervalo del inicio del log build al fin del log distribute | 187,6 s |
| Diagnóstico nativo informado por la prueba | 200 ms |
| Arranque normal en runner | Ventana y cierre confirmados; no es una medición precisa de latencia |
| Arranque en PC físico | Pendiente |
| Guardian RAM/CPU en PC físico | Pendiente |

Fuente: registros de los trabajos 144704494561 y 144705919492. Las duraciones excluyen el tiempo en cola y no representan rendimiento del PC del usuario.
El recuento real de 213 incluye comprobaciones dentro de OptimizationTests; sustituye la estimación inicial de 183.

## Red de seguridad: resultados aprobados

| CI | Commit | Comprobaciones de humo | Contratos externos | Total PASS |
|---|---|---:|---:|---:|
| [115](https://github.com/jeffer91/configmipc/actions/runs/47232943091) | b375d3a | 213 | 0 | 213 |
| [117](https://github.com/jeffer91/configmipc/actions/runs/47538159959) | 69988c5 | 252 | 0 | 252 |
| [118](https://github.com/jeffer91/configmipc/actions/runs/47538704250) | 35dd6ce | 302 | 0 | 302 |
| [119](https://github.com/jeffer91/configmipc/actions/runs/47539044247) | ee8e059 | 305 | 83 | 388 |
| [120](https://github.com/jeffer91/configmipc/actions/runs/47539825554) | eeb7207 | 315 | 98 | 413 |

CI 116 confirmó que el build y la instalación siguen funcionando mientras distribute se omite.
Los recuentos son líneas PASS de los logs aprobados, no casos xUnit independientes.
La migración B1.5 debe conservar cada comprobación original y nueva, no solo alcanzar un número.

## Contratos protegidos

- 38 claves de snapshots, incluyendo continuous-monitor-history y program-results, omitidas en el plan original.
- Tablas SQLite snapshots y events; historial de eventos.
- Fixtures sintéticos fijos de RC14 en tests/fixtures/rc14-contracts.json, revisados contra los modelos de RC14.
- Archivos legacy, modelos de preferencias y rutas, lector real de install.json, lectores de respaldo y rechazo de hash alterado.
- Identificadores externos, mutex, argumentos, instalador, nombres de distribución y archivos de bloqueo.
- Las pruebas de identificadores son estáticas salvo las comprobaciones explícitas de comportamiento.
- Las pruebas de respaldo no importan sobre el perfil real ni modifican Windows.

## Distribución y validación física

El trabajo distribute está bloqueado con `false && ... && vars.PUBLICAR == 'si'`.
No se retira el bloqueo hasta la validación física del candidato de B2.12. La variable PUBLICAR deberá establecerse en si al reactivar; su valor actual no se ha verificado. La etiqueta de recuperación no es una Release.
El lanzador Git busca el paquete del commit exacto: durante la pausa, un checkout de main no tiene Release nueva. Para pruebas, usar el artefacto de CI; para conservar RC14, usar el ejecutable/paquete RC14 ya verificado. No cambiar la ubicación de datos del usuario.

## Mediciones físicas pendientes (RC14)

Antes de ejecutar una versión reestructurada sobre el PC, registrar al menos tres arranques normales de RC14 con Guardian inicialmente desactivado, indicando fecha, método, equipo, condiciones y mediana. Medir Guardian en reposo, con ventana cerrada, durante una sesión de duración documentada: CPU promedio normalizada por procesadores lógicos, RAM de trabajo y pico. Si se mide Gaming, registrar juego y condiciones. Repetir las mismas condiciones en B1.9 y B2.12.
No inferir esas mediciones de los logs de CI. Los objetivos del plan son CPU media <= 0,5 % (<= 0,2 % jugando), RAM <= 50 MB y arranque de B2 no más lento que RC14 + 0,5 s.

## Crear el alias de recuperación (propietario del repositorio)

Desde el repositorio local, sin cambiar de rama:

```powershell
git fetch origin --tags
git tag base-rc14 b375d3a1b59b91fdd50741be642d3a8f021f2d71
git push origin refs/tags/base-rc14
```

Si la etiqueta ya existe, no usar `-f`: verificar `git rev-parse base-rc14` y comparar con el SHA original antes de continuar. No se crea ninguna rama ni Release. Si no se dispone del permiso, conservar la etiqueta publicada existente y registrar el alias como pendiente.

B1.0 aún no se declara cerrado: falta confirmar el alias de recuperación y registrar la línea base física.

## Herramienta de medición física

La CI 122 fue aprobada: build y record-baseline correctos, distribute omitido. La etiqueta publicada original fue verificada; el alias base-rc14 sigue pendiente.

Desde PowerShell 5.1, con el repositorio local actualizado, descarga el ejecutable original y el archivo SHA256-exe.txt de la [publicación RC14](https://github.com/jeffer91/configmipc/releases/tag/build-b375d3a1b59b91fdd50741be642d3a8f021f2d71). Conserva la ruta de ambos. No uses el candidato de main, aunque también indique RC14.

```powershell
$exe = 'D:\Ruta\ConfigMiPC.exe'
$manifest = 'D:\Ruta\SHA256-exe.txt'
$line = (Get-Content -LiteralPath $manifest -Raw).Trim()
if ($line -notmatch '^([a-fA-F0-9]{64})\s+ConfigMiPC\.exe$') { throw 'Manifiesto incorrecto' }
$expected = $Matches[1]
.\tools\Medir-ConfigMiPC-RC14.ps1 -Exe $exe -ExpectedSha256 $expected
```

Sustituye las rutas de ejemplo. El hash esperado debe venir de la publicación original, no calcularse a partir del mismo ejecutable que se desea verificar. El script verifica versión, hash y commit si el metadato de versión incluye un SHA completo. No consulta GitHub por sí mismo. Guarda un informe JSON nuevo en el escritorio (180 segundos de Guardian por defecto). El operador desactiva y habilita Guardian manualmente en la aplicación, y restaura su preferencia inicial al terminar o cancelar. No ejecuta cambios de energía, registro, archivos personales, ni fuerza el cierre de procesos.

La medición de arranque detecta la ventana principal mediante sondeo de 50 ms; no mide el tiempo hasta completar todas las operaciones posteriores. Las condiciones de reposo y corriente son declaradas por el operador. La RAM es working set en MiB, promedio y pico muestreado; la CPU se normaliza por procesadores lógicos. La CI solo analiza sintaxis del script: aún no se ha probado de forma interactiva en el PC físico. No registrar resultados ficticios.

# ConfigMiPC · Windows 11 x64 — candidato de integración

Centro de control local: unidad secundaria preferida para programas, juegos y contenido compatible; disco del sistema reservado para Windows y dependencias indispensables. Meta: 40 % libre del volumen del sistema. No es una versión estable ni garantiza cero escrituras en C.

## Obtener y ejecutar
Distribución prevista: ConfigMiPC-Setup.exe (instalación por usuario en unidad elegida, D preferida), ConfigMiPC.exe (portable directo) y ZIP (alternativa compatible con el actualizador). Cada archivo tiene SHA-256 publicado. El instalador no sobrescribe una instalación existente: usa el actualizador interno. No inicia Guardian automáticamente ni elimina preferencias al desinstalar. Los datos locales siguen en LocalAppData; el EXE directo y el instalador pueden usar temporales de Windows. Para instalación portable sigue [PRIMER-USO.md](PRIMER-USO.md). Descarga el ZIP y SHA256-package.txt de la publicación exacta de main, comprueba el hash y extrae el ZIP completo en una carpeta local con permisos de escritura. Abre Abrir-ConfigMiPC.cmd. No requiere Git ni SDK. Para trabajar desde el código usa `npm start` (ver «Abrir desde el código» abajo). El lanzador portable (`npm run portable` o `.\Iniciar.cmd`) busca la Release exacta; si no existe (404), intenta descargar el artefacto del mismo commit de una ejecución exitosa de Actions mediante GitHub CLI (`gh auth login`). Si no está accesible, compila localmente con el SDK .NET 10 (`winget install --id Microsoft.DotNet.SDK.10 --exact`, instalación manual de una sola vez). La compilación local requiere un árbol limpio y no equivale a una Release aprobada por CI. Se conserva el SHA-256 del ejecutable y el origen en el manifiesto local; nunca se sustituye por un commit anterior ni se elude un fallo de integridad de una Release. La distribución de Releases puede seguir pausada. No desactives las protecciones de Windows. El candidato carece de firma digital; el hash no acredita al editor.

## Abrir desde el código (npm start)
Requisitos, una sola vez: Node.js y el SDK de .NET 10 (`winget install --id Microsoft.DotNet.SDK.10 --exact`).

```powershell
git pull --ff-only
npm start
```

`npm start` compila de forma incremental (`dotnet build`, configuración Debug) y abre `src/ConfigMiPC/bin/Debug/net10.0-windows/ConfigMiPC.exe` directamente; la terminal queda unida a la app hasta cerrar la ventana. No busca Releases ni artefactos, no publica un EXE único y no requiere árbol limpio. Si ConfigMiPC ya está abierto, lo indica en vez de fallar al compilar.

La compilación queda marcada como **desarrollo** (título «(desarrollo)»): no inicia Guardian desde `bin` —lo bloquearía para la siguiente compilación— y el actualizador interno no la reemplaza; se actualiza con `git pull` + `npm start`. Comparte los datos de `%LOCALAPPDATA%\ConfigMiPC` con cualquier otra copia instalada.

- `npm run instalar`: actualiza el proyecto, descarga el instalador que GitHub generó y probó para esa versión, comprueba su SHA-256 y lo abre. Sirve para instalar y para actualizar encima.
- `npm run verify`: compila y recorre todas las pantallas sin pulsar acciones (`--verify-ui`), igual que la CI.
- `npm run portable`: lanzador anterior (`Iniciar.ps1`), que prepara el EXE autocontenido verificado.

## Funciones vigentes
- Inicio: un mensaje sencillo, el botón **Optimizar** (energía, programas de inicio conocidos, temporales sin uso desde hace más de 14 días, papelera si la marcas y archivos personales grandes; una sola aceptación y siempre muestra qué revisó), **Deshacer lo último** e indicadores en palabras. Lo técnico (monitor, diagnóstico, optimización y reporte TXT) está en «Ver detalles». Menú: Inicio, Espacio, Programas, Juegos y Ajustes.
- Programas: inventario registral de ubicaciones, medición dirigida, guía de destinos, referencias autorizadas. No ofrece instalación de paquetes. Guías de EA/FC26, Steam, OBS, VS Code portable y herramientas de desarrollo. Store, portables y rutas no declaradas pueden quedar fuera del inventario.
- Archivos: unidad preferida verificada por identidad, estructura de carpetas, redirección de seis carpetas personales convencionales sin mover sus archivos anteriores; auditoría de ocupación acotada, comparación de carpetas, cambios superficiales de metadatos, cachés y temporales específicos.
- Cachés: variables de usuario npm, pip, uv, NuGet HTTP y NuGet Scratch con autorización y recuperación. No modifica TEMP/TMP global, AppData, ProgramData, rutas de Windows ni dependencias compartidas.
- Guardian optativo: medición ligera de espacio, alertas por crecimiento, inventario periódico, comprobación de referencias y revisión diaria acotada en baja carga. No atribuye escrituras a procesos, no es antivirus ni vigila todos los archivos. Acceso a Seguridad de Windows.
- Modo juego: al detectar un juego (FC 25/26/27, PokeMMO o los que añadas) sube la energía con corriente y la restaura al cerrarlo; no abre ni modifica el proceso del juego, no fuerza cierres y no mide FPS.
- Resumen de la partida: con el juego abierto mide cada 30 segundos (procesador, gráfica, memorias, energía, programas, disco y conexión, con tres pings a 1.1.1.1) y, al cerrarlo, Inicio dice qué lo frenó, por qué y qué hacer, con tres cosas como máximo.
- Quitar el freno: con el cargador puesto y el procesador frenado, un botón prueba PawnIO (se descarga el oficial y se comprueba su SHA-256) y un controlador propio (`src/Freno`), mide con cada uno y se queda con el más rápido. Si ninguno sirve, lo deja como estaba y lo dice. Límites de hoy: el módulo oficial de PawnIO no permite el registro 0x1FC y Windows solo carga el controlador propio en modo de prueba, que la app no activa. El cambio dura hasta apagar o suspender.
- Diagnóstico: si el procesador está frenado, dice la causa y si es segura, probable o desconocida. Recuerda la prueba con y sin cargador durante 30 días.
- Ajustes: preferencias locales, respaldos, recuperación, historial y actualizador.

## Seguridad
No mover carpetas de instalación indiscriminadamente. No seguir enlaces ni tratar archivos ocultos como malware. Mover archivos, limpiar temporales, quitar duplicados y vaciar la papelera piden confirmación en cada acción; el retiro de restos de programas sigue bloqueado al abrir y se permite por sesión en Ajustes; usar datos desechables en pruebas. Una segunda partición no es respaldo físico independiente. Registros en LocalAppData/ConfigMiPC; no subirlos a GitHub. Importar preferencias no aplica cambios en Windows. El actualizador comprueba la publicación exacta de main al abrir y cada seis horas, con autorización y verificación SHA-256; conserva ejecutable anterior. Guardian debe detenerse para actualizar.

## Compilar
En Windows con SDK .NET 10:
- dotnet build src/ConfigMiPC/ConfigMiPC.csproj -c Release
- dotnet run --project tests/ConfigMiPC.SmokeTests/ConfigMiPC.SmokeTests.csproj -c Release
- dotnet publish src/ConfigMiPC/ConfigMiPC.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts

La CI publica únicamente el candidato aprobado correspondiente al commit exacto de main. Las pruebas físicas siguen pendientes. Ver [VALIDACION.md](VALIDACION.md), [AUDITORIA-INTEGRACION.md](AUDITORIA-INTEGRACION.md) y DECISIONES.md para historia y límites.

### Instalación EXE y temporales de instaladores
Las nuevas publicaciones incluyen ConfigMiPC-Setup.exe, ConfigMiPC.exe y los hashes correspondientes. El instalador por usuario crea accesos y desinstalador; conserva los datos de usuario. En el asistente de programas puede autorizarse TEMP/TMP en la unidad secundaria para el proceso WinGet. Se crean carpetas privadas por ejecución y se detiene la cola si no se valida la unidad o sus permisos. No cambia el entorno del sistema ni garantiza que terceros respeten la ruta. No mueve AppData ni elimina temporales anteriores. Validación física pendiente.

## RC12 — diagnóstico y rendimiento
- Panel compacto: detalles técnicos desplegables, tarjetas adaptativas y gráficos de la captura. El diagnóstico de inicio permite elegir 3/30/60/120 s de muestreo; las consultas complementarias añaden tiempo.
- Monitor temporal de solo lectura: CPU, RAM y actividad lógica C/D por segundo; sin sondeo WMI continuo. E/S total por proceso, no atribución por volumen/archivo; usar Monitor de recursos para ello. Contadores no disponibles permanecen sin datos.
- Comprueba PERFBOOSTMODE con corriente y batería. Si con corriente está deshabilitado y el máximo AC es 100%, se ofrece habilitar el modo 1 con autorización y recuperación local. No se toca BIOS, voltajes, potencia ni protecciones. El i7-9750H admite oficialmente DDR4-2666: evita la falsa alerta 2667/3200.
- Se consultan datos de fiabilidad del almacenamiento y memoria gráfica si los proveedores responden. No se promete SMART completo, FPS, límites PL1/PL2, sensores CPU o identificación individual completa de todas las GPU. Validar en el equipo físico.
- Búsqueda de versiones manual independiente de carga; instalación protegida frente a actividad sostenida, juegos/OBS y operaciones activas. El candidato se publica únicamente si CI termina correctamente.

## RC13 — panel compacto y monitor continuo
- Inicio de ocho tarjetas, menú lateral y accesos directos. Detalles completos de diagnóstico en Rendimiento; detalles de inicio y configuración inicial en el selector de Inicio. Tema claro/oscuro del panel principal (no de todas las herramientas heredadas). Los estados de carga sin evidencia suficiente son neutros.
- Monitor optativo de CPU, RAM, discos lógicos C/D, latencia, transferencia, frecuencia CPU, batería y consumo del proceso ConfigMiPC; intervalo 1/2/5/10 s, duración continua o fin programado, pausa/reanudación y cierre. Historial acotado: últimas 1.800 muestras de una sesión, estadísticas acumuladas y 12 resúmenes; guardado periódico cada 30 s. Los huecos no equivalen a cero. Mediana/P95 aproximados en porcentajes.
- Reporte TXT en la cabecera, incluye diagnóstico almacenado, sesión actual/última, muestras recientes, historial y comparaciones. Sin inventario de archivos ni claves. GPU Intel/NVIDIA por motor más activo mediante contadores PDH y correspondencia LUID DXGI; NVIDIA además consulta el controlador cada 15 s cuando responde. Temperatura CPU y otros sensores dependen de diagnóstico puntual. No se prometen FPS ni límites físicos PL1/PL2. Validar físicamente; no se retiran protecciones térmicas, BIOS o voltajes.

- Diagnóstico en pestañas con tablas de filas compactas y restricciones en vista separada. La prueba de navegación verifica la altura del resumen a 680 DIP de ancho; el monitor se prueba en una base aislada con inicio, pausa, reanudación, detención e historial.

## RC14 — optimización inteligente de energía

- **Inicio** muestra una línea de optimización (correctos / por corregir / sin datos) y el botón **Optimizar todo**.
- **Rendimiento → Optimización inteligente**: ajustes comprobados (plan, modo de energía de Windows 11, máximo de CPU y Turbo con corriente), permisos por categoría, interruptor **Mantener automáticamente** (independiente del monitor), cambios recientes con **Restaurar** por ajuste y **Restaurar todo**.
- Categorías separadas: *Energía con corriente* y *Quitar topes de CPU*. Sin permiso no se escribe nada.
- Cada cambio: valor anterior guardado → escritura → relectura. Solo se marca «Verificado» si Windows devuelve el valor pedido; si no, se revierte.
- Con batería, perfil Ahorro energético, juego/OBS o restauraciones Gaming/perfil pendientes, los cambios esperan. Nunca se tocan batería, BIOS, voltajes, ventiladores ni el estado mínimo de CPU.
- Restaurar no sobrescribe un valor que el usuario cambió después. Si algo externo revierte un ajuste dos veces en 24 h, la automática lo pausa en vez de insistir.
- Guardian (si está activo) mantiene los ajustes autorizados cada 10 minutos y al conectar el cargador.
- El registro único de RC13 (`processor-limit-recovery`) se importa al diario nuevo; el reporte TXT incluye permisos, ajustes y diario.
- Un ajuste verificado no demuestra por sí solo más rendimiento; usar **Mediciones comparables**.
- Pendiente de validación física: modo de energía en el equipo real (API de Windows 11 24H2 o overlay de versiones anteriores), y P1 (GPU por aplicación, SSD/TRIM, paginación).

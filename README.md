# ConfigMiPC · Windows 11 — candidato de integración

Aplicación local para reducir la ocupación del volumen de Windows y aprovechar una unidad secundaria. Versión candidata, no certificada para datos importantes. Código en main; el prototipo PowerShell se conserva como referencia. Iniciar.cmd abre la aplicación WPF compilada.

## Obtener y ejecutar (sin SDK)
Con Git ya instalado, abre PowerShell:
```powershell
cd D:\configmipc
git pull --ff-only origin main
if ($LASTEXITCODE -eq 0) { .\Iniciar.cmd }
```
La primera ejecución descarga el paquete autocontenido correspondiente al commit local desde GitHub Releases, comprueba el SHA-256 del ZIP y del EXE, y lo instala en .configmipc-runtime/app dentro del repositorio. Las siguientes ejecuciones reutilizan la copia verificada. No requiere instalar .NET, WinGet ni NuGet para abrir la aplicación. Requiere internet al descargar una nueva versión; si la compilación aún no está publicada, consulta Actions y repite Iniciar.cmd. Cierra ConfigMiPC y desactiva Guardian antes de actualizar; no se termina ningún proceso a la fuerza. El lanzador no se ejecuta automáticamente por git pull. Las versiones anteriores se conservan localmente para recuperación manual. La publicación carece de firma digital; no desactives las protecciones de Windows. El SHA-256 verifica integridad, no sustituye la firma.

## Después de reinstalar Windows
Respalda previamente datos y licencias en otro dispositivo. En Inicio abre Configuración inicial y comprobaciones; selecciona unidad secundaria NTFS, guarda su identidad, revisa estructura y autoriza su creación. Continúa por Descargas, Programas, Caché, Guardian, Respaldos y Seguridad. El asistente no instala programas de golpe, no formatea, no redirige carpetas no vacías y no fuerza aplicaciones a utilizar D. WinGet puede requerir App Installer y permisos del instalador.

## Seguridad y límites
Guardian es optativo. No mueve archivos autónomamente. Retiros permanentes del migrador/limpiador/duplicados bloqueados al abrir la aplicación; solo habilitables durante la sesión para pruebas desde Configuración general, con confirmación adicional por archivo. Respalda primero. Una copia en otra partición no garantiza un respaldo físico independiente. Las configuraciones y registros quedan en LocalAppData/ConfigMiPC; no los subas a GitHub. No hay firma digital ni instalación de actualizaciones sin autorización. Algunos módulos son guiados o parciales; consulta DESARROLLO.md y VALIDACION.md.

## Compilar
Requiere SDK .NET 10 en Windows:
- dotnet build src/ConfigMiPC/ConfigMiPC.csproj -c Release
- dotnet run --project tests/ConfigMiPC.SmokeTests/ConfigMiPC.SmokeTests.csproj -c Release
- dotnet publish src/ConfigMiPC/ConfigMiPC.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts

SQLite guarda reglas, estado de Guardian, capturas e historial local. Los JSON anteriores se conservan y se importan cuando no existe el registro correspondiente. Detén Guardian antiguo antes de cambiar de versión; los diarios de traslado y recuperación permanecen independientes.

Guardian conserva la cola de cambios en cada checkpoint, detecta cambios de Descargas y variables npm/pip y genera recordatorios semanales y mensuales. Programas permite listar, actualizar, reparar y desinstalar por ID exacto de WinGet con autorización individual.

RC6 coordina operaciones de la interfaz y Guardian por una exclusión local y permite una sola ventana por sesión de usuario. Si una operación está activa, reintenta al terminar. La administración de un disco sin particiones se abre mediante Windows, sin formateo automático.

El módulo Descargas permite configurar las seis carpetas personales de Windows en destinos vacíos del disco preferido. No mueve datos ni modifica carpetas sincronizadas. Las no vacías se omiten; revisa el resultado individual.

## Uso portable sin Git
Descarga el ZIP y SHA256-package.txt de la publicación del commit de main. Compara el SHA-256 con GitHub, extrae todo en una carpeta local nueva y abre Abrir-ConfigMiPC.cmd. El lanzador portable no necesita Git y mantiene la extracción de bibliotecas en la carpeta de la aplicación. No se instala una versión automáticamente. El módulo Actualizaciones identifica la publicación exacta de main y verifica su ZIP mediante el digest publicado por GitHub. Conserva la versión previa y desactiva Guardian antes de cambiar.

RC6: inicio guiado con herramientas avanzadas ocultas, barra de actividad y tiempo transcurrido para consultas e instaladores; hardware se consulta por secciones independientes de hasta 20 segundos, con resultados parciales. No se estima tiempo restante cuando no hay base fiable.

RC6 añade comprobación automática de actualización al abrir la ventana y cada seis horas. Con autorización, descarga el ZIP exacto, valida tamaño y SHA-256, extrae solo el EXE acreditado, cierra la interfaz, prueba la nueva interfaz y sustituye el EXE portable conservando una copia anterior. Requiere NTFS, permisos de escritura, espacio y Guardian detenido. No actualiza instalaciones administradas por Git; estas usan Iniciar.cmd. La primera transición desde RC5 es manual. Las carpetas de preparación y versiones anteriores se conservan. La recuperación automática se limita a fallos inmediatos; revisar los respaldos antes de borrar versiones.

### Corrección de carpetas con archivos
Se permite redirigir ubicaciones personales convencionales aunque contengan archivos, con confirmación explícita y sin mover ni borrar datos. Se muestran las ubicaciones anteriores y un recuento acotado de elementos. Las rutas correctas se omiten. Se puede restaurar la ubicación de los cambios nuevos sin tocar archivos. No se trasladan automáticamente los contenidos existentes. La aplicación sigue siendo WPF; la migración a Electron requiere una interfaz y puente de operaciones independientes.

RC7: consulta rápida nativa, sin PowerShell ni WMI. Datos detallados opcionales, límites por sección y corte cuando los proveedores no responden. Actualizaciones se comprueban cada dos minutos desde RC7.

## Estado actual (integración de los tres bloques)
Inicio con indicadores de almacenamiento, Guardian, rendimiento y Gaming; seis accesos principales y 24 módulos. C: Windows, programas y juegos con destino nativo; D: archivos personales, sujeto a identidad y disponibilidad. Asistente de programas en grupos de cinco, detección bajo demanda, selección recordada; servicios web y juegos manuales no se instalan automáticamente. Guardian optativo, una revisión ligera diaria si la carga lo permite, observación limitada y propuestas autorizadas. Gaming: FC26/Trial/PokeMMO, cierres normales individuales, energía/prioridad opcionales, restauración autorizada con Guardian activo, diagnóstico manual sin FPS. Exportación manual de preferencias en Configuración; importar no ejecuta cambios en Windows y exige verificar rutas de reglas. Actualizador consulta al abrir y cada seis horas, comprueba hashes y conserva versión anterior; Guardian debe detenerse antes de actualizar. Los apartados RC anteriores describen historia, no criterios vigentes. Ver AUDITORIA-INTEGRACION.md y VALIDACION.md para limitaciones.

## Candidato de cierre de desarrollo
Comenzar por [PRIMER-USO.md](PRIMER-USO.md), incluido en el ZIP de distribución. Seis áreas con selector contextual; las consultas durante operaciones conservan la vista original y no ejecutan cambios. Asistente de cinco programas con posición persistente. Ajustes / Respaldos conserva preferencias, hábitos y resultados de optimización; Ajustes / Recuperación reúne accesos a restauraciones. Gaming permite muestreo periódico optativo por sesión, registro de cierres y recuperación manual de aplicaciones. Guardian registra consumo por modo (aproximado). Residuos recuperables limitados a temporales con evidencia individual anterior, copia verificada y autorización. No declarar versión estable sin aceptación física. Los detalles históricos anteriores no sustituyen estos criterios.

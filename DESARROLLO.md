# ConfigMiPC · Desarrollo en diez partes

Rama de desarrollo separada: conserva los tres archivos originales de v0.1.
Parte 1 (0.2): base WPF, 24 módulos navegables, lectura de volúmenes, selección explícita de destino local, preferencia local JSON. Los módulos pendientes aparecen identificados, no simulan operaciones.

| Parte | Alcance |
|---|---|
| 1 | Arquitectura, interfaz y selección de discos |
| 2 | Hardware, almacenamiento y auditoría |
| 3 | Guardian y notificaciones |
| 4 | Migrador y recuperación |
| 5 | Reglas, excepciones y automatización |
| 6 | Programas, descargas y caché |
| 7 | Limpieza y duplicados |
| 8 | Rendimiento, perfiles, inicio, controladores y seguridad |
| 9 | Respaldos, restauración, historial, ajustes y actualizaciones |
| 10 | Integración, pruebas y EXE 1.0 |

## Parte 1: validación
En Windows 11 con SDK .NET 10: dotnet build src/ConfigMiPC/ConfigMiPC.csproj -c Release.
Para ejecutar desde el código: dotnet run --project src/ConfigMiPC/ConfigMiPC.csproj.
Para publicar: dotnet publish src/ConfigMiPC/ConfigMiPC.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o artifacts.

Comprobar: navegación por 24 módulos, actualización de discos, exclusión de unidad del sistema, ausencia de segunda unidad, menos de 10 GB, persistencia de destino y rechazo tras cambio de identidad. La identidad inicial usa número de serie del volumen y ruta; antes de operaciones de escritura se reforzará la identidad y la validación de rutas reales. La app solo guarda target.json en LocalAppData bajo confirmación; no instala, mueve ni limpia archivos. No usar aún como producto final.

La compilación automática verifica el código, no sustituye pruebas de interfaz ni de Windows real. El prototipo PowerShell sigue disponible mediante Iniciar.cmd.

## Parte 2 (0.3): diagnóstico y auditoría
- Hardware: consultas de solo lectura con PowerShell del sistema, cancelación y límite de 60 segundos. CPU, RAM, GPU, discos físicos, salud, sensores de almacenamiento disponibles, Windows, activación, batería y red. No se asegura VRAM exacta ni temperatura GPU/CPU.
- Auditoría: carpetas conocidas y convencionales del perfil en el volumen de Windows, excluye atributos protegidos, enlaces y nombres de sincronización conocidos. Límite de 100.000 entradas/90 segundos; muestra categorías y 200 archivos mayores, avisos y alcance parcial. No lee contenido ni traslada archivos. No garantiza detección de todo sincronizador o de enlaces físicos; tamaño lógico no equivale a espacio recuperable.
- Almacenamiento: capturas locales manuales, comparación de volumen identificado, retención de 90 días/2.000 entradas. Los resultados del análisis de archivos permanecen en memoria.
- Pruebas manuales pendientes: equipo Windows real, cuenta sin elevación, carpeta sincronizada, enlace de unión, ruta inaccesible, archivo grande, cancelación, cambio de pantalla, ausencia de datos CIM y comparación de dos capturas. Guardian, reglas y escritura sobre archivos aún no implementados.

## Parte 3 (0.4): Guardian
Proceso separado del escritorio con mutex por usuario/sesión y bandeja de Windows. Desactivado de fábrica. Inicio con Windows opcional en HKCU Run; pausa/desactivación desde la interfaz o bandeja. Configuración y estado JSON local, avisos limitados a 200/30 días, mediciones a 2.016/7 días. Notificaciones agrupadas sin ejecución destructiva.
Comprobación de espacio cada 5 min; inventario de desinstalación cada 30 min; vigilancia FileSystemWatcher en raíces elegibles (señal de cambio, no copia de eventos) y auditoría reconciliada cada hora o por cambios con mínimo 5 min. Archivos candidatos en muestra de 200 mayores, confirmación de estabilidad mediante dos mediciones; no implica archivo cerrado ni seguro para mover. Detección de procesos conocidos FC26/PokeMMO/OBS para posponer trabajo intensivo; no mide aún carga general ni batería. Sin detección completa de caché ni instalaciones MSIX/portables, ni predicción de espacio. Pendiente prueba de bandeja, cierre de ventana, reinicio de sesión, recuperación de eventos perdidos, pausa/desactivación, fallo de disco y consumo en reposo.

## Parte 4 (0.5): migrador asistido
Vista previa individual, destino NTFS preferido en ConfigMiPC-Traslados, nombre único, copia CreateNew sin sobrescritura, SHA-256 y registro local por transacción. Se autoriza por separado retirar el original; se vuelven a comprobar ambos archivos, identidad de volumen GUID y archivo, bloqueo contra escritura/renombrado, rutas y contenido, y se solicita eliminación por el handle del original. Recuperación copia de vuelta sin sobrescritura y mantiene la copia secundaria. Se conservan fechas de creación/modificación; ACL heredada puede diferir. Se rechazan enlaces físicos, reparse, atributos especiales y flujos alternativos, incluidos archivos con marca de descarga. No se garantiza detectar toda sincronización/dependencia; solo documentos, imágenes, audio y video. No mueve carpetas ni programas. Estados interrumpidos y copias parciales requieren revisión manual; no se limpian automáticamente. No usar con datos importantes hasta validar en Windows real. Pruebas pendientes: archivos bloqueados, ADS, hardlinks, junctions, destino lleno/desconectado, cancelación, colisión, fallo de journal, cambios de archivo y recuperación tras interrupción.

## Parte 5 (0.6): reglas y excepciones
Preferencias locales editables por carpeta personal exacta, extensión compatible, mínimo MB y antigüedad. Excepciones por ruta exacta o subárbol; tienen prioridad sobre recomendaciones y nuevos traslados, no impiden recuperar datos. Guardian permite recordar una recomendación o ignorar un archivo, filtra avisos existentes y prioriza reglas en niveles 3/4. Los cuatro niveles son políticas de recomendación; automatización destructiva y copia autónoma deshabilitadas hasta pruebas. Protección de sistema no anulable. Pendiente ampliar excepciones por aplicaciones/extensiones globales, persistencia de evaluación de reglas y pruebas de concurrencia, rutas excluidas y corrupción de configuración.

## Parte 6 (0.7): programas, descargas y caché
Catálogo de 19 entradas, enlaces oficiales, búsqueda y consulta exacta en WinGet, instalación interactiva con ruta solicitada y revisión de ubicación declarada; no se aceptan acuerdos automáticamente. No se garantiza que todos los paquetes admitan ruta secundaria; no se compran licencias. Descargas de Windows: API de carpeta conocida, únicamente con carpetas vacías y registro local de ruta anterior; configuración de Brave, Telegram, WhatsApp, GitHub Desktop, VS Code, OBS y juegos guiada manualmente. npm/pip: variables de entorno de usuario verificadas, no se mueve caché existente, verificar efecto desde terminal nueva. Pendiente: búsqueda de ubicación real más completa, actualizaciones/desinstalación, medición de cachés, adaptadores de apps, reversión integrada y asistente completo. Pruebas en Windows y WinGet real pendientes.

## Parte 7 (0.8): limpieza y duplicados
Limpieza asistida de .tmp de usuario mayores de siete días, solo raíz LocalAppData/Temp, vista previa, revisión de identidad y atributos, confirmación individual y retiro por handle. Acceso a herramientas oficiales de Windows para papelera y temporales del sistema. Duplicados: carpetas personales elegibles en C y carpetas conocidas en unidad preferida, filtro mínimo 1 MB, agrupación tamaño/SHA-256, límites de enumeración, lectura y resultados, exclusión de enlaces físicos y rutas especiales, selección de copia conservada y revalidación de ambas bajo bloqueo; retiro individual permanente con registro. Tamaño lógico potencial no equivale a espacio físico recuperado. No hay limpieza automática, ni manejo general de cachés ni eliminación masiva. El historial es local y no constituye respaldo. Pendiente pruebas reales en Windows con archivos de prueba, incluyendo cambios concurrentes, colisiones, archivos en uso, enlaces, sincronización, cancelación y fallo de disco; no usar sobre información importante hasta validarlas.

## Parte 8 (0.9): rendimiento y seguridad
Monitor de CPU en tres muestras breves, RAM, procesos, discos y contadores GPU/batería disponibles; lectura bajo demanda. Seis perfiles locales, Gaming/Multimedia posponen trabajo intensivo de Guardian, junto con procesos conocidos, batería baja y tres muestras altas consecutivas de CPU. Activación opcional de plan de energía existente mediante powercfg, autorización, comprobación posterior y reversión condicionada al último cambio. Referencia: https://learn.microsoft.com/es-es/windows-hardware/design/device-experiences/powercfg-command-line-options. GPU e inicio de terceros se gestionan mediante ajustes oficiales. Inventario de inicio parcial, controladores/dispositivos y enlaces oficiales. Seguridad de solo lectura: Defender, firewall, servicios de actualización, arranque seguro, BitLocker y activación; no muestra secretos. Pendiente validar sensores, consumo, acceso no elevado y restauración real. No hay monitor continuo de GPU/latencia ni actualización automática de controladores. Los perfiles Trabajo, Programación y Ahorro no cambian energía salvo selección explícita de plan.

## Parte 9 (0.9.5): mantenimiento y configuración
Main integra las ocho entregas previas conservando su historial; no se crean ramas adicionales. Exportación de configuración, inventario y preferencias con SHA-256, lectura e importación aditiva de reglas/excepciones válidas sin activar Guardian, alterar discos ni aplicar energía. Copia individual de archivo personal a otro volumen NTFS, sin sobrescritura, con verificación y origen conservado; otro volumen no asegura independencia física. Historial centralizado de registros existentes y eventos propios rotados (no borra diarios de recuperación). Restauración de variables npm/pip y Descargas bajo comprobación del estado y restricciones; restauración de energía y migración ya incorporadas. Comprobación de última Release estable de GitHub y verificación de tamaño y hash publicado de ConfigMiPC.exe descargado; sustitución y reversión manuales, sin ejecución automática. Configuración general enlaza módulos. Pendientes: prueba funcional real, respaldo masivo, firma digital, restauración completa de ajustes y actualización automática segura. No se considera versión final.

## Parte 10 (1.0 RC1): integración y empaquetado
Corrección de importación ConfigMiPC.Core en UpdateService; identidad GUID de volumen en preferencia nueva, volver a guardar preferencias antiguas antes de escribir; asistente de carpetas y accesos web con confirmación y navegación; bloqueo de retiros por sesión, corrección de tamaño de FILE_DISPOSITION_INFO, pruebas aisladas y publicación de candidato autocontenido win-x64 con SHA-256. Las diez entregas de código están en main. El workflow solo genera artefacto tras pruebas; no se declara estable ni completo al 100 %. Ver VALIDACION.md para pendientes y criterios reales.

## Revisión RC2
Auditoría contrastada con especificación original, correcciones de Guardian, enlace al migrador, seguridad de cancelación y retiro, pruebas adicionales. Ver AUDITORIA.md. Las funciones pendientes se mantienen explícitas.

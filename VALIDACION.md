# Validación de ConfigMiPC 1.0 RC1

La compilación automatizada y las pruebas de humo son condiciones necesarias, no suficientes para declarar una versión estable. Las pruebas no alteran las preferencias reales ni archivos personales; la prueba de retiro utiliza un archivo creado en una carpeta temporal exclusiva.

## Pruebas manuales pendientes en Windows 11
| Área | Criterio |
|---|---|
| Inicio | Abrir EXE extraído, recorrer 24 pantallas sin errores; comprobar ejecución sin privilegios elevados |
| Volúmenes | Sin D, NTFS/otro formato, cambio de letra e identidad, disco lleno o retirado |
| Asistente | Vista previa, creación repetida, carpetas existentes, ruta enlazada, cancelación |
| Hardware | Confirmar CPU, RAM, GPU, disco y consultas sin elevación |
| Guardian | Inicio/cierre de ventana, pausa, reanudación, inicio de sesión, detección, baja carga y alertas |
| Migrador | Archivo desechable, origen intacto, SHA-256, cambios, ADS, enlaces físicos, bloqueo, retiro y recuperación, destino lleno y fallos |
| Reglas | Excepciones, coincidencia y precedencia, cambios concurrentes |
| Programas | WinGet real, instaladores que ignoran destino, rutas verificadas y cancelación |
| Descargas/caché | Carpetas vacías/no vacías, npm/pip, reinicio, reversión |
| Limpieza | Solo temporales elegibles; bloqueo inicial; duplicados reales y falsos, copia conservada |
| Perfiles | Plan disponible/no disponible, cambio y reversión, OBS y juegos |
| Seguridad | Defender y firewall no modificados; resultados inaccesibles diferenciados |
| Respaldo | Exportar, comprobar hash, detectar corrupción, importar solo reglas compatibles |
| Actualización | Release oficial, hash inválido y falta de firma; no ejecutar automáticamente |

## Pendientes respecto a la especificación
SQLite y migración de estado, vigilancia completa fuera de carpetas personales, reconciliación de todos los archivos (muestra limitada), tareas semanales/mensuales completas, planificador de tareas en lugar de HKCU Run, automatización de traslados segura, adaptadores nativos para todas las aplicaciones, cachés de terceros, redirección de todas las carpetas personales, actualización/desinstalación completa de paquetes, respaldo masivo y restauración integral, actualizador firmado y pruebas en el equipo físico. No marcar como terminadas por tener una pantalla o una guía.

## Publicación
El workflow en main genera artefacto candidato y SHA-256 únicamente si compila y pasan pruebas aisladas. No publica Release estable automáticamente. Tras validar las pruebas manuales, revisar pendientes y corregir incidencias, publicar una versión estable con hash y, si es viable, firma digital.

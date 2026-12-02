# Auditoría integral · 1.0 RC2

Base: especificación original ConfigMiPC del 1 de diciembre de 2026, secciones 06, 08–11, 13, 15–16. Revisión estática de servicios y pantallas desarrollados en main y ejecución CI RC1 (46751734026): compilación sin errores ni advertencias, 18 comprobaciones de humo, publicación de artefacto. No equivale a validación funcional en PC físico.

| Módulo | Cobertura actual | Pendiente principal |
|---|---|---|
| 01 Inicio | Parcial | Recursos, riesgos y estimaciones integradas |
| 02 Hardware | Parcial | Sensores y potencia según soporte; verificar salud |
| 03 Inicial | Parcial | Redirección completa, informe, línea base, estructura heredada |
| 04 Almacenamiento | Parcial | Inventario completo, crecimiento por carpeta y predicción |
| 05 Guardian | Parcial | Cola de eventos y reconciliación acotada; mantenimiento completo, persistencia, cachés y cambios de rutas |
| 06 Auditoría | Parcial | Contexto, clasificación y cobertura más allá de carpetas elegibles |
| 07 Migrador | Parcial | Pruebas extremo a extremo, destinos por categoría, dependencias y metadatos completos |
| 08 Reglas | Parcial | Destinos y autorización por regla; ejecución autónoma bloqueada |
| 09 Excepciones | Parcial | Extensiones y aplicaciones |
| 10 Programas | Parcial | Ubicación real, actualización, reparación, desinstalación |
| 11 Descargas | Parcial | Adaptadores por aplicación, revisión recurrente |
| 12 Caché | Parcial | Medición por aplicación; solo npm/pip configurables |
| 13 Limpieza | Parcial | Más categorías y mantenimiento oficial preautorizado |
| 14 Duplicados | Parcial | Cobertura y pruebas reales; límites de lectura |
| 15 Rendimiento | Parcial | Series sostenidas, sensores y análisis recurrente |
| 16 Perfiles | Parcial | Ajustes diferenciados y preferencias GPU |
| 17 Inicio Windows | Guiado | Estado, impacto y reversión de terceros |
| 18 Controladores | Guiado/parcial | Verificación de actualizaciones por modelo |
| 19 Seguridad | Parcial | Protección de aplicaciones y evaluación más amplia |
| 20 Respaldos | Parcial | Inventario hardware, copias múltiples e independencia física |
| 21 Historial | Parcial | SQLite, autorización, resultado y espacio real |
| 22 Restauración | Parcial | Simulación, puntos de restauración y recuperación integral |
| 23 Actualizaciones | Parcial | Releases, instalación verificada y reversión |
| 24 Configuración | Parcial | Frecuencias, umbrales y políticas completas |

## Correcciones RC2
- Guardian: eventos reales de archivo con cola de 2.048, estabilidad mínima, comprobación bajo handle, exclusiones, reconciliación periódica de muestra y aviso de desborde; no se leen contenidos ni ejecutan movimientos. Cola volátil, revisión de hasta 128 eventos por ciclo y expiración de 24 h.
- Recomendación enlazada a migrador; propone carpeta real de traslados, no promete destino final por categoría.
- Reanudación de watchers tras pausa, alertas secundarias y coherencia de umbrales personalizados; crecimiento compara raíces de auditoría anterior en sesión.
- Cancelación conserva bloqueo de operación hasta que termine, protección de retiro se comprueba de nuevo, y temporales requieren SHA-256 antes de retiro; límite 32 MB/archivo y 512 MB/revisión.
- Cinco comprobaciones de humo adicionales. Revisar el resultado de CI RC2 antes de descargar.

## Prioridades siguientes
P0: validar migración/recuperación de extremo a extremo, fallos, archivos bloqueados y sincronización; no habilitar retiros de producción.
P1: SQLite, Guardian persistente y rutas/cachés, instalación y verificación de programas, redirecciones seguras, respaldo independiente múltiple, estructura anterior.
P2: mantenimiento periódico, perfiles, inicio, actualizador y distribución en Releases. Pruebas físicas y de consumo antes de certificar estable.

No se afirma cumplimiento completo de los módulos. No formatear con base en esta auditoría.

## RC3: persistencia SQLite
Persistencia real con Microsoft.Data.Sqlite 10.0.14: snapshots de reglas, excepciones, estado e inventario de Guardian, capturas de almacenamiento y tabla de eventos acotada. Importación inicial de registros JSON sin eliminarlos; diarios de operaciones críticas siguen independientes y se consultan junto al historial. Pruebas de importación, conservación, reapertura y eventos en una base temporal. La cola de eventos aún es volátil; falta normalización relacional completa, tareas programadas, y pruebas en Windows físico. Cerrar Guardian anterior antes de actualizar. No se declara completa la especificación.

## RC4
Persistencia de cola Guardian en el snapshot SQLite, restauración de entradas no caducadas, comparación de raíces auditadas persistida, vigilancia de rutas Descargas y variables npm/pip, recordatorios de mantenimiento semanal/mensual (no ejecución automática). Gestión de paquetes por ID exacto: listado, actualizaciones disponibles, actualización, reparación, desinstalación interactiva y comprobación posterior, sin opciones masivas. Cinco pruebas adicionales. Pendientes: pruebas reales, redirecciones restantes, adaptadores de caché, respaldo masivo, tareas programadas y actualización propia. No se afirma cobertura completa.

## RC5: coordinación y arranque
Se añade exclusión entre operaciones de interfaz y ciclos de Guardian por un archivo abierto en exclusiva, instancia única de interfaz por sesión, bloqueo de cierre durante operaciones, comprobación posterior de instalación por ID y mejor registro de cambios de energía. CI ejecuta el binario autocontenido y recorre 24 pantallas sin pulsar acciones; no prueba cambios reales. Se mantiene el bloqueo de retiros por defecto. La administración de discos sigue siendo asistida. Pendientes: probar CI y PC físico, redirecciones, respaldos masivos, adaptadores de aplicaciones y actualizador.

Redirección de seis carpetas conocidas mediante API oficial, con destinos convencionales vacíos, confirmación, diario con identidad de volumen y restauración restringida. No toca datos existentes ni AppData. Guardian compara las seis rutas. Las carpetas con desktop.ini u otros elementos se omiten y requieren configuración manual. Los registros antiguos sin GUID no se restauran automáticamente.

Distribución portable con lanzador sin Git; actualizador de consulta alineado al ZIP del commit actual de main y verificación de digest. Copia de hasta 500 archivos seleccionados a otro volumen, sin sobrescribir, con archivo parcial separado y publicación tras verificación. Checkpoint Guardian cada 30 s en vez de 10 s. Pendientes: respaldo recursivo/recuperación integral, adaptadores específicos, instalación automática de actualización, mediciones de rendimiento y validación física. No se declara estable.

Se añade instalación interactiva consecutiva de paquetes seleccionados, detenida ante errores, y ampliación de respaldo individual/múltiple a carpetas personales de la unidad preferida. Inventario acotado de cachés conocidas de Brave, VS Code, npm, pip y NVIDIA de solo lectura. No se promete trasladar todas las cachés ni respaldar carpetas recursivamente. Pendiente validar CI y ejecución real.

Los botones asíncronos de interfaz ahora esperan la tarea, capturan errores previos a la consulta y se reactivan al terminar. Se evita que un error por ausencia de D cierre inesperadamente la interfaz.

## RC6: primera prueba física
El usuario confirmó inicio de RC5 en Windows 11 y reportó timeout de hardware de 60 segundos. Se divide la consulta en secciones, se conserva salida parcial y se muestra progreso real por sección. Inicio simplificado, herramientas avanzadas desplegables, comprobaciones de estado y siguiente paso; progreso global de operaciones y de cola de instalaciones. No se certifica una consulta solo por mostrarla: requiere repetir prueba física.

Actualizador portable: detección automática, autorización, descarga con progreso, verificación de ZIP y EXE, proceso auxiliar tras cierre, prueba de navegación en equipo y copia anterior. La instalación de RC5 a RC6 requiere descarga manual. No hay firma digital; la integridad se basa en el digest oficial. El flujo de sustitución y reinicio aún necesita prueba física. Guardian debe estar desactivado; no se modifica su configuración sin consentimiento.

Se añade cancelación global para consultas, tiempo transcurrido y estimación de descarga a partir de bytes medidos; no se atribuye un ETA a consultas heterogéneas. El cancelado de descarga no inicia el proceso auxiliar. Se conserva la versión anterior y se actualiza el manifiesto cuando es posible.

Prueba física: estructura D creada correctamente. Se reportó bloqueo de Descargas no vacía. Se incorpora redirección no destructiva con conservación de contenidos en origen y destino, aviso explícito, omisión de rutas correctas y recuperación de ruta. No se certifica traslado masivo ni migración a Electron. Validación física pendiente.

## RC7: segunda prueba física
RC6 registró timeout en las seis primeras consultas tras 149 segundos. Se incorpora consulta rápida sin PowerShell/WMI mediante registro y API de Windows, memoria física, adaptadores de pantalla, unidades lógicas y batería. Consultas avanzadas opcionales con límite de 10 segundos y corte tras dos timeouts consecutivos. Prueba CI ejecuta diagnóstico nativo real con límite de 15 segundos. Se reduce intervalo de comprobación de actualización a dos minutos en RC7. No se altera el mecanismo de redirección ni se modifican datos del usuario. Pendiente prueba física del diagnóstico y actualización RC6 a RC7.

## RC9
Selector explícito de paquetes WinGet, selección de todos/pendientes, comprobación previa y posterior, cola interactiva con parada segura, persistencia de resultados y alta de IDs revisados. Web y juegos separados. Resumen compacto con verificación de rutas vigente hasta siete días, registro de consulta de hardware y configuración conjunta de cachés npm/pip. El actualizador comprueba SHA-256 del ejecutable principal después del reemplazo y rechaza nombres temporales. Pendiente validar físicamente instalación y actualización. No se certifica la ubicación de todos los componentes de terceros ni se eliminan respaldos automáticamente.

## RC10
Centro de programas con búsqueda por nombre en WinGet y Microsoft Store, inventario por fuente, filtros, catálogo ampliado, instalación de faltantes y actualización separada de paquetes confirmados, registros por fuente e ID. Store consulta y configura volúmenes Appx existentes; si D no está registrado se usa Configuración de Windows. No se fuerzan rutas, no se aceptan licencias de aplicaciones automáticamente, ni se instalan aplicaciones ausentes en modo actualización. Los resultados de tablas ambiguas o truncadas no se ejecutan. Pendiente validar fuentes por región y pruebas físicas de instaladores y Appx.

## RC11
Prueba física RC9: Brave detectado instalado, 7-Zip HRESULT 0x800704C7, cola detenida. Motor RC11 conserva registro por intento, salida acotada en modo silencioso y registros nativos WinGet; modo silencioso opcional solo para lista acotada (7-Zip, Git, VS Code, VLC), mantiene UAC y acuerdos. Cancelación individual requiere confirmación para omitir; errores aislados identificados permiten continuar, errores desconocidos, de sistema y reinicio detienen. Persistencia de cola pendiente para recuperar selección, nunca reinicio automático de la cola. Pruebas unitarias de clasificación y argumentos. Causa específica de cancelación no confirmada sin registro local; validar físicamente Brave, 7-Zip, Git.

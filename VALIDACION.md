# Validación de ConfigMiPC — candidato de integración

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
SQLite y planificador ya incorporados; falta verificar recuperación real del proceso, consumo físico, cobertura de vigilancia, residuos no vacíos, impacto de inicio, detección de todos los juegos, automatización adaptativa, requisitos de hardware, cachés de terceros y recuperación integral. Ver auditoría de integración. No marcar como terminadas por tener una pantalla o una guía.

## Publicación
El workflow en main genera artefacto candidato y SHA-256 únicamente si compila y pasan pruebas aisladas. Publica una prerelease del commit exacto de main si sigue siendo la punta y pasa el workflow; no publica Release estable automáticamente. Tras validar las pruebas manuales, revisar pendientes y corregir incidencias, publicar una versión estable con hash y, si es viable, firma digital.

## Prueba de aceptación específica del equipo
- Guardian durante 30 minutos en reposo y sesión Gaming; anotar CPU promedio, picos, RAM, disco, inicio automático y recuperación de fallo. Metas orientativas 0,5 % CPU promedio normal, 0,2 % gaming y 50 MB RAM; no medidas.
- FC26 y PokeMMO: identidad real, autorización, cierre normal con documentos abiertos, comparación de rendimiento en escenas equivalentes y restauración después de terminar el juego o reiniciar Guardian. No asumir mejora de FPS.
- Asistente: cinco elementos, rechazo, web/manual, instalación existente, fallo, pausa, reentrada y selección persistida. No instalar paquetes sin autorización.
- Respaldo: exportar en D, importar en perfil de prueba, comprobar reglas con rutas existentes y reconfiguración de rutas, unidad y Guardian. Probar sin formatear discos reales.
- Actualizador: versión portable y administrada por Git, aplazamiento por actividad, hash, recuperación por fallo inmediato, notas y ausencia de firma.
- UI: resolución 850x500 y 1140x760, escalado 100/125/150 %, teclado, copia y navegación; comprobación visual aún pendiente.

## Cierre de perfeccionamiento: aceptación del usuario
1. Obtener candidato aprobado desde Releases del commit exacto de main; no desactivar protección de Windows para ejecutarlo. Cerrar Guardian anterior.
2. Abrir sin habilitar retiros; confirmar los discos C/D, dashboard y seis secciones de Guardian; probar copia y navegación.
3. Habilitar Guardian si se autoriza; verificar que sobreviva al cierre de la ventana y se inicie tras iniciar sesión. Medir CPU promedio y RAM durante 30 minutos de reposo y 30 minutos de juego. Registrar valores de Administrador de tareas y muestras internas; promedio de sesión no distingue Gaming.
4. Probar FC26/PokeMMO, una aplicación secundaria sin trabajo pendiente, restauración de plan/prioridad al cerrar juego, OBS activo y notificaciones. Comparar FPS en condiciones equivalentes por herramienta externa, no asumir aumento.
5. Comprobar un paquete ya instalado y otro voluntario, sin forzar ubicación; revisar residuos solo en lectura y arranque histórico. No borrar archivos no desechables.
6. Exportar e importar preferencias en entorno de prueba, revalidar reglas y rutas, comprobar versión previa/actualización. No formatear para probar.
7. Registrar incidencias y cambios antes de etiquetar estable. Criterio de aceptación: funciones autorizadas ejecutadas y verificadas sin efectos no deseados, consumo dentro de metas o explicación y corrección, recuperación reproducible. Último CI de base 9f44082 aprobado; nuevo CI y pruebas físicas pendientes.

## Reestructuración: concurrencia y experiencia
- Ejecutar una consulta larga de prueba, visitar las seis áreas durante la operación; deben ser resúmenes sin acciones de modificación, mantener el progreso y regresar al resultado original. Probar copiar texto de la consulta.
- Probar espera cancelada y vencida con bloqueo tomado; nunca ejecutar otro cambio ni liberar el bloqueo ajeno (casos añadidos a smoke).
- En Ajustes / Recuperación probar los tres tipos de restauración con datos desechables; comprobar que no se sobrescribe y que las copias permanecen. Probar entrada de inicio solo en entorno aislado. Preferencias en Ajustes / Respaldos.
- Iniciar juego/OBS durante respaldo de varios archivos: terminar copia actual y aplazar restantes. Revisión de recuperación antes de reintentar. Medición física y accesibilidad pendientes.

## Auditoría de cierre adicional
- Iniciar FC26/OBS durante una consulta WinGet de Guardian: comprobar que se cancela la consulta (no un instalador), y que se registra si no pudo confirmarse salida.
- Intentar actualizar mientras Guardian trabaja: conservar bloqueo hasta lanzar ayudante; si otro proceso interfiere, no sustituir binario sin bloqueo. Probar en copia de instalación, no en la única versión funcional.
- Detectar un archivo de prueba mediante evento y auditoría, mismo destino/tamaño/fecha: no duplicar. Modificar contenido y fecha conservando tamaño: permitir reevaluar. Rechazar una propuesta y confirmar que avisos críticos siguen visibles.
- Consultar Archivos durante operación con historial largo: mostrar últimas mediciones por unidad, no todas las muestras.
- Verificar hábitos con carga baja seguida de juego dentro de una media hora: el intervalo no se recomienda como baja actividad.

## Puerta de aceptación del candidato
El paquete debe contener ConfigMiPC.exe, Abrir-ConfigMiPC.cmd, SHA256.txt y PRIMER-USO.md; verificar ZIP con SHA256-package.txt. CI compila, ejecuta smoke, prueba navegación y prepara publicación exacta. No es certificación de funcionamiento físico. Medir modos de Guardian con telemetría actual y Administrador de tareas; verificar diagnóstico Gaming optativo por sesión y ausencia de muestreo cuando no está autorizado. Primera ronda sin cambios destructivos. No publicar como estable hasta verificar aceptación y resolver incidencias críticas. Ver PRIMER-USO.md.

## Aceptación vigente: política de unidad secundaria preferida (sustituye pruebas del antiguo instalador)
1. Actualizar portable con consentimiento; verificar commit, arranque y copia de texto. Guardian y retiros desactivados. Confirmar C/D y reserva objetivo 40 %.
2. Programas: revisar inventario registral y contrastar rutas de dos aplicaciones reales; no instalar ni desinstalar. Abrir guías y verificación. Comprobar casos de ruta desconocida/mixta.
3. Archivos: medir una carpeta pequeña dos veces, variar solo un archivo desechable y comparar tamaños. Una captura parcial no permite inferir diferencia. Establecer referencia de anomalías sin confundir oculto con amenaza.
4. Unidad secundaria: comprobar identidad y preparar carpetas con autorización. Probar una carpeta personal convencional en perfil de prueba; confirmar lectura/escritura y conservar archivos previos.
5. Configurar únicamente caché de una herramienta utilizada, con procesos cerrados y destino privado; verificar terminal nueva, alerta de cambio y recuperación en entorno aislado. No tocar variables globales TEMP/TMP.
6. Guardian: activar solo si se autoriza, comprobar alertas de cambios y consumo en reposo/Gaming; no llenar C para provocar una alerta. Usar pruebas sintéticas para umbrales y cambios de volumen. No ejecutar ni mover archivos desconocidos.
7. Respaldo de preferencias y actualización reversible. Probar datos desechables y copia independiente. No atribuir éxito a programas guiados sin comprobación real.
8. Registrar incidencias, consumo y aceptación. No declarar estable ni garantizar disco siempre libre; quedan fuera traslado universal, detección de malware y atribución de escrituras por proceso.

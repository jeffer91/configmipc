# ConfigMiPC — 18 decisiones confirmadas
1. Diagnóstico automático y autorización antes de cambios.
2. Gaming agresivo adaptativo por sesión autorizada, sin interferir con antitrampas ni procesos esenciales.
3. Optimización, no antivirus.
4. Avisos oportunos, diferidos durante juegos y grabaciones.
5. Espacio libre adaptativo; umbrales iniciales 10/15/20/25%, con mínimo crítico de 10 GiB.
6. C: Windows, programas y juegos; D: archivos personales. Desinstalación oficial y residuos exclusivos verificados, con autorización.
7. Recomendar programas poco utilizados únicamente por tiempo desde último uso conocido.
8. Una revisión rápida diaria, pospuesta si hay carga o juegos.
9. Diagnosticar arranque y recomendar cambios autorizados y reversibles.
10. Actualizaciones agrupadas y selectivas, autorizadas.
11. Diagnóstico CPU, RAM, GPU, disco y temperaturas disponibles; verificar resultados.
12. Detectar instalaciones externas, componentes y cambios atribuibles.
13. Aprendizaje local ligero de hábitos y decisiones.
14. Diseño claro, minimalista, texto seleccionable, panel general y asistente de cinco programas.
15. Actualización propia autorizada, verificada y con recuperación.
16. Exportación a D: y restauración selectiva tras formateo.
17. Priorizar el computador actual; migración futura mediante exportación.
18. Historial, comparación, recomendación de reversión y aprendizaje.

## Tres bloques
1. Guardian, arquitectura y almacenamiento.
2. Inteligencia, programas y optimización.
3. Gaming, interfaz, actualización propia y recuperación integral.

## Estado del bloque 1
Implementación parcial: proceso de fondo separado de la ventana (todavía WPF), destinos nativos de instalación, revisión diaria limitada, umbrales adaptativos, avisos persistentes, telemetría de CPU y RAM, reducción de frecuencia durante juegos y aplazamiento por memoria alta. No se ha validado en Windows.
Pendiente: motor independiente ligero, recuperación automática ante fallos, detección de actividad de disco, acumulaciones y traslados agrupados, verificación de destinos efectivos y pruebas de rendimiento.
Objetivos, no mediciones: CPU media <=0,5% normal y <=0,2% jugando; RAM residente <=50 MB. No declarar cumplimiento sin pruebas.
Trabajar directamente en main, sin ramas adicionales.

### Recuperación de Guardian
Se incorpora tarea de inicio por usuario interactivo, sin elevación, sin límite de ejecución y con tres reintentos separados por un minuto ante salida con error. Se elimina el inicio duplicado por registro al guardar ajustes. Requiere autorización y validación en Windows. No detecta bloqueos sin salida ni garantiza recuperación tras cierre manual. El motor todavía utiliza WPF.

### Carga de disco y acumulaciones
Consulta PDH nativa de actividad lógica C:/D: sin PowerShell. Revisión diaria solo con CPU <50%, RAM <80% y disco <50%; si no hay muestra de disco se aplaza. Se detectan ráfagas de al menos 50 rutas nuevas distintas por carpeta en ventanas de cinco minutos, con memoria acotada. Es una señal preliminar, no atribuye causa ni elimina nada. Umbrales provisionales; validar en Windows. Motor WPF aún pendiente de separación.

### Separación de arranque y lotes
Entrada propia del ejecutable: Guardian usa bucle de mensajes WinForms sin crear App WPF; se conserva un único ejecutable portable y la bandeja. No es aún un binario independiente ni se ha medido RAM. Copia asistida de hasta 50 archivos con vista previa y autorización agrupada; retiro de originales sigue siendo individual. Un fallo detiene el lote y conserva las copias ya verificadas. Validación Windows pendiente.

### Bloque 2 — observación local inicial
Se registra únicamente la última observación de ventana activa atribuible de forma inequívoca al directorio declarado de un programa. Muestreo cada 30 segundos fuera de perfiles silenciosos; sin títulos de ventanas, contenido ni frecuencia de uso. Sin evidencia no se clasifica como inactivo. Umbrales preliminares 30/60/90 días desde última observación; no autorizan desinstalación. Aplicaciones portables, directorios compartidos, subdirectorios y sesiones no observadas pueden quedar sin evidencia. Validación pendiente.

### Bloque 2 — reconocimiento y decisiones
Se utiliza DisplayIcon ejecutable como indicio exacto y único, además de la ubicación declarada. Preferencia local reversible de conservar un programa, separada del estado de Guardian para evitar sobrescrituras. Las nuevas instalaciones detectadas indican si su ubicación declarada coincide con C:; no se mueve software. No se atribuyen todavía servicios, tareas ni componentes adicionales. Validación pendiente.

### Bloque 2 — desinstalación oficial y seguimiento
Flujo manual autorizado: registrar identidad actual del programa, abrir aplicaciones instaladas de Windows, confirmar allí la desinstalación, comprobar posteriormente el inventario y la carpeta declarada. No ejecutar cadenas de desinstalación del registro ni borrar carpetas. Detectar solapamientos con ubicaciones declaradas de otros programas; ausencia de solapamiento no prueba exclusividad. Pendientes atribución de servicios, tareas, registros, cachés y retiro verificado. Validación pendiente.

### Bloque 2 — detección adicional de residuos
Revisión bajo demanda y cancelable después de comprobar ausencia del inventario. Coincidencia exacta del nombre en AppData Local/Roaming, ProgramData y claves SOFTWARE; referencia inicial a ubicación declarada en Run/RunOnce y servicios. Hasta 200 candidatos, sin eliminación, sin recorrer contenido ni medir bytes. Coincidencias no demuestran propiedad; tareas programadas, cachés específicas y retiro verificado pendientes. Validación Windows pendiente.

### Bloque 2 — tareas y medición acotada
Se consultan tareas programadas por ruta del ejecutable, hasta 100 carpetas y 1000 tareas. Medición lógica de carpetas candidatas con presupuesto global de dos segundos y 2000 entradas por carpeta, sin seguir puntos de reanálisis detectados; medición incompleta se muestra sin valor. No implica espacio recuperable ni propiedad exclusiva. No se autoriza eliminación. Validación pendiente.

### Bloque 2 — retiro limitado autorizado
Primer retiro: únicamente carpeta de instalación vacía, nombre exacto, hija directa de Archivos de programa, sin enlace detectado, sin solapamiento declarado ni entrada instalada. Confirmación explícita, reglas existentes, SafetyGate, exclusión de operaciones y registro previo/posterior. No borra archivos, subcarpetas, servicios ni claves. No demuestra propiedad exclusiva de componentes no vacíos ni garantiza espacio recuperado. Validación pendiente.

### Bloque 2 — inicio de Windows
Inventario nativo bajo demanda de Run de la cuenta actual, copia local previa del comando y tipo de registro, retiro individual autorizado y restauración sin sobrescribir entradas existentes. Guardian se gestiona aparte. No se detienen procesos activos ni se modifican servicios, tareas o inicio de otros usuarios. Impacto real y recomendaciones personalizadas pendientes; validación Windows pendiente.

### Bloque 2 — actualizaciones agrupadas
Se reutiliza la cola existente de WinGet/Store, con selección limitada a filas confirmadas como actualizables antes de la autorización. Comprobación de actividad antes de consultar la cola y antes de cada instalador: FC26, PokeMMO, OBS, batería baja, CPU >=75% o RAM >=85%, o medición no disponible. Se conserva la selección pendiente; no se interrumpe un instalador iniciado. Detección automática periódica y cobertura de otros juegos pendientes. Validación pendiente.

### Bloque 2 — diagnóstico rápido
Captura manual nativa de tres muestras de CPU, RAM y máximo de actividad de C/D; alerta preliminar si las tres superan 85%, lista de ocho procesos por memoria residente, historial de 60 capturas. No atribuye causalidad ni modifica procesos. Comparación manual bajo cargas equivalentes; GPU, temperatura y aprendizaje de resultados pendientes. Validación pendiente.

### Bloque 2 — consolidación inicial
Las nueve compilaciones del bloque finalizaron correctamente en GitHub Actions (hasta 90b00e3). Se añade comparación de capturas consecutivas en puntos porcentuales, sin atribución causal, y aplazamiento de actualizaciones si la actividad de disco medida alcanza 80%. Si el contador no está disponible, siguen aplicándose las otras comprobaciones. Pendientes: pruebas funcionales en el PC, aprendizaje de resultados, GPU/temperaturas, revisión diaria de actualizaciones, atribución y retiro de residuos no vacíos, impacto de inicio. No se considera cierre integral.

### Bloque 2 — aprendizaje explícito e historial
Valoraciones locales por categoría y elemento (útil, no útil, reevaluar), máximo 1000. Primera integración: modificaciones de inicio, consejo visible y restauración existente con autorización. Historial central incorpora estado de inicio, retiro de carpetas y valoraciones. No infiere causalidad, no aplica cambios automáticamente ni generaliza valoraciones a otras optimizaciones. Compilación anterior aprobada; esta pendiente.

### Bloque 2 — consulta diaria de actualizaciones
Opción explícita desactivada por defecto: consulta WinGet de solo inventario una vez por fecha local, con CPU <50%, RAM <80%, disco <50%, sin perfil de juego/grabación ni batería baja. Presupuesto de 20 segundos, intento persistido antes de consultar, sin reintentos ese día, lista parcial de hasta 200 paquetes reconocidos y aviso agrupado. No instala; Store y detección de actividad iniciada durante la consulta pendientes. La consulta puede acceder a Internet y actualizar metadatos de fuente. Validación pendiente.

### Bloque 2 — rendimiento avanzado
Captura rápida incorpora diferencia de tiempo CPU por PID y hora de inicio, normalizada por procesadores lógicos, hasta ocho procesos observables. Consulta detallada opcional reutiliza contadores GPU de Windows y añade zonas térmicas ACPI si existen; no atribuye esas zonas a CPU/GPU ni suma motores gráficos. No añade vigilancia permanente. Las dos compilaciones anteriores aprobadas; esta pendiente.

### Bloque 2 — cierre técnico parcial
Revisión de disco, rutas y reconstrucción de vigilancia pasan detrás del filtro de carga de Guardian. Retiro de carpeta vacía exige registro vigente y segunda comprobación de ruta y contenido; no elimina riesgo de carrera ni habilita retiro recursivo. Historial central incluye desinstalaciones y capturas de rendimiento. La compilación a352983 fue aprobada. Pendientes funcionales: atribución exclusiva de residuos no vacíos, impacto de arranque, aprendizaje transversal y pruebas en PC. No se declara cierre completo.

### Bloque 3 — inicio Gaming
Detección por nombre de FC26, FC26Trial y PokeMMO; identidad PID y hora de inicio. Aviso de detección y autorización explícita de sesión, caduca al terminar el proceso. Guardian ya aplaza análisis por juego independientemente de autorización. No se cambian planes ni prioridades ni se cierran procesos en esta etapa. Bloque 2 último CI aprobado; pruebas físicas y pendientes funcionales siguen abiertos.

### Bloque 3 — aplicaciones secundarias
Lista limitada de aplicaciones interactivas conocidas, con PID, hora de inicio y RAM residente del proceso visible. Cierre normal individual con sesión vigente y confirmación explícita, identidad revalidada y registro de solicitud; no Kill, suspensión, cierre de servicios ni reapertura automática. No garantiza cierre ni memoria recuperada. CI anterior aprobado; nuevo pendiente.

### Bloque 3 — energía y prioridad
Ajustes explícitos opcionales: plan Alto rendimiento existente y prioridad Normal a AboveNormal únicamente del proceso identificado. Registro persistente previo y restauración manual, sin sobrescribir planes externos distintos ni prioridades externas distintas. No crea planes, no usa tiempo real ni cambia afinidad. Recuperación automática, coordinación con perfiles y pruebas físicas pendientes. CI anterior aprobado.

### Bloque 3 — diagnóstico adaptativo inicial
Captura manual de un segundo durante sesión autorizada, CPU global, RAM y actividad disco; recomendaciones por umbrales orientativos, historial local de 60 capturas y comparación por identidad de sesión. Sin enumeración global de procesos, PowerShell ni vigilancia adicional permanente. No mide FPS/GPU ni prueba causalidad; no aplica cambios. CI anterior aprobado. Automatización adaptativa y restauración pendientes.

### Bloque 3 — restauración automática inicial
Consentimiento explícito incluido al aplicar ajustes; registro persistente AutoRestore (registros antiguos false). Guardian comprueba cada minuto incluso pausado, restaura cuando no detecta juegos conocidos y conserva cambios externos distintos. Reintento ante fallo; requiere Guardian activo. No reabre aplicaciones. Coordinación concurrente y validación física pendientes. Solo main para desarrollo; rama histórica desarrollo-v1 sin commits exclusivos, eliminación no disponible por conector.

### Bloque 3 — perfiles por videojuego
Preferencias locales independientes FC26 (incluye Trial) y PokeMMO: energía, prioridad y restauración. Valores iniciales conservadores, selección del perfil de sesión activa, guardado explícito sin aplicar cambios y confirmación separada para aplicar. No hay requisitos de hardware verificados ni perfiles de cierre automático. CI etapas 4 y 5 aprobado. Desarrollo solo main.

### Bloque 3 — panel principal
Inicio con tarjetas de almacenamiento, Guardian, rendimiento y Gaming; datos reales disponibles, fecha de captura histórica, avisos recientes y accesos directos. Sin puntuación inventada ni muestreo CPU continuo. Configuración inicial conservada en sección plegable. Textos de tarjetas seleccionables. Rediseño global y pruebas visuales pendientes. Solo main.

### Bloque 3 — interfaz general
Navegación directa de seis áreas (Guardian y Gaming comparten pantalla); 24 módulos conservados en Más herramientas. Estilos claros comunes para botones y tablas, textos de AddText y estado seleccionables. Copiar resumen recoge texto visible de solo lectura, omite tablas, entradas editables y secciones plegadas. Tablas conservan copia nativa. Umbral inicial del asistente alineado a 25 % y mínimo 10 GiB; seguridad sale del asistente, no se borra su módulo. Pendientes pruebas visuales, selección de todos los textos específicos y CI. Solo main.

### Bloque 3 — asistente de programas
Catálogo en orden original y extras guardados, grupos de cinco, comprobación exacta bajo demanda, instalación mediante cola existente limitada al grupo, avance solo si todos los seleccionados se confirman instalados, omisión explícita, regreso y resumen de sesión. Web/manual abre sitio oficial y no confirma instalación. Centro avanzado conservado, selección de grupo no equivale a autorización. No persiste la página del asistente; cola y resultados existentes sí. Pruebas Windows pendientes. Solo main.

### Bloque 3 — recuperación de preferencias y actualización
Exportación JSON versionada a unidad secundaria verificada, importación explícita y transaccional de preferencias (Guardian desactivado, reglas con rutas actuales verificadas, perfiles, valoraciones y selección del asistente). No restaura estado de ejecución, programas instalados, rutas Windows ni identidad del disco automáticamente; seleccionar unidad y reactivar Guardian por separado. Consulta de GitHub cada seis horas, aplazamiento de instalación por actividad y notas de publicación en confirmación; conserva actualizador previo con hash y rollback limitado. Corrige lectura de nulos persistidos. CI anterior aprobado. Solo main.

### Bloque 3 — integración
Auditoría de 18 decisiones en AUDITORIA-INTEGRACION.md, validación y README actualizados, pruebas aisladas añadidas. Correcciones: conservar plan original en cambios sucesivos, impedir conflicto de perfil con Gaming pendiente, impedir otra autorización cuando quedan ajustes de otra sesión, bloquear actualización si hay restauración Gaming pendiente y preservar selección de programas instalados. No equivale a versión estable; CI y pruebas físicas pendientes. Solo main.

### Perfeccionamiento 1 — Guardian
Inicio mediante tarea autorizada si StartWithWindows, comprobación de argumento exacto; inicio directo solo sin esa preferencia. Telemetría por sesión: promedio CPU normalizado, muestras y pico RAM muestreado. Cadencia 15 s normal/30 s gaming, suspende watchers y contador de disco en quiet para reducir actividad; declara hueco de observación y reanuda al salir. Notificación de juego respeta preferencia y OBS; avisos ordinarios revalidan actividad. No prueba consumo físico, no mide promedio separado por modo, recuperación real y cobertura de archivos durante pausa pendientes. Solo main.

### Perfeccionamiento 2 — activación conjunta Gaming
Una confirmación por sesión incluye juego exacto, energía, prioridad, restauración y cierres normales de candidatos seleccionados (máximo 20). Preferencias conservadoras, lista sin marcar, comprobación de identidad y estado antes de ejecutar. Si falla ajuste de energía/prioridad no se solicitan cierres; el registro de recuperación se conserva. Guardian activo requerido para recuperación automática. No se fuerza cierre ni se reabre apps; no se mide FPS ni se ejecutan ajustes sin consentimiento. CI anterior de integración aprobado; perfeccionamiento 1 pendiente de confirmación al revisar. Solo main.

### Perfeccionamiento 3 — aplicaciones secundarias
Candidatos limitados a nombres admitidos con ventana visible, sugerencias por juego guardadas solo mediante opción explícita, desmarcadas en cada autorización, orden por preferencia y memoria residente. Verificación puntual del PID e inicio tras dos segundos para cierres solicitados; no fuerza ni confirma todos los subprocesos. RAM global antes/después en puntos porcentuales, no atribución causal. Revisión manual de proceso individual. Preferencias incluidas en respaldo con validación. Reapertura y consumo CPU por aplicación pendientes. CI de las dos etapas anteriores aprobado. Solo main.

### Perfeccionamiento 4–6 — residuos, inicio y hábitos
Revisión de carpeta de instalación restante y candidatos previos, suma lógica sin duplicar carpetas anidadas, exploración manual y verificación de registro vigente. No se amplía eliminación permanente a residuos no vacíos por falta de prueba de exclusividad. Inicio: consulta bajo demanda de eventos 100/101 de Windows, tiempos históricos y valoraciones previas; no causalidad ni cobertura universal, cambios siguen limitados a HKCU Run. Hábitos: reutiliza carga existente, muestra por media hora, retención 28 días/1344, sugerencias con mínimo 3 días/4 muestras y 75 % carga baja, no cambia agenda. No se exporta historial de hábitos todavía. CI previo aprobado. Solo main.

### Perfeccionamiento 7–9 — compatibilidad, recuperación y diseño
Requisitos FC26 verificados en EA (2 diciembre 2026): RAM 8/12 GB, espacio 100 GB, referencias CPU/GPU, Windows x64 y DirectX; comparación automática solo RAM, espacio de instalación nueva y familia/arquitectura OS, modelos no clasificados sin benchmark. PokeMMO: referencias oficiales y Java 17+, sin inventar umbral total RAM. Consulta manual nativa. Respaldo incluye hábitos recientes, reglas/excepciones con rutas no válidas quedan deshabilitadas y se informa antes de importar; no reactiva Guardian ni altera rutas Windows. Guardian organizado en seis secciones plegables; resultados de inicio/residuos quedan dentro de su sección. CI 4–6 aprobado, validación física y visual pendiente. Solo main.

### Perfeccionamiento 10 — cierre
Etapas 1–9 CI aprobado. Restauración conserva registro si identidad desconocida y espera juegos/OBS, validación de prioridad restaurada; Guardian vuelve a comprobar actividad entre tareas y libera contador en pausa; reactivar reglas exige revalidación, importación comprueba límites e IDs, inicio filtra avisos según reglas. Documentación y pruebas de aceptación actualizadas. No se declara estable ni se inventan mediciones físicas. Solo main.

### Reestructuración, bloque 1 — coordinación inicial
Reserva de prioridad del usuario mediante lease por cuenta, espera cancelable y limitada de 45 s, Guardian cede entre tareas y durante auditoría de solo lectura (sondeo 500 ms), bloqueo general conservado. Navegación durante operación se aplaza sin cancelar ni destruir la vista; no es navegación libre aún. Botones de mutación usan coordinador, no se ejecutan automáticamente solicitudes vencidas. Instalaciones y upgrades se aplazan antes de iniciar cada instalador con actividad incompatible, no se mata el instalador activo. Diagnósticos de temporales y duplicados bloqueados al inicio con juego/OBS; auditoría manual coopera durante el recorrido. Actualización protege la fase de reinicio. Dashboard reutiliza detección Gaming y carga asistente al expandir. No hay cola persistente universal ni ejecución automática de operaciones destructivas; inventario y telemetría normalizados siguen pendientes. CI del commit anterior aprobado; pruebas nuevas pendientes. Solo main.

### Reestructuración — cierre parcial bloque 1 e inicio bloque 2
Corregido CS0246 de DiagnosticsView (CI 46883098288 falló). Registro persistente de 200 solicitudes con estados y detección de interrupciones bajo reserva de usuario; no reejecuta cambios ni sustituye diarios específicos. Resumen e historial muestran estados. Centralizados nombres de juego/OBS y lectura de reglas por ciclo; reutilización de valoraciones al construir filas. Navegación diferida segura (libre pendiente), no cola universal de ejecución. Bloque 2 iniciado: inventario de hasta 200 candidatos antes de desinstalar, hasta 100 capturas, comparación posterior y advertencia de rutas compartidas; no demuestra exclusividad ni permite borrar residuos no vacíos. Capturas Gaming comparables (3 en 10 min, mínimo 15 s entre primera/última) distinguen presión repetida, sin monitor continuo ni cambios automáticos. Pruebas aisladas añadidas. Solo main.

### Bloque 2 — aprendizaje aplicado a recomendaciones
Política común de recomendaciones opcionales: rechazo explícito de aviso idéntico mediante firma de tipo, evidencia, ruta, destino y tamaño. No oculta alertas críticas, restauraciones ni almacenamiento. Guardian evita reiteración de avisos descartados y el panel Inicio usa el mismo filtro; vista de descartados permite reevaluar mientras el aviso permanezca en historial. No amplía autorizaciones ni aprende por inferencia acciones destructivas. Valoraciones existentes se incluyen en respaldo. Solo main.

### Bloque 2 — residuos recuperables y Gaming adaptativo inicial
Retiro individual de .tmp de más de siete días en carpeta directa AppData local de nombre exacto con evidencia previa, sin coincidencias conocidas de instalaciones compartidas. Límites 100 candidatos/32 MiB por archivo/128 MiB revisados. Copia SHA-256 en unidad secundaria verificada, diario antes de retirar por handle, recuperación sin sobrescribir y copia conservada. No se eliminan carpetas no vacías, registro, servicios, ni se presume exclusividad. Copias parciales conservadas para revisión; permisos originales no garantizados. Gaming optativo por perfil: captura ligera CPU/RAM cada dos minutos en sesión autorizada, sin disco, sin OBS ni usuario esperando; usa histórico y recomendaciones por presión repetida, sin cambios automáticos. No mide FPS ni garantiza metas de consumo. Pruebas previas aprobadas; nuevo CI pendiente. Solo main.

### Reestructuración — bloque 2 recuperación y bloque 3 navegación
CI e47ce9c aprobado (46886258325). Recuperación de temporales admite revisión de estados interrumpidos con copia verificada, exige ausencia confirmada del original, copia a staging sin sobrescribir, revalida volumen/actividad y hash; no se reejecuta automáticamente. Capturas Gaming ligeras y manuales no se mezclan para presión persistente. Seis áreas de navegación con selector contextual; Guardian dividido en métodos independientes, sin construir controles de otras áreas. Programas, rendimiento, Gaming, hábitos y recomendaciones accesibles directamente; se conservan los 24 módulos sin lista técnica global. Navegación diferida durante operaciones, no navegación libre. Prueba de rutas y recuperación añadida; validación visual y física pendiente. Solo main.

### Bloque 3 — simplificación de asistentes y acciones
CI 2cc9e65 aprobado (46886975140). Asistente conserva grupo revisado y selección en una transacción, reinicia posición si cambia catálogo o se importan preferencias; no inicia instalaciones automáticamente. Una acción principal continúa, opciones de comprobar/guardar sin instalar/volver quedan plegadas. Se eliminan siete accesos redundantes de Ajustes, valoración de inicio con selector y un botón, recomendaciones con acción contextual única, confirmación antes de guardar preferencias, revisión de vigencia y deduplicación de reglas/excepciones exactas. Inicio muestra tres avisos, prioriza almacenamiento y restauración pendiente. Navegación continúa diferida durante operaciones. Sin prueba visual física; CI nuevo pendiente. Solo main.

### Bloque 3 — consulta durante operaciones y recuperación central
CI 59fea27 aprobado (46887945532). Durante operaciones la navegación principal abre resúmenes de solo lectura basados en registros, preserva controles y resultados de la operación; al terminar vuelve a la pantalla original. No permite ejecutar herramientas simultáneas ni navega libremente por vistas completas. Prueba del ejecutable recorre seis consultas y comprueba identidad de controles. Recuperación central de traslados, temporales, rutas y accesos a Gaming/inicio; preferencias y respaldos en una pantalla, copia personal única de selección múltiple. Copias por lotes aplazan los restantes si inicia juego/OBS. Pruebas de cancelación/timeout del bloqueo. Eliminado agrupador Guardian obsoleto. Pendientes: mediciones físicas, recuperación completa de programas/registro, pruebas de interrupciones reales y de usabilidad. Solo main.

### Auditoría de cierre de reestructuración
CI base 6e9cde8 aprobado (46900206238). Actualización conserva reserva y bloqueo hasta iniciar ayudante; consulta WinGet de fondo cede ante juego/OBS o usuario y espera terminación de consulta; no mata instaladores. Resumen de disco acotado. Nueva identidad de recomendación de archivo incluye fecha de modificación y destino, independiente de fuente; firmas anteriores preservadas. Hábitos corrigen muestras optimistas con actividad posterior. Notificaciones priorizan avisos críticos. Pruebas añadidas; nuevo CI y aceptación física pendientes. No declarar estable ni completo. Solo main.

### Mejora focalizada — evidencia de residuos y resultados de optimización
CI c4131a0 aprobado (46900889249). Captura previa individual de .tmp/.temp en AppData local de nombre exacto y subcarpeta directa Temp, límite 100/128 MiB/8 s orientativos, revalidación de identidad/volumen/tamaño/fecha/SHA-256 tras desinstalar; registros antiguos sin evidencia individual no permiten retiro nuevo. No amplía a archivos de datos, registro o servicios. Resultado de optimización: comparación manual consecutiva dentro de 30 min, carga equivalente declarada, métrica elegida, umbral orientativo 5 puntos porcentuales, registro local 200, evita duplicar par y métrica, tendencia de últimas diez (mínimo tres). No causalidad ni acciones automáticas, historial local no exportado todavía. Pruebas aisladas; nuevo CI y rendimiento físico pendientes. Solo main.

### Cierre funcional — respaldo, sesiones y telemetría
CI ffc6298 aprobado (46902401978). Respaldo incluye resultados de optimización con validación y deduplicación, importaciones antiguas conservan resultados locales. Gaming registra solicitudes de cierre antes de enviarlas, distingue estado y permite revisión después de sesión; no reabre ejecutables ni documentos automáticamente. Telemetría propia por reposo (CPU/disco <10%, RAM <80%), trabajo, Gaming, multimedia/pausa y mixto/no confirmado; promedio ponderado y pico muestreado, huecos o cambios de modo no atribuidos a modos precisos. Sin nuevos procesos ni temporizadores. Pruebas añadidas; consumo físico y compilación pendientes. Solo main.

### Penúltima intervención — consolidación
Diagnóstico Gaming autorizado por sesión y confirmado en diálogo, no por preferencia guardada de otra sesión; autorización antigua predeterminada sin muestreo. Reutiliza detección OBS dentro del ciclo, comprobaciones críticas conservadas. Cierres pendientes primero y sin ocultar registros antiguos, estado al seleccionar en vez de botones adicionales. Guardian no permite desactivar con restauración Gaming automática pendiente; inicio con Windows no preseleccionado sin preferencia guardada; umbral histórico sin efecto retirado de interfaz, conservado para compatibilidad de respaldo. Pruebas nuevas; CI de base 48d366e en ejecución al inicio. Sin nuevos módulos ni procesos. Pendientes: validación física, reapertura automática no implementada, residuos limitados, equivalencias GPU/CPU y FPS, cola universal. Solo main.

### Candidato de cierre de desarrollo
Guía de primera prueba incluida en el paquete; CI exige su presencia. El servicio Gaming verifica autorización específica del diagnóstico periódico y descarta muestra si comienza OBS. Se añade prueba aislada de autorización. Congelar funcionalidades nuevas y pasar a aceptación física con la publicación exacta aprobada. No declarar estable; pendientes y riesgos explícitos en AUDITORIA-INTEGRACION.md. Solo main.

### Primera prueba física — presentación del resumen y actualizador
Capturas del usuario: C 56,7/118,2 GB libres, D 952,9/953,9 GB libres, Guardian desactivado, RAM 20 %. D identificada como preferida. No valida velocidad ni actualización. Panel compacto: título y selector juntos, márgenes reducidos, cuatro tarjetas en ancho suficiente, unidades y secciones inferiores en dos columnas, acciones en fila, barras rotuladas como ocupado. Estado permanente de actualizador en cabecera: sin comprobar, comprobando, al día, nueva publicación, pendiente o sin verificar; consulta manual sincroniza el aviso. Se conserva chequeo al abrir y cada seis horas, autorización y verificación del paquete. Nueva compilación y validación visual pendientes. Solo main.

### Política D por defecto — primera implementación
Se sustituye la pantalla de instalación por inventario registral de ubicaciones, evidencia declarada/indicio DisplayIcon, ubicación mixta, destino preferido validado, creación autorizada de Programas/Juegos, accesos oficiales de Windows y aceptación local por versión/ruta. Código histórico de instalador no se ejecuta desde la navegación; se mantiene por compatibilidad/pruebas. El objetivo es 40% libre del sistema; lectura de espacio cada minuto (dos en modo quieto), condicionada a coordinador; alerta por pérdida >=2 GiB en 15 min, sin atribución causal. Auditoría manual acotada (12 s orientativos, 750 ms y 1800 entradas por alcance) de metadatos, incluye ocultos, omite enlaces y datos inaccesibles, tamaños lógicos parciales no equivalen a ocupación física ni espacio recuperable. No antivirus; abrir Seguridad de Windows. No traslado global de AppData, ProgramData, temporales ni ejecutables, ni cambio de rutas del registro. Aún no hay adaptadores de traslado/configuración por aplicación, atribución de crecimiento por proceso, inventario Store/portables completo ni comparación por carpeta. Actualizador intacto. CI y prueba física pendientes. Solo main.

### Política D por defecto — comparación dirigida de carpetas
Archivos / Almacenamiento incorpora selección de carpeta local del disco del sistema, medición de hijos incluidos ocultos (100 elementos, 12.000 entradas, 2.500/900 ms por hijo, 8 s aproximados), sin abrir contenidos ni seguir enlaces. Historial máximo 24 capturas con identidad de volumen y método. Solo compara filas completas con la misma ruta en dos listados completos, no considera inexistencia previa como cero. Asociación únicamente por carpeta declarada de instalación inequívoca que contiene la ruta medida; no prueba causalidad ni propiedad. Programas permite medir carpeta declarada en C y abrir revisión de datos/cachés. Inicio muestra último aviso de crecimiento. Se conservan Guardian y actualizador; no agrega escaneos pesados en segundo plano. Falta atribución de escrituras por proceso y adaptadores específicos de configuración. CI y validación física pendientes.

### Política D por defecto — destinos específicos
Programas incorpora guías de EA/FC26, Steam, OBS, VS Code portable, npm y pip. Referencias oficiales embebidas en catálogo; EA/Steam/OBS/VS Code son acciones guiadas, no automatizadas. Solo npm/pip reutilizan la modificación reversible de variables de usuario; no se mueve contenido previo. Preparación de carpeta bajo volumen preferido verificado con autorización, registro de observación declarada por el usuario con identidad de volumen y ruta real, conservado mediante feedback y respaldo de preferencias. No certifica uso actual ni impide escrituras en C. Otros programas usan revisión manual; faltan adaptadores específicos y reubicación efectiva automatizada. CI/prueba física pendientes; actualizador intacto; solo main.

### Política D por defecto — cachés y temporales específicos
Archivos / Cachés pasa a selección individual: npm, pip, uv, NuGet HTTP y NuGet Scratch. Variables de usuario documentadas por fabricantes; requiere autorización, cierre previo de herramientas, volumen verificado, conserva contenido anterior y recuperación mediante whitelist. No modifica TEMP/TMP global, paquetes NuGet ni perfil. Medición acotada de rutas conocidas y destinos preparados (12 s global, 1,2 s/2500 entradas por ruta, aproximados), señala interrupciones, no limpia. Guardian observa cambios de nuevas variables sin análisis pesado. Guías incluyen uv y HTTP; scratch solo desde Cachés con advertencia específica de coordinación de procesos. No se impone ACL nueva: comprobar que el destino es privado antes de usar; no certifica configuración efectiva. Referencias: https://docs.astral.sh/uv/concepts/cache/ y https://learn.microsoft.com/en-us/nuget/consume-packages/managing-the-global-packages-and-cache-folders. CI y aceptación física pendientes; solo main.

### Política D por defecto — observación de cambios y revisión de seguridad
Nueva referencia superficial para raíz del sistema, AppData Local/Roaming, ProgramData y Temp si pertenecen al disco del sistema. Compara solo referencias completas, misma identidad y alcance, hasta siete días de antigüedad. Detecta carpetas nuevas, nuevos elementos ocultos/enlaces, cambios de atributo y acumulación de 30 elementos inmediatos; no atribuye causa ni malware. Dos segundos y 400 elementos por alcance, límites aproximados; sin recursión, sin abrir contenidos ni seguir enlaces. Conserva referencia anterior en lecturas parciales, limita hallazgos, primera lectura no alerta. Guardian intenta una revisión diaria solo con baja carga y cede a operación prioritaria/Gaming. Revisión manual y acceso a Seguridad de Windows en Archivos/Almacenamiento y recomendaciones. No inicia análisis antivirus automáticamente, no mueve ni elimina elementos, no crea exclusiones. Actualizador preservado. CI y aceptación física pendientes; solo main.

### Política D por defecto — referencias autorizadas y verificación
Se corrigen importaciones WindowsQuery y Brushes de la etapa de anomalías. Nuevo seguimiento de seis carpetas personales y cinco variables de usuario mediante referencias explícitas (identidad de volumen, ruta fija, fecha y valoración local); exportación/importación ya conserva feedback, no aplica cambios ni acredita vigencia. Captura referencias al verificar carpetas o configurar cachés autorizadas; restaurar desactiva la referencia, y el usuario puede registrar o dejar de vigilar desde Programas. Guardian compara en su ciclo de rutas; alertas de desviación no descartables mientras haya referencia. No reconfigura automáticamente, no demuestra uso efectivo de procesos, no atribuye causalidad ni verifica automáticamente los destinos guiados. Validación automatizada pendiente, actualizador conservado, solo main.

### Cierre de integración de política de almacenamiento
Ver AUDITORIA-INTEGRACION.md y sección vigente de VALIDACION.md. Se revisan rutas, referencias, diarios, navegación y documentación; CI del cierre y aceptación física pendientes. Solo main. No declarar estable.

### Actualizador fijo en cabecera
Se mueve el único botón de estado de actualización desde la barra de navegación a la esquina derecha de la cabecera fija, fuera del contenido desplazable. Se conserva la comprobación al abrir y cada seis horas, acceso manual y actualización autorizada. La prueba de navegación exige que el botón permanezca en la cabecera durante todos los módulos y vistas de operación. CI y comprobación visual física pendientes. Solo main.

### Distribución instalable y EXE directo
Inno Setup por usuario, español, D preferida si fija NTFS y espacio, selección explícita de carpeta nueva/vacía, acceso Inicio y escritorio opcional, desinstalación registrada sin borrar datos ajenos. Bloquea instalación si hay ConfigMiPC activo o instalación registrada, y desinstalación si Guardian habilitado o Gaming pendiente; no cierra procesos a la fuerza. EXE directo idéntico al del ZIP y Setup; actualizador sigue verificando ZIP exacto y reemplaza solo EXE en carpeta escribible; no necesita reinstalar ni cambia registro de versión del instalador. CI añade compilación y prueba silenciosa de instalación, navegación y retiro conservando archivo testigo. LocalAppData y temporales nativos/instalador aún pueden ocupar C; no se migra base de datos en esta intervención. Sin firma digital. CI y aceptación física pendientes; solo main.

# Auditoría de integración — ConfigMiPC
Base revisada: 5556025722178e9711d0df04fe516ea75596f220. Workflow 46874909027 aprobado. Revisión de integración por código y resultados CI, no auditoría línea por línea ni prueba física. El commit de esta auditoría requiere su propio CI.

| Decisión | Estado funcional y brecha |
|---|---|
| 1. Diagnóstico inteligente y autorización | Parcial: reglas y avisos; no razonamiento generalizado. |
| 2. Gaming intensivo autorizado | Parcial: juegos conocidos, cierres normales individuales, energía/prioridad; no optimización agresiva automática ni reapertura. |
| 3. Optimización, no antivirus | Enfoque adoptado; herramientas de seguridad heredadas siguen disponibles como avanzadas. |
| 4. Notificar y diferir durante juego/OBS | Parcial: avisos ordinarios diferidos; aviso de juego inmediato; comprobar tray. |
| 5. Espacio adaptativo | Umbrales 25/20/15/10 % y mínimo 10 GiB; validar utilidad real. |
| 6. C rápido y D archivos | Destino nativo de instalador, D preferida verificada; instaladores pueden elegir otro destino; análisis de acumulaciones parcial. |
| 7. Poco uso por última actividad | Parcial: observación foreground cada 30 s fuera de gaming; no observación no equivale a falta de uso. |
| 8. Revisión diaria ligera | Implementación inicial condicionada a carga; auditoría limitada 10 s, revisar cobertura y consumo. |
| 9. Inicio de Windows | Parcial: HKCU Run, respaldo y restauración; no medición de impacto ni cobertura de todos los orígenes. |
| 10. Actualizaciones agrupadas | WinGet/Store manual, revisión diaria WinGet optativa; cobertura y aplazamiento incompletos. |
| 11. Rendimiento | CPU/RAM/disco, procesos, GPU y zonas térmicas en consulta detallada; no diagnóstico causal o temperatura específica garantizados. |
| 12. Instalaciones nuevas | Inventario periódico con cambios y ubicaciones; no atribución completa de servicios/componentes. |
| 13. Aprendizaje local | Valoraciones y preferencias de uso/juego; no adaptación transversal de hábitos. |
| 14. Diseño | Inicio, seis accesos, copia y grupos de cinco; revisión visual pendiente y textos específicos no seleccionables. |
| 15. Actualizador | GitHub exacto, SHA-256, consentimiento, copia previa y rollback inmediato; no firma digital ni recuperación de fallo tardío. |
| 16. Recuperación tras formato | Respaldo manual selectivo; no recupera automáticamente rutas Windows, programas ni reglas con rutas inexistentes. |
| 17. Computador personal | Preferencias locales y C/D; migración a futuro mediante archivo, revalidar identidad. |
| 18. Historial y reversión | Registro y comparaciones parciales; no reversión universal ni atribución causal. |

## Riesgos prioritarios pendientes
1. Medir consumo real Guardian y comprobar inicio/recuperación por tarea programada. Sigue siendo un proceso del mismo ejecutable sin inicializar WPF, no binario independiente.
2. Validar FC26, PokeMMO, OBS, permisos y antitrampas; no garantizar FPS.
3. Completar manejo de aplicaciones secundarias y perfiles de cierre, optimización adaptativa, requisitos de hardware.
4. Completar análisis de residuos exclusivos no vacíos, servicios y tareas; no borrar por coincidencia de nombre.
5. Recuperación de preferencias más flexible (rutas faltantes) y prueba de reinstalación sin formatear disco real.
6. Firma del ejecutable, recuperación de actualización tardía, prueba de experiencia y accesibilidad. No declarar versión estable.

## Control de ramas
Cambios directos a main. Rama histórica desarrollo-v1 sin commits exclusivos según comparación previa; no se eliminó porque el conector carece de esa operación. Verificar en GitHub antes de borrar.

## Cierre de perfeccionamiento (base 9f440827947db22569e24907e07566ea68b52529)
CI de las etapas 1–9 aprobado, último workflow 46879607577. Revisión focalizada de integración, no auditoría exhaustiva línea por línea. Las diez etapas están abordadas, no equivalen a 100 % de requisitos. Gaming ahora permite autorización conjunta, sugerencias por juego y verificación puntual de cierres; sigue sin reapertura ni adaptación continua durante la partida. Guardian suspende vigilancia en Gaming/OBS, registra CPU media de sesión y pico RAM muestreado; no medidos en equipo físico. Hábitos de 28 días y horarios orientativos, sin modificar agenda. Residuos: informe lógico y revisión manual, sin retiro de carpetas no vacías; inicio: eventos históricos 100/101 y modificación HKCU Run. Requisitos: RAM, espacio nuevo y arquitectura; CPU/GPU identificados sin equivalencias ni estimaciones FPS. Respaldo manual incorpora hábitos y conserva deshabilitadas reglas inválidas; interfaz agrupada en secciones. Correcciones de cierre: restauración Gaming conserva pendientes si identidad desconocida y difiere durante OBS/juegos conocidos, revalida actividad antes de tareas, reglas reactivadas solo tras validar, umbrales y IDs de importación controlados, avisos del inicio respetan exclusiones. Pruebas nuevas pendientes del commit de cierre. No declarar estable hasta aceptación física.

## Cierre de reestructuración — revisión focalizada
Base 6e9cde8: CI 46900206238 aprobado. Se revisaron coordinación, actualizador, Guardian, avisos, hábitos y consultas. Actualización mantiene lease durante preparación y lanzamiento del ayudante, que espera cierre y adquiere su propio bloqueo antes de sustituir; aún hay entrega entre procesos y no se garantiza éxito si otro proceso obtiene el bloqueo primero. Consulta WinGet de fondo se cancela ante prioridad usuario/juego/OBS, espera salida hasta cinco segundos, registra si no se confirma. No interrumpe instaladores activos. Resumen de archivos agrupa última medición por unidad (máximo 16); recomendaciones de archivos nuevas deduplican por ruta/destino/tamaño/fecha modificación, no por fuente; anteriores conservan firma, pueden reaparecer una vez con evidencia nueva. Hábitos marcan intervalo ocupado si cambia la actividad; no predicen con certeza. Notificación prioriza almacenamiento y restauración. No se certifica ausencia de todas las carreras ni se midió consumo real.

Pendientes explícitos: cola persistente de ejecución universal (solo diario y colas específicas), inventario compartido completo, retiro seguro más allá de temporales acotados, dependencias/registro/servicios, reapertura Gaming, equivalencia CPU/GPU y FPS, aprendizaje de efectividad con comparaciones controladas, UI real y recuperación física. No ampliar operaciones destructivas sin pruebas y evidencia de propiedad. Siguiente prioridad: aceptación en Windows con fixtures y diagnóstico de consumo, antes de más funciones.

## Candidato de cierre de desarrollo
Congelación de alcance: sin módulos nuevos. Los cambios posteriores a c4131a0 incorporan evidencia individual de temporales, comparación de resultados declarados equivalentes, respaldo de aprendizaje, registro de cierres Gaming y telemetría por modo. Se conserva bloqueo entre operaciones, confirmación de cambios y consulta de solo lectura durante una operación. Muestreo ligero exige autorización específica también en el servicio y descarta muestra si empieza OBS. La GUI de Guardian ya no muestra el umbral histórico sin efecto. CI de 48d366e aprobado (46906633819); la compilación de dae2fe9 estaba en ejecución al comenzar la revisión. La publicación candidata exacta exige CI aprobado. Los pendientes enumerados no se declaran completados: propiedad exclusiva de residuos, reapertura automática, FPS, cola universal, rendimiento físico, accesibilidad y recuperación real. Criterios y reporte en PRIMER-USO.md y VALIDACION.md. Tras publicar candidato, corregir incidencias reproducibles antes de ampliar alcance.

## Cierre de integración de la política D por defecto
Revisión de código de inventario, rutas, cachés, referencias, Guardian, navegación y documentación. Compilación conjunta anterior 3b88480 aprobada. Correcciones: evitar duplicar una fila de carpeta si falla guardar referencia; registrar cambios de caché mediante escritura atómica y revalidar unidad, valor y actividad; restauración verifica identidad si está registrada, mantiene compatibilidad con diarios antiguos; preferir inventario más reciente; distinguir cachés y Guardian opcionales en asistente; enlaces de Inicio y documentación sin antiguo instalador; prueba de navegación abre secciones desplegables y exige contenido sin error. El instalador histórico permanece en código no enlazado a navegación, no se ejecuta desde Programas. El nuevo CI no está confirmado al escribir este registro. Faltan pruebas físicas, verificación efectiva de aplicaciones, seguridad de permisos del destino (confirmación del usuario), firma digital, cobertura de Store/portables y atribución de escrituras. Ninguna garantía de cero escrituras en C. Actualizador sin cambios.

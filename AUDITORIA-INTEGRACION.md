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

# Decisiones de ConfigMiPC — corte 4/18

Confirmadas por el usuario (1 diciembre 2026):
1. Inteligencia avanzada: diagnóstico y vigilancia automáticos, aprendizaje local de decisiones; solicitar autorización antes de cambios en archivos, programas o sistema. No crear un producto de seguridad ni protección documental adicional.
2. Gaming agresivo y adaptativo: preguntar al detectar el juego; autorización por sesión para acciones descritas, preservar procesos indispensables, documentos abiertos y antitrampas; restaurar cambios reversibles al salir. No interrumpir partidas con avisos ordinarios.
3. Optimizar C: y aprovechar D: (o unidad secundaria seleccionada). Detectar archivos pesados y acumulaciones, proponer destino y espacio recuperable, preguntar antes de mover. Detectar desinstalaciones y proponer revisión de residuos; no eliminar componentes compartidos ni documentos del usuario.
4. Avisos inmediatos cuando no se juega ni graba; diferir avisos ordinarios durante esas actividades.

Requisitos transversales: Guardian independiente de la ventana, inicio con Windows autorizado, recuperación ante fallos, consumo mínimo. Objetivos de prueba: CPU media <=0,5% normal y <=0,2% jugando; RAM <=50 MB para el motor de fondo. No son mediciones. Preferir eventos, evitar PowerShell recurrente y análisis intensivos durante juegos.

## Estado de implementación de este corte
- Recuperación de arranque de Guardian habilitado al abrir la interfaz.
- Diferimiento de avisos ordinarios durante procesos conocidos de juego/OBS y perfiles manuales correspondientes; aviso pendiente en memoria durante la sesión.
- Detección preliminar de desaparición de entradas de inventario, sin eliminación automática.
- Consulta de procesos conocidos por nombre.
- Pendientes: supervisor independiente, motor ligero separado, autorización y optimización Gaming real, restauración, detección de acumulaciones y traslado interactivo por lotes, análisis verificable de residuos, aprendizaje ampliado, avisos persistentes, pruebas Windows y medición de consumo. No declarar completados.
- Mantener mecanismos de integridad y confirmación existentes.

## Siguiente conversación (sin decidir)
5. Objetivo de espacio libre de C: (50 GB, 30%, o adaptativo).
6. Tratamiento de programas instalados en C: (aviso, reinstalación compatible, o procedimiento adaptativo con autorización).
No decidir ni implementar estas preferencias hasta recibir respuesta.

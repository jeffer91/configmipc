# ConfigMiPC para Windows 11

## Empezar
1. Abre **ConfigMiPC-Setup.exe** y sigue los pasos. Como no tiene firma digital, Windows puede mostrar una advertencia.
2. Abre ConfigMiPC. Se revisa solo; **Optimizar** te enseña la lista de lo que haría y espera tu permiso.
3. Pulsa **Activar** en «Cuidar mi PC en segundo plano» si quieres que vigile y prepare el PC cuando juegas.
4. **Deshacer lo último** devuelve ajustes, programas de inicio y archivos movidos. Los temporales borrados no se recuperan.

El modo juego solo cambia la energía de Windows con el cargador conectado y la devuelve al cerrar el juego. No toca el proceso del juego ni mide FPS. Antes de desinstalar, desactiva el cuidado en segundo plano en Ajustes.

Lo que sigue es información técnica.

## Modalidades de distribución
- ConfigMiPC-Setup.exe: instalador en español por usuario. Propone D:\Programas\ConfigMiPC si D es fija NTFS y tiene espacio; si no, propone una carpeta del usuario, revisa el destino antes de autorizar. Cierra la app, desactiva Guardian y restaura Gaming. Usa una carpeta nueva o vacía. Crea acceso Inicio y escritorio opcional. No activa Guardian, no migra datos. Para actualizar usa el botón fijo; para desinstalar usa Windows, después de desactivar Guardian y restaurar Gaming. Se conservan preferencias y respaldos; las copias de actualización pueden quedar en la carpeta.
- ConfigMiPC.exe: portable directo, conservar nombre exacto, en carpeta local NTFS escribible (preferiblemente D), no requiere extraer ZIP. El runtime puede extraer bibliotecas nativas en TEMP. 
- ZIP: modalidad compatible con lanzador y actualizador existente. Abrir-ConfigMiPC.cmd configura extracción local de bibliotecas.

Comprueba el SHA-256 de cada descarga con su manifiesto correspondiente. No hay firma digital. Los registros siguen en LocalAppData; no se garantiza cero escrituras en C.

## Abrir sin modificar el equipo
1. Descarga ConfigMiPC-win-x64.zip y SHA256-package.txt de la misma publicación de GitHub. Comprueba el hash del ZIP con PowerShell: Get-FileHash .\ConfigMiPC-win-x64.zip -Algorithm SHA256. Compara con el hash publicado.
2. Restaura cualquier ajuste Gaming pendiente y detén Guardian anterior desde su pantalla. Cierra ConfigMiPC. Conserva la versión anterior.
3. Extrae el ZIP completo en una carpeta local nueva, con permisos de escritura. Abre Abrir-ConfigMiPC.cmd. No requiere instalar .NET ni Git. No desactives las protecciones de Windows: el candidato no tiene firma digital. El hash no sustituye una firma.
4. En Inicio confirma qué unidad es de Windows y cuál es el destino secundario preferido. Meta del sistema: 40 % libre. Revisa los seis accesos, copia de texto y selección de herramientas. No habilites retiros ni cambies rutas al principio.

## Primera ronda de aceptación
| Caso | Resultado esperado | Evidencia |
| --- | --- | --- |
| Inicio y navegación | Cinco áreas, controles legibles, texto copiable | Captura y resolución/escalado |
| Archivos | Identifica unidades sin mover nada | Resumen copiado |
| Programas | Inventario de ubicaciones, sin instalador; comprobar rutas y estados | Resultado de detección |
| Almacenamiento | Auditoría acotada, comparación de carpetas y cambios superficiales; sin mover ni borrar | Capturas completas/parciales etiquetadas |
| Destinos | Guías de aplicaciones, seis carpetas y cinco variables; referencias no equivalen a uso real | Estado esperado y actual |
| Operación activa | Consultas de solo lectura, regreso al resultado original | Captura de barra de progreso |
| Guardian | Activación optativa, funciona al cerrar ventana | Estado y telemetría |
| Modo juego | Detecta el juego por su nombre, aplaza mantenimiento, sube la energía y la restaura al cerrarlo | Estado antes/después |
| Respaldo | Exporta preferencias y aprendizaje; importar no ejecuta cambios Windows | Resultado en entorno de prueba |

Mide Guardian 30 minutos en reposo y 30 minutos durante un juego con el Administrador de tareas y Ajustes / Guardian. Objetivos orientativos: CPU promedio normal <=0,5 %, Gaming <=0,2 %, RAM residente <=50 MB. En la prueba automatizada de tres minutos (arranque incluido) usó 0,36 % de CPU y 70 MB. Los intervalos mixtos no se atribuyen a un único modo. No hay mediciones físicas confirmadas.

Para copias, residuos, recuperación, actualización y cambios de inicio, utiliza datos desechables o un entorno aislado. No formatees para probar. Revisa VALIDACION.md en el repositorio para la aceptación completa.

## Límites del candidato
No es una versión estable. No garantiza cero escrituras en C ni que todas las aplicaciones puedan reubicarse. La primera ronda no cambia rutas, no configura variables ni activa Guardian automáticamente. No elimina todos los residuos de programas, no acredita propiedad exclusiva de servicios/registro, no reabre aplicaciones automáticamente, no mide FPS ni certifica CPU/GPU compatibles. La cola general es un diario de solicitudes con bloqueo y colas específicas, no un ejecutor universal persistente. La navegación durante operaciones es de consulta. No garantiza todas las interferencias externas ni el consumo objetivo. La prueba automatizada no sustituye la física.

## Cómo reportar un problema
Indica commit de la publicación, pantalla, acción, resultado esperado, resultado observado, mensajes copiados, si había juego/OBS y si Guardian estaba activo. No compartas rutas personales, credenciales ni archivos privados. Prioriza fallos de pérdida de datos, recuperación, autorización y bloqueo. No incorporar nuevas funciones hasta revisar los resultados de aceptación.

## Instalación y temporales de programas
La publicación nueva incluye ConfigMiPC-Setup.exe (instalador) y ConfigMiPC.exe (ejecutable independiente), además del ZIP portable. Comprueba SHA256-setup.txt o SHA256-exe.txt de la misma publicación. El instalador permite elegir carpeta y crea un acceso en Inicio; el acceso de escritorio es optativo. Cierra la aplicación y desactiva Guardian antes de instalar. No hay firma digital.

En Programas / Instalar y actualizar, marca **Usar unidad secundaria para temporales de instaladores WinGet**. Se propone si hay unidad secundaria guardada. Al confirmar la cola se crean carpetas privadas ConfigMiPC-Temp-* en esa unidad, una por ejecución. Solo se cambian TEMP/TMP del proceso hijo WinGet; la ruta queda en su registro. Si no se puede validar la unidad o sus permisos se detiene la cola. No afecta a Microsoft Store, servicios, procesos elevados independientes ni instaladores que elijan su propia ruta. Los archivos anteriores se conservan. No se eliminan temporales automáticamente; revisa Archivos / Cachés. Desmarcar la opción evita redirigir las siguientes ejecuciones. Comprueba el caso EA app en Windows real: todavía no está verificado que herede el entorno de WinGet.

## Si la ventana no aparece tras instalar
Abre Abrir-ConfigMiPC.cmd desde la carpeta de instalación. Los nuevos accesos directos usan ese lanzador, que configura la extracción de las bibliotecas en .bundle-cache. Si aparece un código de error, anótalo. Si existe %LOCALAPPDATA%\\ConfigMiPC\\startup-error.log, revisa su contenido antes de compartirlo. No borres las preferencias, no desactives las protecciones de Windows y no fuerces el cierre de Guardian si hay restauraciones Gaming pendientes.

## Diagnóstico general visual
En Inicio / Resumen pulsa Ejecutar diagnóstico general. Realiza tres muestras de CPU, RAM y actividad C/D, enumera procesos de mayor consumo y consulta estado físico comunicado por Windows, motor GPU más activo, zonas ACPI, problemas de dispositivos y eventos de hardware/almacenamiento de los últimos siete días. Guarda localmente la última captura; los datos no disponibles se distinguen de un estado normal. La carga alta no prueba una avería. Las consultas avanzadas tienen límite de 40 segundos y se pueden cancelar; no se inicia durante juegos conocidos u OBS. No realiza pruebas de estrés, reparaciones ni cambios de sistema. Los sensores de temperatura pueden no estar disponibles.

## Aprovechamiento del hardware
El diagnóstico general incluye RAM instalada/utilizable, velocidad informada por WMI, núcleos reconocidos, parámetros BCD si se dispone de permiso, máximos del procesador del plan activo con corriente y batería, frecuencia máxima configurada, pantalla principal, preferencias GPU, memoria virtual e interfaz de almacenamiento. Los datos ausentes no significan ausencia de limitaciones. Las tarjetas distinguen restricción configurada de posible mejora. Solo se ofrece una corrección directa: máximo del procesador con corriente inferior a 100%, en el mismo plan activo, con consentimiento, alimentación conectada, registro previo y verificación. Conserva límites de batería, térmicos, eléctricos y del fabricante; puede aumentar ruido y calor. Restaura desde Inicio antes de desinstalar; no modifica el plan si cambió externamente. Las demás opciones se revisan mediante herramientas oficiales. No hace overclocking ni modifica BCD, BIOS, GPU o paginación automáticamente. No certifica mejora de rendimiento ni cubre todas las clases de procesador híbrido.

### Diagnóstico parcial y consumo
Las consultas de Windows entregan resultados independientes y conservan los ya completados si un proveedor excede su plazo. El resumen indica el motivo de falta de datos. Si está instalada la herramienta del controlador NVIDIA en una ruta conocida, se intenta una consulta de uso, temperatura y frecuencia de solo lectura. No se instala ni se inicia un monitor permanente. Las temperaturas CPU pueden seguir no disponibles. Los procesos se agrupan por nombre; sumar memoria residente puede contar páginas compartidas. El estado actual de almacenamiento y Guardian permanece en una sección desplegable para evitar duplicar el diagnóstico guardado.

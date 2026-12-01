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

# ConfigMiPC 1.0 RC4 · Windows 11

Aplicación local para reducir la ocupación del volumen de Windows y aprovechar una unidad secundaria. Versión candidata, no certificada para datos importantes. Código en main; el prototipo PowerShell se conserva como referencia (Iniciar.cmd no abre la nueva aplicación).

## Obtener y ejecutar
1. Abre https://github.com/jeffer91/configmipc/actions y selecciona una ejecución exitosa de main.
2. Descarga el artefacto ConfigMiPC-1.0-rc4-win-x64, extrae su contenido y comprueba SHA256.txt con Get-FileHash de PowerShell.
3. Abre ConfigMiPC.exe desde una carpeta fija, como usuario normal. Es autocontenido para Windows x64; no requiere instalar el SDK de .NET.
4. Si Windows muestra una advertencia por falta de firma, verifica el origen y el hash. No desactives SmartScreen ni Defender.

## Después de reinstalar Windows
Respalda previamente datos y licencias en otro dispositivo. En Inicio abre Configurar todo; selecciona unidad secundaria NTFS, guarda su identidad, revisa estructura y autoriza su creación. Continúa por Descargas, Programas, Caché, Guardian, Respaldos y Seguridad. El asistente no instala programas de golpe, no formatea, no redirige carpetas no vacías y no fuerza aplicaciones a utilizar D. WinGet puede requerir App Installer y permisos del instalador.

## Seguridad y límites
Guardian es optativo. No mueve archivos autónomamente. Retiros permanentes del migrador/limpiador/duplicados bloqueados al abrir la aplicación; solo habilitables durante la sesión para pruebas desde Configuración general, con confirmación adicional por archivo. Respalda primero. Una copia en otra partición no garantiza un respaldo físico independiente. Las configuraciones y registros quedan en LocalAppData/ConfigMiPC; no los subas a GitHub. No hay firma digital ni actualización automática. Algunos módulos son guiados o parciales; consulta DESARROLLO.md y VALIDACION.md.

## Compilar
Requiere SDK .NET 10 en Windows:
- dotnet build src/ConfigMiPC/ConfigMiPC.csproj -c Release
- dotnet run --project tests/ConfigMiPC.SmokeTests/ConfigMiPC.SmokeTests.csproj -c Release
- dotnet publish src/ConfigMiPC/ConfigMiPC.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts

SQLite guarda reglas, estado de Guardian, capturas e historial local. Los JSON anteriores se conservan y se importan cuando no existe el registro correspondiente. Detén Guardian antiguo antes de cambiar de versión; los diarios de traslado y recuperación permanecen independientes.

Guardian conserva la cola de cambios en cada checkpoint, detecta cambios de Descargas y variables npm/pip y genera recordatorios semanales y mensuales. Programas permite listar, actualizar, reparar y desinstalar por ID exacto de WinGet con autorización individual.

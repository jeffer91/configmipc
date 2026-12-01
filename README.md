# ConfigMiPC v0.1 (preliminar)

Aplicacion local para Windows 11. Objetivo: mantener C con al menos 30 GB libres y aprovechar D. Usa Windows PowerShell 5.1 y WinForms incluidos en Windows; no necesita Node.js, Python ni .NET moderno para arrancar.

## Inicio
1. Descarga el ZIP del repositorio y extrae todos los archivos juntos, preferentemente en D.
2. Revisa ConfigMiPC.ps1 e Iniciar.cmd. Ejecuta Iniciar.cmd con doble clic desde tu propia cuenta, no como administrador.
3. Pulsa Diagnostico. En tu PC actual, usa Inventario antes de formatear. El inventario no respalda documentos, licencias ni credenciales.
4. Tras instalar Windows 11 y verificar que D contiene tus datos, utiliza Crear carpetas D y Redirigir carpetas. Solo redirige carpetas personales vacias y no sincronizadas; no mueve ni elimina archivos existentes. Cierra sesion y vuelve a entrar.
5. Selecciona programas, revisa cada instalador y confirma D como ubicacion si es posible. Configurar todo agrupa estas acciones y el monitor.

El lanzador usa ExecutionPolicy Bypass solo para ese proceso; no cambia la politica del sistema. Si WinGet no esta disponible, actualiza App Installer desde Microsoft Store.

## Catalogo
- Brave, Foxit PDF Reader, Visual Studio Code, Git, Node.js LTS, FFmpeg, OBS Studio, GitHub Desktop, Python 3.13, 7-Zip, Telegram: WinGet con ID exacto y destino solicitado D:\ConfigMiPC\Programas. El instalador puede ignorar el destino o requerir permisos. No se garantiza la ubicacion real.
- Word y Excel: accesos a Microsoft 365 web gratuito; requiere cuenta Microsoft e Internet. No instala Office de pago.
- Claude, ChatGPT y WhatsApp: accesos web en D:\ConfigMiPC\Accesos. No son instaladores nativos en esta version.
- PokeMMO y FC 26: enlaces oficiales para instalacion guiada en D:\ConfigMiPC\Juegos. FC 26 requiere la cuenta y plataforma con licencia. No se descarga ni compra el juego automaticamente.

## Seguridad
- No formatea, no elimina datos ni desactiva Defender, actualizaciones, firewall o memoria virtual.
- No modifica Program Files, AppData ni variables TEMP.
- La restauracion de carpetas usa un registro local y solo procede si el destino actual esta vacio.
- Monitor diario a las 09:00: avisa cuando el disco del sistema tiene menos de 30 GB libres, durante la sesion del usuario. No borra archivos. Se puede eliminar desde el Programador de tareas (ConfigMiPC-Disco).
- Accesos a configuraciones de almacenamiento, inicio y graficos de Windows: la configuracion de estas opciones sigue siendo manual.
- Los datos del inventario y registro se guardan localmente en D. No subirlos al repositorio publico.
- D no sustituye un respaldo independiente. Antes de reinstalar Windows, verifica copias de tus datos y claves de recuperacion.

## Estado
Version inicial de codigo fuente, aun no validada en una maquina Windows real. No hay EXE compilado. La interfaz puede quedar ocupada mientras se ejecuta un instalador interactivo. Probar por modulos antes de usar Configurar todo. No es posible garantizar que C nunca se llene: Windows y aplicaciones pueden guardar componentes y caches en C.

## Siguiente
Validacion en Windows 11, comprobacion de ubicaciones reales, configuracion individual de caches, mejoras de interfaz, exportacion/importacion de perfil, instalacion de clientes nativos cuando su instalador lo permita y empaquetado.

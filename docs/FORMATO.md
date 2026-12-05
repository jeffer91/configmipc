# B1.1 — Convenciones de formato

## Alcance

Primera fase de B1.1: introducir .editorconfig y .gitattributes en main sin reformatear el código existente ni modificar comportamiento, identificadores, modelos persistidos, textos, rutas, umbrales o valores de configuración.

B1.0: CI 123 aprobada, referencia publicada RC14 verificada y distribución omitida. El alias base-rc14 y las mediciones físicas siguen pendientes; no se declara cerrada la etapa. Véase LINEA-BASE-RC14.md. Las reglas de formato son preparación no funcional.

## Reglas

- C#: cuatro espacios, llaves en línea nueva, espacios en operadores y comas; UTF-8 y LF.
- XAML, proyectos, XML, YAML y JSON: dos espacios, UTF-8 y LF.
- PowerShell: cuatro espacios, LF; conservar la codificación de cada script. En Windows PowerShell 5.1, los scripts con caracteres no ASCII requieren atención al BOM.
- CMD/BAT: CRLF en el directorio de trabajo.
- Archivos binarios: sin conversión de finales de línea.
- Markdown: conservar espacios finales significativos.
- Líneas C# de más de 160 caracteres: revisar manualmente; no envolver automáticamente literales, cadenas verbatim, raw strings, expresiones regulares ni scripts embebidos.

## Secuencia de aplicación

1. Aplicar primero el formateo a una carpeta pequeña, empezando por Core.
2. Desde Windows con SDK .NET 10, restaurar el proyecto y ejecutar dotnet format whitespace con --include limitado a la carpeta o los archivos del lote.
3. Revisar el diff; no aplicar automáticamente dotnet format style a todo el repositorio. Los cambios de estilo que alteren sintaxis requieren revisión individual y equivalencia de comportamiento.
4. Comprobar el mismo lote con dotnet format whitespace y --verify-no-changes.
5. Un commit por lote directamente en main; exigir CI verde antes del siguiente. Mantener la distribución bloqueada.
6. Activar la comprobación de formato por lotes y después global cuando todos los archivos cumplan. No añadir un bloqueo global sobre archivos todavía sin formatear.

No ejecutar git add --renormalize . en este primer commit. Los archivos antiguos conservan sus bytes hasta su lote de revisión; los atributos fijan la política para modificaciones futuras. Revisar especialmente el diff de CMD, PowerShell e instalador antes de modificar dichos archivos.

Ejemplo para el primer lote (desde la raíz, con el SDK y dependencias restaurados):

```powershell
dotnet restore src/ConfigMiPC/ConfigMiPC.csproj
dotnet format whitespace src/ConfigMiPC/ConfigMiPC.csproj --no-restore --include src/ConfigMiPC/Core
dotnet format whitespace src/ConfigMiPC/ConfigMiPC.csproj --no-restore --include src/ConfigMiPC/Core --verify-no-changes
```

Este documento fija la política; los comandos aún no se han ejecutado ni se afirma que el código existente cumpla las reglas.

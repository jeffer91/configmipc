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

## Lotes paralelos (2026-12-05)

Para reducir ciclos, la CI prepara tres lotes simultáneos: Core, Modules e interfaz/pruebas. Cada uno ejecuta el formateador oficial de espacios de .NET, verifica que el formato sea estable y compila/ejecuta las pruebas sobre su checkout temporal. El resultado contiene solo archivos C# modificados y un manifiesto con el commit de origen, blob anterior y SHA-256. No hay pushes automáticos: los cambios se revisan y se incorporan en main tras aprobar la CI.

La preparación de un lote no equivale a aplicarlo al repositorio. Al incorporar los archivos se comprobarán la identidad del blob original, los contenidos y los cambios exclusivamente de formato. Las líneas extensas y el orden de usings se revisarán posteriormente; no se aplica el formateador de estilo sin limitar sus reglas.

## Corrección del checkout inicial

CI 125: build aprobado, tres trabajos de formato detenidos antes de modificar C# por detectar un checkout no limpio. Los dos lanzadores CMD aún tenían CRLF almacenado en los blobs originales. Se normalizan exclusivamente esos dos blobs a LF en el índice; .gitattributes conserva CRLF en el directorio de trabajo. Se mantiene la comprobación de checkout limpio y se amplía su diagnóstico. Los grupos de formato usan el inventario explícito de C# de Git. El resultado debe confirmarse en CI; no se declara formateado ningún lote todavía.

## Validación positiva del formateador

CI 126: los tres trabajos compilaron y pasaron 315 comprobaciones de humo cada uno; el inventario fue de 14 archivos Core, 96 Modules y 29 interfaz/pruebas. No se exportó ningún archivo modificado, resultado incompatible con el formato observado en el código original. Se elimina el filtro de rutas absolutas (causa probable, no confirmada) y se exige una prueba positiva: un archivo C# temporal, deliberadamente sin espacios, debe ser formateado por el SDK. Se formatea el proyecto completo en cada checkout limpio y se aíslan los cambios del grupo antes de compilar y probar. El archivo de control se elimina incluso si falla la ejecución. No se permiten modificaciones fuera de archivos C# versionados; no se escribe en GitHub desde los trabajos. La verificación global del formato se ejecuta antes de aislar el grupo. B1.1 no se considera aplicado hasta incorporar los resultados y validar el conjunto.

## Convergencia del formato

CI 127: build y referencia original aprobados; el archivo positivo de control fue formateado correctamente. La primera pasada del SDK deja cambios adicionales de indentación en siete archivos detectados por --verify-no-changes: HardwareService, ComputerHealth, ContinuousMonitor, PerformanceReview, OperationPreview, ProgramInstallerView y TechnicalReport. Se permite repetir el formateo hasta cuatro veces adicionales cuando la verificación devuelve el código 2 (cambios pendientes), con hasta cinco comprobaciones. Cualquier otro error o falta de convergencia detiene el lote. Los tres trabajos conservan la prueba positiva, aislamiento de archivos, compilación, pruebas y exportación verificable. Ningún archivo C# del candidato de CI 127 se ha incorporado a main.

## Segunda pasada de B1.1: estilo y auditoría de líneas

La siguiente CI añade tres comprobaciones/preparaciones: orden alfabético de directivas using con System primero y grupo separado; eliminación de using no utilizados mediante IDE0005 (sin cambios de comportamiento); e inventario de líneas C# superiores a 160 caracteres. El auditor comienza en modo informativo: publica un JSON con ruta, número de línea y longitud. No se activa el bloqueo hasta corregir manualmente todos los casos. Los lotes de formato prueban el comportamiento del formateador de estilo con un using temporal sin uso y verifican que el resultado quede estable. El código de control se elimina al terminar.

CI 129 aprobada: 138 archivos C# formateados con whitespace; compilación, pruebas, navegación, instalación y desinstalación correctas. Pendiente de esta segunda pasada: aplicar orden de usings y retirar imports no utilizados; dividir manualmente las líneas largas; activar el verificador global de formato. B1.1 no está cerrada todavía.

# B1.2 — Separación del núcleo (primer lote)

Base: b62fb9714de013ef8a38120642a1ac21a894bf4e; CI 145 aprobada. B1.0 mantiene pendientes las mediciones físicas y el alias de recuperación. B1.1 mantiene 360 líneas extensas pendientes; no se declara cerrada.

## Dependencias

- ConfigMiPC (WPF/WinForms) referencia ConfigMiPC.Core.
- ConfigMiPC.Core (net10.0-windows) referencia Microsoft.Data.Sqlite 10.0.14; no referencia al ejecutable ni a bibliotecas gráficas.
- ConfigMiPC.SmokeTests referencia ambos proyectos. Los miembros internos se conservan mediante InternalsVisibleTo para la aplicación y las pruebas.
- La referencia SQLite original permanece temporalmente en el ejecutable.

## Primer lote

Se conservan los blobs originales y espacios de nombres:
- src/ConfigMiPC/Core/LocalDatabase.cs → src/ConfigMiPC.Core/Data/LocalDatabase.cs
- src/ConfigMiPC/Core/OperationJournal.cs → src/ConfigMiPC.Core/Concurrency/OperationJournal.cs
- src/ConfigMiPC/Core/OperationGate.cs → src/ConfigMiPC.Core/Concurrency/OperationGate.cs
- src/ConfigMiPC/Core/OperationCoordinator.cs → src/ConfigMiPC.Core/Concurrency/OperationCoordinator.cs
- src/ConfigMiPC/Core/SafetyGate.cs → src/ConfigMiPC.Core/Concurrency/SafetyGate.cs
- src/ConfigMiPC/Core/WizardProgress.cs → src/ConfigMiPC.Core/Data/WizardProgress.cs
- src/ConfigMiPC/Core/WindowsQuery.cs → src/ConfigMiPC.Core/Platform/WindowsQuery.cs

Se preservan SQL, persistencia, bloqueos, nombres, textos, umbrales y operaciones. Se añaden tres comprobaciones de arquitectura; el trabajo de formato incluye el nuevo proyecto.

## Pendientes

Desacoplar VolumeService, PreferredPaths, catálogo y módulos acoplados a la interfaz. Sustituir dependencias WinForms de servicios técnicos, separar motor Guardian y bandeja, migrar servicios restantes y validar distribución autocontenida. La publicación sigue pausada.

## Segundo lote de migración — persistencia, plataforma y navegación

CI 146 aprobada antes de este commit. Se trasladan seis archivos existentes, preservando los blobs Git originales y sus namespaces:

- Data: PreferenceStore.
- Platform: PreferredPaths, VolumeService y MigrationNative.
- Navigation: ModuleDefinition y NavigationLayout.

MigrationNative se mantiene en el namespace ConfigMiPC.Modules para no modificar consumidores. ModuleCatalog y AssemblyInfo permanecen en el proyecto de la aplicación: el primero depende de Module01–Module24 y el segundo mantiene InternalsVisibleTo del ensamblado existente. No se cambia lógica ni formato de datos. El siguiente paso de migración se ejecuta solo después de CI verde.

## Tercer lote — seis tareas de plataforma y catálogo

CI 147 aprobada. Este lote:
1. Añade NativePowerStatus en Platform, una consulta de solo lectura a GetSystemPowerStatus.
2. Sustituye SystemInformation.PowerStatus en ComputerHealth, ContinuousMonitor, PerformanceService y PowerLimitReview.
3. Traslada PowerPlatform.cs al núcleo sin editar su blob.
4. Traslada ModuleCatalog y las 24 definiciones ModuleNN a Catalog, preservando blobs, namespaces, títulos, descripciones e IDs.
5. Añade seis comprobaciones de arquitectura y energía.
6. Incorpora compilación explícita del proyecto Core de manera independiente en CI.

Se mantiene la conversión histórica de BatteryLifePercent: WinForms limita a 1 los valores superiores a 100, incluido el código desconocido 255. Es una limitación heredada, no una prueba de que la batería esté cargada; no se modifica la política de datos faltantes en B1.2. Se conserva la consulta por propiedad y el umbral de 20 % de RC14. Referencias: https://source.dot.net/System.Windows.Forms/System/Windows/Forms/PowerStatus.cs.html y https://learn.microsoft.com/windows/win32/api/winbase/ns-winbase-system_power_status .

El motor Guardian y su bandeja aún no se separan en este lote. Se revisará el hilo de sincronización, la cancelación y la exclusión mutua antes de trasladar los demás servicios. No se publican versiones nuevas.

## Cuarto lote — seis servicios sin dependencias de interfaz

CI 148 aprobada antes del lote. Se trasladan los seis archivos conservando sus blobs originales y el namespace ConfigMiPC.Modules:
- Platform: HardwareService, NativeHardware, SetupService, StartupService y SecurityService.
- Data: StorageHistory.

NativeHardware consume VolumeService, ya migrado; HardwareService y NativeHardware se trasladan juntos porque el segundo utiliza HardwareService.ProgressInfo. SetupService utiliza PreferredPaths y MigrationNative ya migrados. StorageHistory usa LocalDatabase y VolumeService. SecurityService y StartupService usan WindowsQuery. Se añaden los seis tipos a la comprobación de identidad del ensamblado Core. No se modifica lógica, consultas PowerShell, valores, rutas ni persistencia.

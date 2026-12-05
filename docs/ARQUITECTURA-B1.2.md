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

## Cuarto lote corregido — seis servicios independientes

La CI 149 detectó que SetupService depende de LocalHistory, que todavía pertenece a la aplicación. Se revirtió el lote completo (3b176a5) y la CI 150 confirmó la restauración del estado aprobado.

Tras verificar las referencias de cada archivo, este lote traslada:
- Platform: HardwareService, NativeHardware, SecurityService, StartupService y DriverService.
- Data: StorageHistory.

Se preservan los seis blobs Git originales y los namespaces. NativeHardware depende de HardwareService y VolumeService (ya en Core); StorageHistory depende de LocalDatabase y VolumeService; las tres consultas del sistema utilizan WindowsQuery. HardwareService solo utiliza bibliotecas estándar. SetupService permanece en la aplicación hasta resolver LocalHistory y sus dependencias de historial, migración, Gaming y recuperación. Se añade una comprobación de identidad de ensamblado de los seis servicios. No se modifica la lógica ni se publica una versión.

La separación de GuardianEngine/GuardianTray y la migración de los restantes servicios requieren revisar sus dependencias como conjunto, no crear referencias inversas a la interfaz.

## Quinto lote — seis servicios de Guardian y diagnóstico

CI 151 aprobada. Se trasladan los seis blobs originales, sin cambiar nombres ni contenido:
- Guardian: GuardianHabits, GuardianTelemetry.
- Data: OptimizationFeedback.
- Platform: StartupImpact, DiskActivityProbe, GpuEngineProbe.

GuardianHabits y GuardianTelemetry solo utilizan bibliotecas estándar. OptimizationFeedback depende de LocalDatabase y StartupImpact de WindowsQuery, ambos ya en Core. Los dos probes usan PDH/DXGI mediante P/Invoke y no dependen de clases del frontend. Se añade una comprobación de ensamblado para los seis tipos. No se cambian las mediciones, umbrales, política de valores ausentes ni persistencia.

### Preparación de la migración restante

LocalHistory.Add escribe mediante LocalDatabase, pero LocalHistory.Read agrega datos de MigrationService, CleanupService, GuardianStore, UninstallReview, PerformanceReview, StartupReview, ResidueRecovery, ResidueRetirement, GamingClosureJournal, OptimizationOutcome y OptimizationFeedback. Por eso SetupService no debe migrarse aisladamente mientras LocalHistory siga en la aplicación. El siguiente trabajo debe identificar el conjunto cerrado de dependencias o separar el escritor de la agregación de historial sin modificar los registros.

GuardianHost mantiene el mutex de instancia, el estado, los watchers, el indicador running/disposed, las notificaciones y un Forms.Timer. EntryPoint establece WindowsFormsSynchronizationContext antes de arrancarlo. La separación debe conservar el mismo hilo propietario del mutex y la serialización de ciclos, el primer ciclo inmediato, los intervalos 10/15/30 segundos, la cancelación y el guardado al cerrar. No se debe sustituir directamente por un temporizador que ejecute ciclos concurrentes en el ThreadPool. Se mantiene la bandeja en el frontend y se extraerá la lógica con interfaces de notificación/temporización, sin dependencias gráficas en Core.

UpdateService obtiene actualmente AssemblyInformationalVersionAttribute mediante Assembly.GetExecutingAssembly(). Al trasladarlo se debe preservar la identidad de versión/commit del ejecutable, no la de la biblioteca. PortableUpdater y GuardianStore usan Environment.ProcessPath; se conservan sus contratos externos.

No se considera cerrada B1.2 hasta migrar los servicios restantes, separar el motor y validar --guardian y la distribución autocontenida. La publicación continúa pausada.

## Sexto lote — configuración, historial, identidad y bandeja

CI 152 aprobada antes del commit.

1. StartupReview se traslada a Platform con su blob intacto; conserva operaciones de registro y respaldos.
2. HistoryItem conserva el namespace y sus propiedades. HistoryWriter, en Data, escribe el mismo evento con la misma fecha y LocalDatabase.Default.
3. LocalHistory.Add delega en HistoryWriter. LocalHistory.Read y Changes conservan sus agregaciones originales en el ejecutable.
4. SetupService se traslada a Core/Features/Inicio, cambiando exclusivamente la llamada de escritura al nuevo HistoryWriter. El error de dependencia de la CI 149 queda abordado sin referencias inversas.
5. ExecutableIdentity extrae el mismo sufijo SHA mediante la expresión regular histórica. UpdateService mantiene Assembly.GetExecutingAssembly() mientras siga en el ejecutable y usa el nuevo analizador. El traslado completo del actualizador queda pendiente de sus dependencias BackupService y CleanupService.
6. GuardianTray se extrae a la carpeta GuardianTray del ejecutable. Conserva icono, textos del menú, acciones, mensajes y duración de los avisos. GuardianHost sigue administrando el mutex, la cancelación, el contexto de sincronización y Forms.Timer. No se cambia aún el motor ni el temporizador; la separación definitiva requiere trasladar el conjunto de servicios del que depende.

Pruebas nuevas: persistencia del escritor en SQLite temporal, identidad de ensamblados, bandeja en el frontend y extracción de commit válida/inválida. No se prueba una modificación del registro ni se activa Guardian en la máquina del usuario. Publicación pausada hasta el cierre de B2.

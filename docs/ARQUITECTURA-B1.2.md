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

## Séptimo lote — migración conjunta por seis grupos funcionales

CI 153 aprobada antes de este commit. La revisión de los 56 archivos restantes identificó tres que requieren modificaciones específicas antes de migrar: GuardianHost (Forms.Timer y GuardianTray), UpdateService (identidad del ensamblado ejecutable) y PortableUpdater (depende de UpdateService). Los otros 53 se trasladan juntos para conservar el conjunto de dependencias cruzadas de LocalHistory, reglas, Gaming, rendimiento, optimización, almacenamiento, programas y restauración. No se cambia ningún blob ni namespace de los 53 archivos.

- Features/Archivos: 11 archivos.
- Guardian: 6 archivos.
- Features/Ajustes: 5 archivos.
- Features/Programas: 12 archivos.
- Features/Rendimiento: 10 archivos.
- Features/Gaming: 9 archivos.

Inventario exacto:

- src/ConfigMiPC/Modules/04_almacenamiento/FolderGrowthReview.cs → src/ConfigMiPC.Core/Features/Archivos/FolderGrowthReview.cs (edfe3f1a5705)
- src/ConfigMiPC/Modules/04_almacenamiento/StorageAnomalies.cs → src/ConfigMiPC.Core/Features/Archivos/StorageAnomalies.cs (049c3c05b7ee)
- src/ConfigMiPC/Modules/04_almacenamiento/SystemStorageReview.cs → src/ConfigMiPC.Core/Features/Archivos/SystemStorageReview.cs (930205c7a8c4)
- src/ConfigMiPC/Modules/05_guardian/GuardianEvents.cs → src/ConfigMiPC.Core/Guardian/GuardianEvents.cs (424777f6791c)
- src/ConfigMiPC/Modules/05_guardian/GuardianInventory.cs → src/ConfigMiPC.Core/Guardian/GuardianInventory.cs (5b648b08ce94)
- src/ConfigMiPC/Modules/05_guardian/GuardianStore.cs → src/ConfigMiPC.Core/Guardian/GuardianStore.cs (910a4ccb1e58)
- src/ConfigMiPC/Modules/05_guardian/GuardianUsage.cs → src/ConfigMiPC.Core/Guardian/GuardianUsage.cs (727756c5171e)
- src/ConfigMiPC/Modules/05_guardian/RecommendationPolicy.cs → src/ConfigMiPC.Core/Guardian/RecommendationPolicy.cs (dbb823569074)
- src/ConfigMiPC/Modules/05_guardian/UsagePreferences.cs → src/ConfigMiPC.Core/Guardian/UsagePreferences.cs (70b3c4c68cd8)
- src/ConfigMiPC/Modules/06_auditoria/AuditService.cs → src/ConfigMiPC.Core/Features/Archivos/AuditService.cs (d56c8fdffea4)
- src/ConfigMiPC/Modules/07_migrador/MigrationService.cs → src/ConfigMiPC.Core/Features/Archivos/MigrationService.cs (70428d399e50)
- src/ConfigMiPC/Modules/08_reglas/RuleStore.cs → src/ConfigMiPC.Core/Features/Ajustes/RuleStore.cs (e686453ec15b)
- src/ConfigMiPC/Modules/10_programas/ApplicationDestinations.cs → src/ConfigMiPC.Core/Features/Programas/ApplicationDestinations.cs (5a61290e54dc)
- src/ConfigMiPC/Modules/10_programas/DestinationVerification.cs → src/ConfigMiPC.Core/Features/Programas/DestinationVerification.cs (ff5d976e8a0c)
- src/ConfigMiPC/Modules/10_programas/PackageCenter.cs → src/ConfigMiPC.Core/Features/Programas/PackageCenter.cs (f97bb286a8d1)
- src/ConfigMiPC/Modules/10_programas/ProgramLocations.cs → src/ConfigMiPC.Core/Features/Programas/ProgramLocations.cs (cac6ee886261)
- src/ConfigMiPC/Modules/10_programas/ProgramService.cs → src/ConfigMiPC.Core/Features/Programas/ProgramService.cs (58edb005d69b)
- src/ConfigMiPC/Modules/10_programas/ResidueEvidence.cs → src/ConfigMiPC.Core/Features/Programas/ResidueEvidence.cs (511e26d907ca)
- src/ConfigMiPC/Modules/10_programas/ResidueRecovery.cs → src/ConfigMiPC.Core/Features/Programas/ResidueRecovery.cs (fa2b4fbf0afb)
- src/ConfigMiPC/Modules/10_programas/ResidueReport.cs → src/ConfigMiPC.Core/Features/Programas/ResidueReport.cs (5e905204cf0c)
- src/ConfigMiPC/Modules/10_programas/ResidueRetirement.cs → src/ConfigMiPC.Core/Features/Programas/ResidueRetirement.cs (8e5d1413e766)
- src/ConfigMiPC/Modules/10_programas/ResidueReview.cs → src/ConfigMiPC.Core/Features/Programas/ResidueReview.cs (9573f3ddfd34)
- src/ConfigMiPC/Modules/10_programas/UninstallReview.cs → src/ConfigMiPC.Core/Features/Programas/UninstallReview.cs (6877175a2f0f)
- src/ConfigMiPC/Modules/10_programas/UpdateActivityGate.cs → src/ConfigMiPC.Core/Features/Programas/UpdateActivityGate.cs (719e1cada953)
- src/ConfigMiPC/Modules/11_descargas/DownloadService.cs → src/ConfigMiPC.Core/Features/Archivos/DownloadService.cs (1653429c4a8b)
- src/ConfigMiPC/Modules/12_cache/CacheInventory.cs → src/ConfigMiPC.Core/Features/Archivos/CacheInventory.cs (cfb94125029a)
- src/ConfigMiPC/Modules/12_cache/CacheService.cs → src/ConfigMiPC.Core/Features/Archivos/CacheService.cs (a08ac80b50cd)
- src/ConfigMiPC/Modules/12_cache/InstallerTemporary.cs → src/ConfigMiPC.Core/Features/Archivos/InstallerTemporary.cs (3c13dda86d60)
- src/ConfigMiPC/Modules/13_limpieza/CleanupService.cs → src/ConfigMiPC.Core/Features/Archivos/CleanupService.cs (09fe17b562a6)
- src/ConfigMiPC/Modules/14_duplicados/DuplicateService.cs → src/ConfigMiPC.Core/Features/Archivos/DuplicateService.cs (8976bb41e8af)
- src/ConfigMiPC/Modules/15_rendimiento/ComputerHealth.cs → src/ConfigMiPC.Core/Features/Rendimiento/ComputerHealth.cs (ac755f11d7b2)
- src/ConfigMiPC/Modules/15_rendimiento/ContinuousMonitor.cs → src/ConfigMiPC.Core/Features/Rendimiento/ContinuousMonitor.cs (006bc56ab059)
- src/ConfigMiPC/Modules/15_rendimiento/DiagnosticProviders.cs → src/ConfigMiPC.Core/Features/Rendimiento/DiagnosticProviders.cs (52279c12cab9)
- src/ConfigMiPC/Modules/15_rendimiento/HardwareLimits.cs → src/ConfigMiPC.Core/Features/Rendimiento/HardwareLimits.cs (6787bacea991)
- src/ConfigMiPC/Modules/15_rendimiento/OptimizationEngine.cs → src/ConfigMiPC.Core/Features/Rendimiento/OptimizationEngine.cs (b38e9662073e)
- src/ConfigMiPC/Modules/15_rendimiento/OptimizationOutcome.cs → src/ConfigMiPC.Core/Features/Rendimiento/OptimizationOutcome.cs (0ff2c43cdb2f)
- src/ConfigMiPC/Modules/15_rendimiento/OptimizationRuntime.cs → src/ConfigMiPC.Core/Features/Rendimiento/OptimizationRuntime.cs (1eb35f87733c)
- src/ConfigMiPC/Modules/15_rendimiento/PerformanceReview.cs → src/ConfigMiPC.Core/Features/Rendimiento/PerformanceReview.cs (49ab8c65f0fe)
- src/ConfigMiPC/Modules/15_rendimiento/PerformanceService.cs → src/ConfigMiPC.Core/Features/Rendimiento/PerformanceService.cs (b63a8ed63892)
- src/ConfigMiPC/Modules/15_rendimiento/PowerLimitReview.cs → src/ConfigMiPC.Core/Features/Rendimiento/PowerLimitReview.cs (099cde4f4d2e)
- src/ConfigMiPC/Modules/16_perfiles/GameCompatibility.cs → src/ConfigMiPC.Core/Features/Gaming/GameCompatibility.cs (ad325a7cf0bd)
- src/ConfigMiPC/Modules/16_perfiles/GamingActivation.cs → src/ConfigMiPC.Core/Features/Gaming/GamingActivation.cs (247c14b86aee)
- src/ConfigMiPC/Modules/16_perfiles/GamingApplications.cs → src/ConfigMiPC.Core/Features/Gaming/GamingApplications.cs (6a9be2d0f968)
- src/ConfigMiPC/Modules/16_perfiles/GamingClosureJournal.cs → src/ConfigMiPC.Core/Features/Gaming/GamingClosureJournal.cs (d6afe08113e2)
- src/ConfigMiPC/Modules/16_perfiles/GamingPreferences.cs → src/ConfigMiPC.Core/Features/Gaming/GamingPreferences.cs (a5cdad51aad4)
- src/ConfigMiPC/Modules/16_perfiles/GamingReview.cs → src/ConfigMiPC.Core/Features/Gaming/GamingReview.cs (85b8e54a6a18)
- src/ConfigMiPC/Modules/16_perfiles/GamingSession.cs → src/ConfigMiPC.Core/Features/Gaming/GamingSession.cs (46a52c111126)
- src/ConfigMiPC/Modules/16_perfiles/GamingTuning.cs → src/ConfigMiPC.Core/Features/Gaming/GamingTuning.cs (370dee6a8de5)
- src/ConfigMiPC/Modules/16_perfiles/ProfileService.cs → src/ConfigMiPC.Core/Features/Gaming/ProfileService.cs (886bf0d5ebed)
- src/ConfigMiPC/Modules/20_respaldos/BackupService.cs → src/ConfigMiPC.Core/Features/Ajustes/BackupService.cs (0641a9431c52)
- src/ConfigMiPC/Modules/21_historial/LocalHistory.cs → src/ConfigMiPC.Core/Features/Ajustes/LocalHistory.cs (9a79f6806467)
- src/ConfigMiPC/Modules/22_restauracion/PreferenceArchive.cs → src/ConfigMiPC.Core/Features/Ajustes/PreferenceArchive.cs (fd20c8731fb9)
- src/ConfigMiPC/Modules/22_restauracion/SettingsRecovery.cs → src/ConfigMiPC.Core/Features/Ajustes/SettingsRecovery.cs (a4c859575806)

Se utiliza una sola migración atómica por dependencia, en vez de seis commits que podrían dejar referencias incompletas. Las seis áreas quedan organizadas de forma provisional conforme a la arquitectura destino; B1.3 aún requiere fachadas, revisión final de áreas y namespaces. Se amplía la prueba de arquitectura para seis tipos representativos. La prueba de compatibilidad busca HardwareReview en el ejecutable y en el ensamblado de GuardianSettings; los contratos externos recorren ambos proyectos. La CI mantiene el lote Modules con los tres archivos restantes. No se cambia la política de distribución ni el comportamiento de las operaciones. Queda pendiente verificar CI, separar GuardianEngine y trasladar el actualizador conservando identidad de versión/commit del ejecutable.

## Octavo lote — cierre técnico de la extracción B1.2 (pendiente de CI)

CI 154 aprobada. El motor GuardianEngine se traslada a Core/Guardian, con contrato IGuardianTray y GuardianCycleTimer basado en System.Threading.Timer. El temporizador publica al contexto propietario, agrupa callbacks pendientes y conserva el guard running/disposed, el primer ciclo inmediato, intervalos 10/15/30 s, cancelación y mutex. La bandeja implementa el contrato sin pasar tipos gráficos al núcleo. EntryPoint mantiene el contexto WinForms; los métodos que muestran diálogos WPF se aíslan para no cargarlos en el arranque Guardian.

UpdateService y PortableUpdater pasan a Core/Updates; el primero consulta Assembly.GetEntryAssembly() para mantener el commit del ejecutable, el segundo mantiene el blob original. Se añade ConfigMiPC.slnx con ambos proyectos y pruebas. No quedan servicios en Modules del ejecutable; el lote de formato vacío se admite explícitamente, sin desactivar los otros grupos.

CI añade la prueba real del ejecutable publicado con --guardian --verify-guardian, únicamente con un fixture pausado y sin inicio automático, dentro del runner desechable, con restauración de su carpeta de datos. Se exige un heartbeat de la sesión y ausencia de ensamblados WPF cargados; se mantienen pruebas single-file y del instalador. El modo auxiliar se niega a arrancar si Guardian no está habilitado y pausado. Los tests comprueban además cola, hilo propietario, intervalo y descarte tras Dispose.

B1.2 se podrá cerrar cuando se confirme CI verde con estas comprobaciones. B1.0 mantiene sus mediciones físicas y alias de recuperación pendientes. B1.1: CI 154 registra 359 líneas largas (máximo 476) y 50 archivos con modificaciones de formato propuestas en Core; una auditoría verde no equivale a su cierre. No se modifica la publicación pausada.

## Cierre B1.2 y primer lote B1.3

CI 155 aprobada: compilación independiente, contrato de arquitectura, prueba de Guardian pausado sin WPF, single-file, instalación/desinstalación y pruebas de humo. B1.2 queda cerrado técnicamente.

B1.3 añade seis fachadas tipadas (Inicio, Programas, Archivos, Rendimiento, Gaming y Ajustes) en namespaces de área. Las vistas existentes ya consumen al menos un método de cada fachada. Las firmas preservan los métodos y los datos existentes, las operaciones de larga duración conservan Task.Run cuando ya existía, y se exponen cancelación/progreso donde el servicio original los admite. Las fachadas no retornan controles.

OperationRunner extrae de RunDiagnostic la reserva de primer plano, espera del lease, registro de la operación, cancelación y mensajes de resultado. MainWindow conserva presentación, progreso y navegación. El runner mantiene Current/IsActive y el token de la operación; conserva timeout de 45 s, comprobación Gaming al adquirir turno, y liberación de leases incluso si falla el diario. Los tests usan una carpeta y SQLite desechables.

Pendiente de B1.3: completar inventario de métodos de las seis áreas, ajustar namespaces de servicios por carpeta en commits separados y revisar la coordinación de operaciones externas (instalador/actualizador). Las siguientes migraciones de lógica de vistas pertenecen a B1.4. B1.1 y B1.0 mantienen sus criterios pendientes; no se publican releases.

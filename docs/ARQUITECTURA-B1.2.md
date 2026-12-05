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

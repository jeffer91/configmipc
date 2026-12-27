// Controlador mínimo de ConfigMiPC. Hace una sola cosa: cambiar el bit 0 del registro 0x1FC del procesador,
// el que obedece la señal externa de freno (BD PROCHOT). No abre ninguna puerta a otros programas:
// no crea dispositivos ni acepta órdenes. La protección por temperatura del propio procesador sigue activa.
// Lee «Poner» de su clave de servicio (0 = quitar el freno, 1 = volver a ponerlo) y deja «Antes» y «Despues».
#include <ntddk.h>
#include <intrin.h>
#define REGISTRO 0x1FC

static void Salir(PDRIVER_OBJECT driver) { UNREFERENCED_PARAMETER(driver); }

static BOOLEAN EsIntel(void)
{
    int r[4];
    __cpuid(r, 0);
    return r[1] == 0x756e6547 && r[3] == 0x49656e69 && r[2] == 0x6c65746e;
}

NTSTATUS DriverEntry(PDRIVER_OBJECT driver, PUNICODE_STRING clave)
{
    static WCHAR ruta[260];
    ULONG poner = 0, i, total, antes = 0, despues = 0;
    RTL_QUERY_REGISTRY_TABLE tabla[2];
    NTSTATUS estado = STATUS_SUCCESS;
    driver->DriverUnload = Salir;
#ifndef PRUEBA
    if (!EsIntel())
        return STATUS_NOT_SUPPORTED;
#endif
    if (clave->Length >= sizeof(ruta) - sizeof(WCHAR))
        return STATUS_NAME_TOO_LONG;
    RtlCopyMemory(ruta, clave->Buffer, clave->Length);
    RtlZeroMemory(tabla, sizeof(tabla));
    tabla[0].Flags = RTL_QUERY_REGISTRY_DIRECT | RTL_QUERY_REGISTRY_REQUIRED | RTL_QUERY_REGISTRY_TYPECHECK;
    tabla[0].Name = L"Poner";
    tabla[0].EntryContext = &poner;
    tabla[0].DefaultType = (REG_DWORD << RTL_QUERY_REGISTRY_TYPECHECK_SHIFT) | REG_NONE;
    estado = RtlQueryRegistryValues(RTL_REGISTRY_ABSOLUTE, ruta, tabla, NULL, NULL);
    if (!NT_SUCCESS(estado))
        return estado;
    total = KeQueryActiveProcessorCount(NULL);
    for (i = 0; i < total; i++)
    {
        KAFFINITY anterior = KeSetSystemAffinityThreadEx((KAFFINITY)1 << i);
        __try
        {
            unsigned __int64 valor = __readmsr(REGISTRO);
            unsigned __int64 nuevo = poner ? (valor | 1) : (valor & ~1ULL);
            antes |= (ULONG)(valor & 1);
            if (nuevo != valor)
                __writemsr(REGISTRO, nuevo);
            despues |= (ULONG)(__readmsr(REGISTRO) & 1);
        }
        __except (EXCEPTION_EXECUTE_HANDLER) { estado = STATUS_ACCESS_DENIED; }
        KeRevertToUserAffinityThreadEx(anterior);
        if (!NT_SUCCESS(estado))
            return estado;
    }
    RtlWriteRegistryValue(RTL_REGISTRY_ABSOLUTE, ruta, L"Antes", REG_DWORD, &antes, sizeof(antes));
    RtlWriteRegistryValue(RTL_REGISTRY_ABSOLUTE, ruta, L"Despues", REG_DWORD, &despues, sizeof(despues));
    return STATUS_SUCCESS;
}

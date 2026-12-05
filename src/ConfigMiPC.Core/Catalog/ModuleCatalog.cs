using ConfigMiPC.Modules;
namespace ConfigMiPC.Core;

internal static class ModuleCatalog
{
    internal static IReadOnlyList<ModuleDefinition> All
    {
        get;
    } = new ModuleDefinition[]
    {
        Module01.Definition,
        Module02.Definition,
        Module03.Definition,
        Module04.Definition,
        Module05.Definition,
        Module06.Definition,
        Module07.Definition,
        Module08.Definition,
        Module09.Definition,
        Module10.Definition,
        Module11.Definition,
        Module12.Definition,
        Module13.Definition,
        Module14.Definition,
        Module15.Definition,
        Module16.Definition,
        Module17.Definition,
        Module18.Definition,
        Module19.Definition,
        Module20.Definition,
        Module21.Definition,
        Module22.Definition,
        Module23.Definition,
        Module24.Definition
    };
}

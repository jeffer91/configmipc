namespace ConfigMiPC.Core;

public sealed record ModuleDefinition(int Id, string Title, string Scope)
{
    public string Label => $"{Id:00}  {Title}";
}

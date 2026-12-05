using System.IO;
using System.Windows;
using System.Windows.Controls;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    private TextBox RuleInput(string label, string value = "")
    {
        AddText(label);
        var input = new TextBox { Text = value, Margin = new Thickness(0, 0, 0, 10) };
        content.Children.Add(input);
        return input;
    }
    private void RulesView()
    {
        var s = RuleStore.Load();
        AddText("Las reglas recuerdan preferencias explícitas; las excepciones tienen prioridad. No se usa IA externa.");
        var level = new ComboBox { ItemsSource = new[] { "1 · Manual (sin recomendaciones de archivo en segundo plano)", "2 · Asistido", "3 · Inteligente (prioriza reglas)", "4 · Automático (políticas de recomendación; ejecución aún bloqueada)" }, SelectedIndex = s.Level - 1, Margin = new Thickness(0, 0, 0, 8) };
        content.Children.Add(level);
        AddMutationButton("Guardar nivel", () => { RuleStore.Change(x => x with { Level = level.SelectedIndex + 1 }); Render(); });
        AddText("En todos los niveles, el traslado requiere las dos autorizaciones del migrador. No se habilita ejecución automática hasta validar seguridad.");
        var folder = RuleInput("Carpeta exacta de origen");
        var ext = RuleInput("Extensión específica", ".mp4");
        var size = RuleInput("Tamaño mínimo en MB", "100");
        var days = RuleInput("Antigüedad mínima en días", "0");
        var grid = MakeGrid(s.Rules!, [("Carpeta", "Folder"), ("Extensión", "Extension"), ("MB", "MinimumMB"), ("Días", "MinimumAgeDays"), ("Activa", "Enabled"), ("Acción", "Action")]);
        content.Children.Add(grid);
        PersonalRule ReadRule() => RuleStore.NewRule(folder.Text, ext.Text, long.Parse(size.Text), int.Parse(days.Text));
        AddMutationButton("Crear regla", () => { var r = ReadRule(); RuleStore.Change(x => x with { Rules = x.Rules!.Append(r).ToArray() }); Render(); });
        AddButton("Cargar regla seleccionada para editar", () => { if (grid.SelectedItem is not PersonalRule r) return; folder.Text = r.Folder; ext.Text = r.Extension; size.Text = r.MinimumMB.ToString(); days.Text = r.MinimumAgeDays.ToString(); });
        AddMutationButton("Guardar edición de regla seleccionada", () => { if (grid.SelectedItem is not PersonalRule r) return; var next = ReadRule() with { Id = r.Id, Enabled = r.Enabled }; RuleStore.Change(x => x with { Rules = x.Rules!.Select(a => a.Id == r.Id ? next : a).ToArray() }); Render(); });
        AddMutationButton("Activar / desactivar seleccionada", () => { if (grid.SelectedItem is not PersonalRule r) return; if (!r.Enabled) _ = RuleStore.NewRule(r.Folder, r.Extension, r.MinimumMB, r.MinimumAgeDays); RuleStore.Change(x => x with { Rules = x.Rules!.Select(a => a.Id == r.Id ? a with { Enabled = !a.Enabled } : a).ToArray() }); Render(); });
        AddMutationButton("Eliminar regla seleccionada", () => { if (grid.SelectedItem is not PersonalRule r) return; RuleStore.Change(x => x with { Rules = x.Rules!.Where(a => a.Id != r.Id).ToArray() }); Render(); });
    }
    private void ExceptionsView()
    {
        var s = RuleStore.Load();
        AddText("Excluir archivos o carpetas personales de recomendaciones y nuevos traslados. Windows, Program Files, AppData y rutas protegidas permanecen bloqueados por el motor de seguridad.");
        var path = RuleInput("Ruta exacta del archivo o carpeta");
        var folder = new CheckBox { Content = "Excluir carpeta completa", Margin = new Thickness(0, 4, 0, 8) };
        content.Children.Add(folder);
        var grid = MakeGrid(s.Exceptions!, [("Ruta", "Path"), ("Carpeta", "Folder"), ("Activa", "Enabled")]);
        content.Children.Add(grid);
        AddMutationButton("Agregar excepción", () => { bool dir = folder.IsChecked == true; var p = RuleStore.ValidateScope(path.Text, dir); RuleStore.Change(x => x with { Exceptions = x.Exceptions!.Append(new PersonalException(Guid.NewGuid(), p, dir, true)).ToArray() }); Render(); });
        AddMutationButton("Activar / desactivar seleccionada", () => { if (grid.SelectedItem is not PersonalException e) return; if (!e.Enabled) _ = RuleStore.ValidateScope(e.Path, e.Folder); RuleStore.Change(x => x with { Exceptions = x.Exceptions!.Select(a => a.Id == e.Id ? a with { Enabled = !a.Enabled } : a).ToArray() }); Render(); });
        AddMutationButton("Eliminar excepción seleccionada", () => { if (grid.SelectedItem is not PersonalException e) return; RuleStore.Change(x => x with { Exceptions = x.Exceptions!.Where(a => a.Id != e.Id).ToArray() }); Render(); });
    }
}

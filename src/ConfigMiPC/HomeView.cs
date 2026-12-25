using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    // Inicio: un mensaje, como máximo un botón y tres indicadores. Lo técnico está en «Ver detalles».
    private void HomeView()
    {
        var page = new StackPanel { MaxWidth = 820, Margin = new Thickness(18, 22, 18, 12) };
        content.Children.Add(page);
        var title = HomeText("", 30, "#172033", true);
        var detail = HomeText("", 16, "#64748B");
        detail.Margin = new Thickness(0, 4, 0, 22);
        page.Children.Add(title);
        page.Children.Add(detail);

        var heroName = HomeText("", 18, "#172033", true);
        var heroDetail = HomeText("", 14, "#64748B");
        var heroText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        heroText.Children.Add(heroName);
        heroText.Children.Add(heroDetail);
        var action = new Button { FontSize = 15, FontWeight = FontWeights.SemiBold, MinHeight = 42, Padding = new Thickness(20, 8, 20, 8),
            Margin = new Thickness(16, 0, 0, 0), Background = Brush("#2563EB"), BorderBrush = Brush("#2563EB"), Foreground = Brush("#FFFFFF"),
            VerticalAlignment = VerticalAlignment.Center };
        var heroRow = new DockPanel();
        DockPanel.SetDock(action, Dock.Right);
        heroRow.Children.Add(action);
        heroRow.Children.Add(heroText);
        var bar = new ProgressBar { Minimum = 0, Maximum = 100, Height = 8, BorderThickness = new Thickness(0), Background = Brush("#E2E8F0"),
            Margin = new Thickness(0, 16, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(bar, "Espacio usado del disco del sistema");
        var hero = new StackPanel();
        hero.Children.Add(heroRow);
        hero.Children.Add(bar);
        page.Children.Add(HomeCard(hero, new Thickness(22), new Thickness(0, 0, 0, 14)));

        var tiles = new UniformGrid { Rows = 1, Margin = new Thickness(-7, 0, -7, 0) };
        page.Children.Add(tiles);
        TextBlock Tile(string name)
        {
            var value = HomeText("Midiendo…", 18, "#172033", true);
            var panel = new StackPanel();
            panel.Children.Add(HomeText(name, 13, "#64748B"));
            panel.Children.Add(value);
            tiles.Children.Add(HomeCard(panel, new Thickness(18, 14, 18, 14), new Thickness(7, 0, 7, 0)));
            return value;
        }
        var processor = Tile("Procesador");
        var memory = Tile("Memoria");

        IReadOnlyList<VolumeInfo> volumes = [];
        VolumeInfo? system = null;
        VolumeInfo? second = null;
        int adjustments = 0;
        void ReadSlow()
        {
            try
            {
                volumes = VolumeService.Read();
            }
            catch (Exception ex) { volumes = []; status.Text = "No se pudieron leer los discos: " + ex.Message; }
            system = volumes.FirstOrDefault(v => v.IsSystem);
            second = volumes.FirstOrDefault(v => !v.IsSystem);
            try
            {
                adjustments = OptimizationRuntime.Default.Summary().Fix;
            }
            catch (Exception ex) { adjustments = 0; System.Diagnostics.Trace.WriteLine("Inicio: " + ex.Message); }
        }
        ReadSlow();
        var secondValue = second is null ? null : Tile("Disco " + HomeSummary.Letter(second));

        var recent = new Queue<double>();
        double? lastMemory = PerformanceService.MemoryLoad();
        var next = HomeAction.None;
        void Show()
        {
            // El uso del procesador cambia mucho en un instante: se usa el promedio de las últimas lecturas.
            double? cpu = recent.Count > 0 ? recent.Average() : null;
            var message = HomeSummary.Build(system, cpu, lastMemory, adjustments);
            next = message.Action;
            title.Text = message.Title;
            detail.Text = message.Detail;
            action.Content = next == HomeAction.Optimize ? "Mejorar" : "Liberar espacio";
            action.Visibility = next == HomeAction.None ? Visibility.Collapsed : Visibility.Visible;
            heroName.Text = system is null ? "Disco del sistema" : "Disco " + HomeSummary.Letter(system);
            heroDetail.Text = system is null ? "Sin datos" : $"Quedan {system.FreeGB:N0} GB libres de {system.TotalGB:N0}";
            bar.Value = system?.UsedPercent ?? 0;
            bar.Foreground = Brush(message.Tone == HomeTone.Urgent && next == HomeAction.FreeSpace ? "#DC2626" : "#2563EB");
            if (recent.Count > 0)
                processor.Text = HomeSummary.Processor(cpu);
            memory.Text = HomeSummary.Memory(lastMemory);
            if (secondValue is not null)
                secondValue.Text = second is null ? "No conectado" : HomeSummary.Space(second);
        }
        action.Click += async (_, _) =>
        {
            try
            {
                if (next == HomeAction.FreeSpace)
                    NavigateRoute(new("Liberar espacio", 4, "analysis"));
                else if (next == HomeAction.Optimize)
                    await OptimizeAll(() => { ReadSlow(); Show(); });
            }
            catch (Exception ex) { status.Text = "No completado: " + ex.Message; }
        };
        var more = new Button { Content = "Ver detalles", HorizontalAlignment = HorizontalAlignment.Left, FontSize = 14, Padding = new Thickness(12, 7, 12, 7),
            Margin = new Thickness(-12, 14, 0, 0), Background = System.Windows.Media.Brushes.Transparent, BorderThickness = new Thickness(0),
            Foreground = Brush("#2563EB") };
        more.Click += (_, _) => NavigateRoute(new("Detalles del computador", 1, "monitor"));
        page.Children.Add(more);
        Show();

        int age = 0;
        bool reading = false;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        dashboardTimer = timer;
        async Task Read(int milliseconds)
        {
            if (reading || WindowState == WindowState.Minimized)
                return;
            reading = true;
            try
            {
                var cpu = await PerformanceService.Cpu(CancellationToken.None, milliseconds);
                // Otra pantalla pudo reemplazar a Inicio durante la lectura.
                if (!timer.IsEnabled)
                    return;
                if (cpu is double value)
                {
                    recent.Enqueue(value);
                    if (recent.Count > 5)
                        recent.Dequeue();
                }
                lastMemory = PerformanceService.MemoryLoad();
                if (++age >= 15)
                {
                    age = 0;
                    ReadSlow();
                }
                Show();
            }
            catch (Exception ex) { status.Text = "No se pudo actualizar Inicio: " + ex.Message; }
            finally { reading = false; }
        }
        timer.Tick += async (_, _) => await Read(1000);
        timer.Start();
        _ = Read(300);
    }
    private static TextBlock HomeText(string text, double size, string color, bool strong = false) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = Brush(color),
        FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal,
        TextWrapping = TextWrapping.Wrap
    };
    private static Border HomeCard(UIElement child, Thickness padding, Thickness margin) => new()
    {
        Background = Brush("#FFFFFF"),
        BorderBrush = Brush("#E2E8F0"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(14),
        Padding = padding,
        Margin = margin,
        Child = child
    };
}

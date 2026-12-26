using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    // Inicio: un mensaje, el botón «Optimizar» y cuatro indicadores. Lo técnico está en «Ver detalles».
    private void HomeView()
    {
        var page = new StackPanel { MaxWidth = 820, Margin = new Thickness(18, 16, 18, 8) };
        content.Children.Add(page);
        var title = HomeText("", 28, "#172033", true);
        var detail = HomeText("", 16, "#64748B");
        title.TextAlignment = detail.TextAlignment = TextAlignment.Center;
        detail.Margin = new Thickness(0, 4, 0, 18);
        var action = PrimaryButton("Optimizar");
        action.FontSize = 18;
        action.MinWidth = 230;
        action.MinHeight = 52;
        action.HorizontalAlignment = HorizontalAlignment.Center;
        var links = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) };
        Button Link(string label, Func<Task> work)
        {
            var link = LinkButton(label, work);
            links.Children.Add(link);
            return link;
        }
        var free = Link("Liberar espacio", () => { NavigateRoute(new("Liberar espacio", 4, "analysis")); return Task.CompletedTask; });
        var undo = Link("Deshacer lo último", UndoOneClick);
        Link("Ver detalles", () => { NavigateRoute(new("Detalles del computador", 1, "monitor")); return Task.CompletedTask; });
        var hero = new StackPanel();
        hero.Children.Add(title);
        hero.Children.Add(detail);
        hero.Children.Add(action);
        hero.Children.Add(links);
        page.Children.Add(HomeCard(hero, new Thickness(22, 26, 22, 14), new Thickness(0, 0, 0, 14)));

        var tiles = new UniformGrid { Rows = 1, Margin = new Thickness(-6, 0, -6, 0) };
        page.Children.Add(tiles);
        TextBlock Tile(string name)
        {
            var value = HomeText("Midiendo…", 16, "#172033", true);
            var panel = new StackPanel();
            panel.Children.Add(HomeText(name, 13, "#64748B"));
            panel.Children.Add(value);
            tiles.Children.Add(HomeCard(panel, new Thickness(14, 12, 10, 12), new Thickness(6, 0, 6, 0)));
            return value;
        }
        var processor = Tile("Procesador");
        var memory = Tile("Memoria");
        VolumeInfo? system = null, second = null;
        string? game = null;
        void ReadSlow()
        {
            IReadOnlyList<VolumeInfo> volumes = [];
            try
            {
                volumes = VolumeService.Read();
                game = GameList.Running();
            }
            catch (Exception ex) { status.Text = "No se pudo leer el estado: " + ex.Message; }
            system = volumes.FirstOrDefault(v => v.IsSystem);
            second = volumes.FirstOrDefault(v => !v.IsSystem);
        }
        ReadSlow();
        var firstValue = Tile("Disco " + (system is null ? "" : HomeSummary.Letter(system)));
        var secondValue = second is null ? null : Tile("Disco " + HomeSummary.Letter(second));
        var reviewLines = new StackPanel();
        var reviewCard = HomeCard(reviewLines, new Thickness(18, 10, 12, 10), new Thickness(0, 14, 0, 0));
        page.Children.Add(reviewCard);
        OneClickReview? shown = null;
        // El vigilante solo se ofrece en la app instalada: con npm start no puede quedarse abierto.
        if (!BuildChannel.IsDevelopment && !GuardianStore.Settings().Enabled)
            page.Children.Add(SimpleRow("Cuidar mi PC en segundo plano", "Vigila en silencio y prepara el PC cuando juegas.", "Activar", EnableCare, new Thickness(0, 14, 0, 0)));

        var recent = new Queue<double>();
        double? lastMemory = PerformanceService.MemoryLoad();
        void Show()
        {
            // El uso del procesador cambia mucho en un instante: se usa el promedio de las últimas lecturas.
            double? cpu = recent.Count > 0 ? recent.Average() : null;
            var message = HomeSummary.Build(system, cpu, lastMemory, improvements?.Suggested, game is null ? null : GameList.Display(game));
            if (improvements is { Complete: false, Suggested: 0 } && game is null && message.Tone != HomeTone.Urgent)
                message = message with { Title = "No pude revisar todo", Detail = "Abajo te digo qué falta." };
            title.Text = homeResult?.Title ?? message.Title;
            detail.Text = homeResult?.Detail ?? message.Detail;
            title.Foreground = Brush(homeResult is null && message.Tone == HomeTone.Urgent ? "#B91C1C" : "#172033");
            free.Visibility = message.FreeSpace ? Visibility.Visible : Visibility.Collapsed;
            undo.Visibility = OneClick.LastUndo() is null ? Visibility.Collapsed : Visibility.Visible;
            reviewCard.Visibility = improvements is null ? Visibility.Collapsed : Visibility.Visible;
            if (!ReferenceEquals(shown, improvements))
            {
                shown = improvements;
                ShowReview(reviewLines);
            }
            if (recent.Count > 0)
                processor.Text = HomeSummary.Processor(cpu);
            memory.Text = HomeSummary.Memory(lastMemory);
            firstValue.Text = system is null ? "Sin datos" : HomeSummary.Space(system);
            if (secondValue is not null)
                secondValue.Text = second is null ? "No conectado" : HomeSummary.Space(second);
        }
        action.Click += async (_, _) => { try { await OneClickFlow(); } catch (Exception ex) { status.Text = "No completado: " + ex.Message; } };
        refreshHome = Show;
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
                if (++age >= 5)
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
        _ = ReviewInBackground();
    }
    private Button PrimaryButton(string label) => new()
    {
        Content = label,
        FontSize = 15,
        FontWeight = FontWeights.SemiBold,
        MinHeight = 40,
        Padding = new Thickness(20, 8, 20, 8),
        Background = Brush("#2563EB"),
        BorderBrush = Brush("#2563EB"),
        Foreground = Brush("#FFFFFF")
    };
    private Button LinkButton(string label, Func<Task> work)
    {
        var link = new Button { Content = label, FontSize = 14, Padding = new Thickness(12, 7, 12, 7), Background = System.Windows.Media.Brushes.Transparent,
            BorderThickness = new Thickness(0), Foreground = Brush("#2563EB") };
        link.Click += async (_, _) => { try { await work(); } catch (Exception ex) { status.Text = "No completado: " + ex.Message; } };
        return link;
    }
    // Fila de las pantallas sencillas: qué es, una explicación corta y un botón.
    private Border SimpleRow(string title, string text, string label, Func<Task> action, Thickness? margin = null, bool primary = false)
    {
        var button = primary ? PrimaryButton(label) : new Button { Content = label, MinHeight = 38, FontSize = 14, Padding = new Thickness(16, 7, 16, 7) };
        button.MinWidth = 120;
        button.Margin = new Thickness(16, 0, 0, 0);
        button.VerticalAlignment = VerticalAlignment.Center;
        System.Windows.Automation.AutomationProperties.SetName(button, label + ": " + title);
        button.Click += async (_, _) => { try { await action(); } catch (Exception ex) { status.Text = "No completado: " + ex.Message; } };
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(HomeText(title, 16, "#172033", true));
        words.Children.Add(HomeText(text, 13, "#64748B"));
        var line = new DockPanel();
        DockPanel.SetDock(button, Dock.Right);
        line.Children.Add(button);
        line.Children.Add(words);
        return HomeCard(line, new Thickness(20, 14, 20, 14), margin ?? new Thickness(0, 0, 0, 10));
    }
    private StackPanel SimplePage(string title, string detail)
    {
        var page = new StackPanel { MaxWidth = 820, Margin = new Thickness(18, 22, 18, 12) };
        content.Children.Add(page);
        page.Children.Add(HomeText(title, 30, "#172033", true));
        var text = HomeText(detail, 16, "#64748B");
        text.Margin = new Thickness(0, 4, 0, 22);
        page.Children.Add(text);
        return page;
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

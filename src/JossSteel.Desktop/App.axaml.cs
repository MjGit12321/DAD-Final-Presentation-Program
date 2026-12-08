using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using JossSteel.Application;
using JossSteel.Desktop.ViewModels;
using JossSteel.Desktop.Views;
using JossSteel.Desktop.Settings;
using JossSteel.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace JossSteel.Desktop;

public partial class App : Avalonia.Application
{
    private MainWindow? sampleWindow;
    private AppearanceSettings? appearance;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        appearance = new AppearanceSettings();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "JossSteel");
            var configured = Environment.GetEnvironmentVariable("JOSSSTEEL_DB_PATH");
            var path = string.IsNullOrWhiteSpace(configured) ? Path.Combine(directory, "joss-steel.sqlite") : configured;
            var samplePath = Path.Combine(directory, "Sample", "joss-steel-sample.sqlite");
            var main = CreateWindow(path, false);
            main.SampleRequested += (_, _) =>
            {
                if (sampleWindow is not null)
                {
                    sampleWindow.Activate();
                    return;
                }
                var sample = CreateWindow(samplePath, true);
                sampleWindow = sample;
                sample.Closed += (_, _) => sampleWindow = null;
                sample.Show();
            };
            desktop.MainWindow = main;
        }
        base.OnFrameworkInitializationCompleted();
    }

    private MainWindow CreateWindow(string path, bool isSample)
    {
        var services = new ServiceCollection();
        services.AddSingleton(appearance ??= new AppearanceSettings());
        services.AddDbContextFactory<SteelDb>(options => options.UseSqlite(SteelDb.ConnectionString(path)));
        services.AddSingleton<ISteelStore, SqliteSteelStore>();
        services.AddSingleton<ISteelRules, ProvisionalSteelRules>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<EstimateCalculator>();
        services.AddSingleton<SteelService>();
        services.AddSingleton<ISampleWorkspace, SampleWorkspace>();
        services.AddSingleton(new DatabaseLocation(path, isSample));
        services.AddSingleton<MainViewModel>();
        var provider = services.BuildServiceProvider();
        var model = provider.GetRequiredService<MainViewModel>();
        var window = new MainWindow { DataContext = model };
        if (isSample)
            window.Title = "Joss Steel | Sample workspace";
        window.Closed += (_, _) => provider.Dispose();
        window.Opened += async (_, _) => await model.ReloadCommand.ExecuteAsync(null);
        return window;
    }
}

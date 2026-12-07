using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace DTechCaptureStudio.Tests.Ui;

/// <summary>
/// Creates each page with the app's real resources and lays it out at a typical window size. A XAML error
/// (for example a value of the wrong type for a property) throws here instead of on a user's PC.
/// Runs on Windows only; on other systems the test passes without doing anything.
/// </summary>
public class PageLoadTests
{
    [Fact]
    public void Every_page_loads_and_lays_out_in_dark_and_light_themes()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var failures = new List<string>();
        ExceptionDispatchInfo? crash = null;
        var thread = new Thread(() =>
        {
            try
            {
                var app = new DTechCaptureStudio.App.App();
                app.InitializeComponent();
                var dispatcherErrors = new List<Exception>();
                app.DispatcherUnhandledException += (_, e) =>
                {
                    dispatcherErrors.Add(e.Exception);
                    e.Handled = true;
                };

                var pages = typeof(DTechCaptureStudio.App.App).Assembly.GetTypes()
                    .Where(t => t.Namespace == "DTechCaptureStudio.App.Views" && typeof(UserControl).IsAssignableFrom(t) && t.GetConstructor(Type.EmptyTypes) is not null)
                    .OrderBy(t => t.Name)
                    .ToList();
                Assert.True(pages.Count >= 9, $"Only {pages.Count} pages found.");

                foreach (string theme in new[] { "Themes/Colors.Dark.xaml", "Themes/Colors.Light.xaml" })
                {
                    app.Resources.MergedDictionaries[0] = new ResourceDictionary { Source = new Uri($"pack://application:,,,/DTechCaptureStudio;component/{theme}") };
                    foreach (var type in pages)
                    {
                        try
                        {
                            var page = (UserControl)Activator.CreateInstance(type)!;
                            var host = new Window { Content = page, Width = 1280, Height = 800, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Left = -20000 };
                            host.Show();
                            host.UpdateLayout();
                            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, () => { });
                            host.Close();
                        }
                        catch (Exception ex)
                        {
                            failures.Add($"{type.Name} ({theme}): {Describe(ex)}");
                        }

                        failures.AddRange(dispatcherErrors.Select(ex => $"{type.Name} ({theme}): {Describe(ex)}"));
                        dispatcherErrors.Clear();
                    }
                }

                app.Shutdown();
            }
            catch (Exception ex)
            {
                crash = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromMinutes(2)), "Pages did not finish loading within 2 minutes.");
        crash?.Throw();
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    private static string Describe(Exception ex)
    {
        var parts = new List<string>();
        for (var e = ex; e is not null; e = e.InnerException)
        {
            parts.Add(e.Message);
        }

        return string.Join(" -> ", parts);
    }
}

using System.Runtime.ExceptionServices;
using System.Windows;
using System.IO;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Wpf.Ui.Appearance;

namespace DTechCaptureStudio.Tests.Ui;

/// <summary>
/// Creates each page with the app's real resources and lays it out at a typical window size. A XAML error
/// (for example a value of the wrong type for a property) throws here instead of on a user's PC.
/// Runs on Windows only; on other systems the test passes without doing anything.
/// When DTECH_UI_SNAPSHOTS names a folder, each page is also saved there as a PNG (CI uploads them) so the
/// look can be checked without a Windows PC.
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

        string? snapshots = Environment.GetEnvironmentVariable("DTECH_UI_SNAPSHOTS");
        if (!string.IsNullOrWhiteSpace(snapshots))
        {
            Directory.CreateDirectory(snapshots);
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

                foreach (string theme in new[] { "Dark", "Light" })
                {
                    app.Resources.MergedDictionaries[0] = new ResourceDictionary { Source = new Uri($"pack://application:,,,/DTechCaptureStudio;component/Themes/Colors.{theme}.xaml") };
                    ApplicationThemeManager.Apply(theme == "Light" ? ApplicationTheme.Light : ApplicationTheme.Dark, Wpf.Ui.Controls.WindowBackdropType.None, updateAccent: false);
                    if (!string.IsNullOrWhiteSpace(snapshots))
                    {
                        var lines = app.Resources.MergedDictionaries.Select((d, i) => $"{i}: {d.Source}").ToList();
                        lines.Add($"WindowBackgroundBrush = {app.Resources["WindowBackgroundBrush"]}");
                        lines.Add($"CardBackgroundBrush = {app.Resources["CardBackgroundBrush"]}");
                        lines.Add($"TextPrimaryBrush = {app.Resources["TextPrimaryBrush"]}");
                        File.WriteAllLines(Path.Combine(snapshots, $"resources.{theme}.txt"), lines);
                    }
                    void Probe(string step)
                    {
                        if (!string.IsNullOrWhiteSpace(snapshots))
                        {
                            File.AppendAllText(Path.Combine(snapshots, $"resources.{theme}.txt"), $"  {step}: {app.Resources.MergedDictionaries[0].Source}{Environment.NewLine}");
                        }
                    }

                    foreach (var type in pages)
                    {
                        try
                        {
                            Probe($"{type.Name} before create");
                            var page = (UserControl)Activator.CreateInstance(type)!;
                            Probe("created");
                            var host = new Window
                            {
                                Content = page,
                                Width = 1280,
                                Height = 800,
                                ShowInTaskbar = false,
                                WindowStyle = WindowStyle.None,
                                Left = -20000,
                                Background = (Brush)app.Resources["WindowBackgroundBrush"],
                            };
                            Probe("window built");
                            host.Show();
                            Probe("shown");
                            host.UpdateLayout();
                            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, () => { });
                            Probe("idle");
                            if (!string.IsNullOrWhiteSpace(snapshots))
                            {
                                Save(page, Path.Combine(snapshots, $"{type.Name}.{theme}.png"));
                                File.AppendAllText(
                                    Path.Combine(snapshots, $"resources.{theme}.txt"),
                                    $"{type.Name}: [0]={app.Resources.MergedDictionaries[0].Source} card={app.Resources["CardBackgroundBrush"]} pageCard={page.TryFindResource("CardBackgroundBrush")} wpfui={app.Resources.MergedDictionaries[1].Source}{Environment.NewLine}");
                            }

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

    private static void Save(FrameworkElement page, string path)
    {
        int width = Math.Max(1, (int)Math.Ceiling(page.ActualWidth));
        int height = Math.Max(1, (int)Math.Ceiling(page.ActualHeight));
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        var background = new DrawingVisual();
        using (var dc = background.RenderOpen())
        {
            dc.DrawRectangle((Brush)Application.Current.Resources["WindowBackgroundBrush"], null, new Rect(0, 0, width, height));
        }

        bitmap.Render(background);
        bitmap.Render(page);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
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

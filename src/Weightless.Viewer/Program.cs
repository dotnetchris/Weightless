using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;
using Weightless.Artifacts;

namespace Weightless.Viewer;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 1 && args is not ["--probe", _, _]) return 2;
        var application = new Application();
        var window = new ReaderWindow();
        if (args is ["--probe", var first, var second])
        {
            window.ShowInTaskbar = false;
            window.Left = -10000;
            window.Loaded += async (_, _) =>
            {
                var result = 0;
                try
                {
                    try { await window.Probe(first, second); }
                    finally { await window.Release(); }
                }
                catch (Exception error)
                {
                    Console.Error.WriteLine(error);
                    result = 1;
                }
                application.Shutdown(result);
            };
        }
        else if (args is [var file]) window.Loaded += async (_, _) => await window.Open(file);
        return application.Run(window);
    }
}

internal sealed class ReaderWindow : Window
{
    private readonly Grid content = new();
    private readonly TextBlock status = new() { Text = "Open a Weightless HTML artifact.", Margin = new Thickness(8) };
    private readonly Button save;
    private readonly Button extract;
    private ReaderSession? reader;
    private Verification? verified;
    private bool busy;
    private bool closing;

    internal ReaderWindow()
    {
        Title = "Weightless Artifact Viewer";
        Width = 1100;
        Height = 800;
        AllowDrop = true;
        var layout = new DockPanel();
        var toolbar = new WrapPanel();
        DockPanel.SetDock(toolbar, Dock.Top);
        DockPanel.SetDock(status, Dock.Top);
        layout.Children.Add(toolbar);
        layout.Children.Add(status);
        layout.Children.Add(content);
        Content = layout;

        Add("Open…", async () =>
        {
            var dialog = new OpenFileDialog { Filter = "HTML publication (*.html)|*.html", CheckFileExists = true };
            if (dialog.ShowDialog(this) == true) await Open(dialog.FileName);
        });
        save = Add("Save HTML…", () => RunNative(() =>
        {
            var dialog = new SaveFileDialog { Filter = "HTML publication (*.html)|*.html", OverwritePrompt = false,
                FileName = "weightless.html" };
            if (dialog.ShowDialog(this) == true) Publication.SaveVerified(verified!, dialog.FileName);
        }));
        extract = Add("Extract…", () => RunNative(() =>
        {
            var dialog = new OpenFolderDialog { Title = "Choose a parent for a new Weightless recovery directory" };
            if (dialog.ShowDialog(this) == true) verified!.Artifact.Extract(Path.Combine(dialog.FolderName, "weightless-recovered"));
        }));
        save.IsEnabled = extract.IsEnabled = false;
        Add("Zoom −", () => Zoom(-.1));
        Add("Zoom +", () => Zoom(.1));
        Add("Copy selection", async () =>
        {
            if (reader is null) return;
            var value = await reader.View.ExecuteScriptAsync("window.getSelection().toString()");
            if (JsonSerializer.Deserialize<string>(value) is { Length: > 0 } text) Clipboard.SetText(text);
        });
        DragOver += (_, args) => args.Effects = args.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        Drop += async (_, args) =>
        {
            if (args.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } paths) await Open(paths[0]);
        };
        Closing += async (_, args) =>
        {
            if (closing || (!busy && reader is null)) return;
            args.Cancel = true;
            if (busy) return;
            busy = true;
            try
            {
                await Release();
                closing = true;
                await Dispatcher.InvokeAsync(Close);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                status.Text = "Unable to clean up the temporary profile. " + error.Message;
                busy = false;
            }
        };

        Button Add(string label, Func<Task> action)
        {
            var button = new Button { Content = label, Margin = new Thickness(4), Padding = new Thickness(10, 4, 10, 4) };
            button.Click += async (_, _) =>
            {
                if (busy) return;
                try { await action(); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException
                    or ArtifactException or System.Runtime.InteropServices.COMException)
                { status.Text = error.Message; }
            };
            toolbar.Children.Add(button);
            return button;
        }
    }

    internal async Task Open(string path)
    {
        if (busy) return;
        busy = true;
        try
        {
            await Release();
            var result = await Task.Run(() => Publication.Read(path));
            status.Text = $"{(result.Artifact.Complete ? "Complete" : "Incomplete")} evidence · {result.Artifact.SnapshotId}";
            verified = result;
            save.IsEnabled = extract.IsEnabled = true;
            reader = new ReaderSession();
            content.Children.Add(reader.View);
            await reader.Start(Publication.TrustedReader(result));
        }
        catch (WebView2RuntimeNotFoundException)
        {
            status.Text = "WebView2 Runtime is unavailable. Open the verified HTML in a browser or use the publisher CLI.";
        }
        catch (Exception error) when (error is ArtifactException or IOException or UnauthorizedAccessException
            or InvalidOperationException or TimeoutException or System.Runtime.InteropServices.COMException)
        {
            status.Text = error.Message;
        }
        finally { busy = false; }
    }

    internal async Task Release()
    {
        // Detach native commands and the session before awaiting profile cleanup. A locked
        // file must never leave a disposed WebView reachable by Open or Closing.
        var session = reader;
        reader = null;
        verified = null;
        save.IsEnabled = extract.IsEnabled = false;
        if (session is null) return;
        content.Children.Remove(session.View);
        await session.DisposeAsync();
    }

    internal async Task Probe(string first, string second)
    {
        await Open(first);
        if (reader is null || verified is null) throw new InvalidOperationException(status.Text);
        await reader.Probe(false);
        var origin = reader.Origin;
        await Open(second);
        if (reader is null || verified is null || reader.Origin == origin) throw new InvalidOperationException(status.Text);
        await reader.Probe(true);
    }

    private Task Zoom(double change) => RunNative(() =>
    {
        if (reader is not null) reader.View.ZoomFactor = Math.Clamp(reader.View.ZoomFactor + change, .5, 3);
    });

    private static Task RunNative(Action action)
    {
        action();
        return Task.CompletedTask;
    }
}

internal sealed class ReaderSession : IAsyncDisposable
{
    private readonly string id = Guid.NewGuid().ToString("N");
    private readonly string directory = Path.Combine(Path.GetTempPath(), "weightless-" + Guid.NewGuid().ToString("N"));
    private CoreWebView2Environment? environment;
    private readonly TaskCompletionSource exited = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal WebView2 View { get; } = new();
    internal string Origin => "https://" + Host;
    private string Host => "weightless-" + id + ".invalid";
    private string Document => Origin + "/index.html";

    internal async Task Start(byte[] trustedHtml)
    {
        CoreWebView2Environment.GetAvailableBrowserVersionString();
        var stage = Path.Combine(directory, "document");
        Directory.CreateDirectory(stage);
        await File.WriteAllBytesAsync(Path.Combine(stage, "index.html"), trustedHtml);
        environment = await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(directory, "profile"));
        environment.BrowserProcessExited += (_, _) => exited.TrySetResult();
        await View.EnsureCoreWebView2Async(environment);
        var core = View.CoreWebView2;
        var settings = core.Settings;
        settings.AreHostObjectsAllowed = false;
        settings.IsWebMessageEnabled = false;
        settings.AreDefaultScriptDialogsEnabled = false;
        settings.AreDevToolsEnabled = false;
        settings.AreDefaultContextMenusEnabled = false;
        settings.AreBrowserAcceleratorKeysEnabled = false;
        settings.IsStatusBarEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        settings.IsGeneralAutofillEnabled = false;

        core.NavigationStarting += (_, e) => e.Cancel = !Allowed(e.Uri);
        core.FrameNavigationStarting += (_, e) => e.Cancel = true;
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.PermissionRequested += (_, e) => { e.State = CoreWebView2PermissionState.Deny; e.SavesInProfile = false; };
        core.DownloadStarting += (_, e) => { e.Cancel = true; e.Handled = true; };
        core.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        core.WebResourceRequested += (_, e) =>
        {
            if (e.Request.Uri != Document || e.Request.Method != "GET" ||
                e.ResourceContext != CoreWebView2WebResourceContext.Document)
                e.Response = environment.CreateWebResourceResponse(null, 403, "Forbidden", "");
        };
        core.SetVirtualHostNameToFolderMapping(Host, stage, CoreWebView2HostResourceAccessKind.Deny);

        var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<CoreWebView2NavigationCompletedEventArgs> completed = (_, e) => loaded.TrySetResult(e.IsSuccess);
        core.NavigationCompleted += completed;
        try
        {
            core.Navigate(Document);
            if (!await loaded.Task.WaitAsync(TimeSpan.FromSeconds(20)))
                throw new InvalidOperationException("The isolated document did not load.");
        }
        finally { core.NavigationCompleted -= completed; }
    }

    private bool Allowed(string uri) => uri == Document || uri.StartsWith(Document + "#", StringComparison.Ordinal);

    internal async Task Probe(bool fresh)
    {
        var core = View.CoreWebView2;
        var actual = await core.ExecuteScriptAsync(
            "[location.origin, !!document.querySelector('#inventory'), localStorage.getItem('probe')]");
        using var observed = JsonDocument.Parse(actual);
        var values = observed.RootElement;
        if (values.ValueKind != JsonValueKind.Array || values[0].GetString() != Origin || !values[1].GetBoolean() ||
            values[2].ValueKind != JsonValueKind.Null || core.Settings.IsWebMessageEnabled || core.Settings.AreHostObjectsAllowed)
            throw new InvalidOperationException("Isolated document or native API probe failed: " + actual);
        if (!fresh) await core.ExecuteScriptAsync("localStorage.setItem('probe','previous')");
        var blocked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<CoreWebView2NavigationStartingEventArgs> started = (_, e) =>
        {
            if (e.Uri == Origin + "/unexpected" && e.Cancel) blocked.TrySetResult();
        };
        core.NavigationStarting += started;
        try
        {
            core.Navigate(Origin + "/unexpected");
            await blocked.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally { core.NavigationStarting -= started; }
    }

    public async ValueTask DisposeAsync()
    {
        View.CoreWebView2?.ClearVirtualHostNameToFolderMapping(Host);
        View.Dispose();
        if (environment is not null)
        {
            try { await exited.Task.WaitAsync(TimeSpan.FromSeconds(10)); }
            catch (TimeoutException) { }
        }
        if (!Directory.Exists(directory)) return;
        // Crashpad may release its file handles after the browser process exits.
        for (var attempt = 0; ; attempt++)
        {
            try { Directory.Delete(directory, recursive: true); return; }
            catch (DirectoryNotFoundException) { return; }
            catch (Exception error) when (attempt < 10 && error is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(Math.Min(100 << attempt, 1000));
            }
        }
    }
}

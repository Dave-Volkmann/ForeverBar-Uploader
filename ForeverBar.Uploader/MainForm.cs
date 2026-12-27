using ForeverBar.Uploader.Core;
using Microsoft.Win32;

namespace ForeverBar.Uploader;

internal sealed class MainForm : Form
{
    private static readonly Uri Endpoint = new("https://azeroth-forever.net/api/foreverbar/v1/upload");
    private readonly TextBox _path = new() { ReadOnly = true, Dock = DockStyle.Fill };
    private readonly Button _browse = new() { Text = "Auswählen…", AutoSize = true };
    private readonly Button _sync = new() { Text = "Jetzt synchronisieren", AutoSize = true };
    private readonly Button _retry = new() { Text = "Abgelehnte erneut versuchen", AutoSize = true };
    private readonly CheckBox _enabled = new() { Text = "Automatischen Datenupload erlauben", AutoSize = true };
    private readonly CheckBox _startup = new() { Text = "Mit Windows starten", AutoSize = true };
    private readonly Label _status = new() { AutoSize = true, Text = "Initialisierung…" };
    private readonly Label _counts = new() { AutoSize = true };
    private readonly Label _last = new() { AutoSize = true };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 30_000 };
    private readonly NotifyIcon _tray;
    private readonly HttpClient _http = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = TimeSpan.FromMinutes(2) };
    private readonly ExportQueue _queue = new(Path.Combine(Settings.DataDirectory, "outbox"));
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime Modified, long Length)> _seen = new(StringComparer.OrdinalIgnoreCase);
    private Settings _settings = Settings.Load();
    private CancellationTokenSource? _cycle;
    private DateTimeOffset _nextAttempt;
    private bool _closing, _initializing = true;

    public MainForm()
    {
        Text = "ForeverBar Uploader";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(600, 370);
        MinimumSize = new Size(570, 405);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10);

        var heading = new Label { Text = "ForeverBar Uploader", Font = new Font(Font.FontFamily, 19, FontStyle.Bold), AutoSize = true };
        var intro = new Label {
            Text = "Überträgt gespeicherte ForeverBar-Exportblöcke an Azeroth Forever.\n" +
                   "Keine Zugangsdaten, keine Spielsteuerung und keine vollständigen Speicherdateien.",
            AutoSize = true
        };
        var pathRow = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill, AutoSize = true };
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        pathRow.Controls.Add(_path, 0, 0);
        pathRow.Controls.Add(_browse, 1, 0);
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        actions.Controls.AddRange([_sync, _retry]);
        var layout = new TableLayoutPanel {
            Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(18),
            AutoScroll = true
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var control in new Control[] {
            heading, intro, new Label { Text = "WoW-Installationsordner", AutoSize = true },
            pathRow, _enabled, _startup, actions, _status, _counts, _last,
            new Label { Text = "Daten werden nach Ausloggen, Spielende oder /reload verfügbar.", AutoSize = true }
        })
        {
            control.Margin = new Padding(3, 5, 3, 3);
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(control);
        }
        Controls.Add(layout);

        var menu = new ContextMenuStrip();
        menu.Items.Add("Öffnen", null, (_, _) => ShowWindow());
        menu.Items.Add("Jetzt synchronisieren", null, async (_, _) => await SyncAsync());
        menu.Items.Add("Beenden", null, (_, _) => { _closing = true; Close(); });
        _tray = new NotifyIcon { Text = "ForeverBar Uploader", Icon = SystemIcons.Application, ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => ShowWindow();

        _path.Text = _settings.WowPath;
        _enabled.Checked = _settings.Enabled;
        _startup.Checked = IsStartupEnabled();
        _initializing = false;
        _browse.Click += (_, _) => ChooseFolder();
        _enabled.CheckedChanged += (_, _) => ChangeConsent();
        _startup.CheckedChanged += (_, _) => ChangeStartup();
        _sync.Click += async (_, _) => await SyncAsync();
        _retry.Click += async (_, _) => {
            if (_cycle is not null) return;
            try { _queue.RetryRejected(); }
            catch (IOException) { _status.Text = "Warteschlange derzeit nicht verfügbar."; return; }
            await SyncAsync();
        };
        _timer.Tick += async (_, _) => await SyncAsync();
        Shown += async (_, _) => {
            _timer.Start();
            if (Environment.GetCommandLineArgs().Contains("--tray") && _settings.Enabled) Hide();
            await SyncAsync();
        };
        FormClosing += (_, e) => {
            if (!_closing && e.CloseReason == CloseReason.UserClosing && _settings.Enabled)
            { e.Cancel = true; Hide(); return; }
            _closing = true;
            _timer.Stop(); _cycle?.Cancel(); _tray.Visible = false;
        };
        FormClosed += (_, _) => { _timer.Dispose(); _tray.Dispose(); menu.Dispose(); _http.Dispose(); };
        Resize += (_, _) => { if (WindowState == FormWindowState.Minimized && _settings.Enabled) Hide(); };
        RefreshCounts();
    }

    private void ShowWindow() { Show(); WindowState = FormWindowState.Normal; Activate(); }

    private void ChooseFolder()
    {
        using var dialog = new FolderBrowserDialog { Description = "WoW Forever-Installationsordner", SelectedPath = _path.Text };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var next = _settings with { WowPath = dialog.SelectedPath };
            next.Save();
            _settings = next;
            _path.Text = next.WowPath;
            _seen.Clear();
            _ = SyncAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { _status.Text = "Einstellungen konnten nicht gespeichert werden."; }
    }

    private void ChangeConsent()
    {
        if (_initializing) return;
        if (!_enabled.Checked) _cycle?.Cancel();
        try
        {
            var next = _settings with { Enabled = _enabled.Checked };
            next.Save();
            _settings = next;
            _seen.Clear();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Fail closed: never start an upload if consent was not persisted.
            _settings = _settings with { Enabled = false };
            _initializing = true; _enabled.Checked = false; _initializing = false;
            _status.Text = "Automatik deaktiviert: Einstellungen konnten nicht gespeichert werden.";
            return;
        }
        if (_settings.Enabled) _ = SyncAsync();
        else _status.Text = "Pausiert – keine neuen Übertragungen.";
    }

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private static bool IsStartupEnabled()
    {
        try { using var key = Registry.CurrentUser.OpenSubKey(RunKey); return key?.GetValue("ForeverBarUploader") is string; }
        catch { return false; }
    }
    private void ChangeStartup()
    {
        if (_initializing) return;
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (_startup.Checked)
                key.SetValue("ForeverBarUploader", $"\"{Application.ExecutablePath}\" --tray");
            else key.DeleteValue("ForeverBarUploader", false);
        }
        catch
        {
            _initializing = true; _startup.Checked = IsStartupEnabled(); _initializing = false;
            _status.Text = "Windows-Autostart konnte nicht geändert werden.";
        }
    }

    private async Task SyncAsync()
    {
        if (_closing || _cycle is not null) return;
        if (!_settings.Enabled) { _status.Text = "Pausiert – Upload zuerst erlauben."; RefreshCounts(); return; }
        if (string.IsNullOrWhiteSpace(_settings.WowPath) || !Directory.Exists(_settings.WowPath))
        { _status.Text = "Bitte den WoW-Installationsordner auswählen."; return; }

        using var cycle = new CancellationTokenSource();
        _cycle = cycle;
        _browse.Enabled = _sync.Enabled = _retry.Enabled = false;
        var path = _settings.WowPath;
        try
        {
            _status.Text = "Suche nach neuen Exportblöcken…";
            var found = await Task.Run(() => Collect(path, cycle.Token), cycle.Token);
            cycle.Token.ThrowIfCancellationRequested();
            _status.Text = found == 0 ? "Noch keine ForeverBar-Speicherdatei gefunden." : "Suche abgeschlossen.";
            if (DateTimeOffset.UtcNow < _nextAttempt)
            {
                _status.Text = "Warte auf erneuten Übertragungsversuch.";
                return;
            }
            var uploader = new UploadClient(_http, Endpoint);
            foreach (var pending in _queue.Pending())
            {
                cycle.Token.ThrowIfCancellationRequested();
                // A missing or mismatched receipt must leave the block on disk.
                string code;
                try { code = _queue.Read(pending); }
                catch (InvalidDataException) { _queue.Reject(pending); continue; }
                _status.Text = "Übertrage AFD-Exportblock…";
                var result = await uploader.SendAsync(code, cycle.Token);
                if (result.Outcome == UploadOutcome.Accepted) _queue.Acknowledge(pending);
                else if (result.Outcome == UploadOutcome.Rejected) _queue.Reject(pending);
                else
                {
                    _nextAttempt = DateTimeOffset.UtcNow + (result.RetryAfter ?? TimeSpan.FromMinutes(1));
                    _status.Text = result.Message;
                    return;
                }
            }
            if (_queue.RejectedCount > 0) _status.Text = "Einige Blöcke wurden abgelehnt und bleiben lokal erhalten.";
            else if (found > 0) _status.Text = "Keine ausstehenden Exportblöcke.";
        }
        catch (OperationCanceledException) when (cycle.IsCancellationRequested)
        { if (!_closing) _status.Text = "Pausiert – keine neuen Übertragungen."; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HttpRequestException or OperationCanceledException)
        {
            _nextAttempt = DateTimeOffset.UtcNow.AddMinutes(1);
            if (!_closing) _status.Text = "Momentan nicht verfügbar. Daten bleiben erhalten; erneuter Versuch folgt.";
        }
        finally
        {
            _cycle = null;
            if (!_closing)
            {
                _browse.Enabled = _sync.Enabled = _retry.Enabled = true;
                RefreshCounts();
            }
        }
    }

    private int Collect(string root, CancellationToken token)
    {
        var files = SavedExports.FindFiles(root);
        foreach (var file in files)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var info = new FileInfo(file);
                var stamp = (info.LastWriteTimeUtc, info.Length);
                if (_seen.TryGetValue(file, out var previous) && previous == stamp) continue;
                // A recently written file will be examined on the next timer tick.
                if (DateTime.UtcNow - stamp.LastWriteTimeUtc < TimeSpan.FromSeconds(2)) continue;
                foreach (var code in SavedExports.Read(file))
                {
                    token.ThrowIfCancellationRequested();
                    _queue.Enqueue(code);
                }
                _seen[file] = stamp;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.DecoderFallbackException)
            { /* Save in progress or unreadable file: do not mark as seen. */ }
        }
        return files.Count;
    }

    private void RefreshCounts()
    {
        try
        {
            _counts.Text = $"Wartend: {_queue.PendingCount}    Bestätigt: {_queue.SentCount}    Abgelehnt: {_queue.RejectedCount}";
            _last.Text = $"Letzter bestätigter Upload: {_queue.LastReceipt?.ToLocalTime().ToString("g") ?? "–"}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _counts.Text = "Warteschlange derzeit nicht verfügbar."; }
    }
}

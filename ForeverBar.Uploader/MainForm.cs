using ForeverBar.Uploader.Core;
using Microsoft.Win32;
using System.Reflection;

namespace ForeverBar.Uploader;

internal sealed class MainForm : Form
{
    private static readonly Uri Endpoint = new("https://azeroth-forever.net/api/foreverbar/v1/upload");
    private readonly TextBox _path = new() { ReadOnly = true, Dock = DockStyle.Fill };
    private readonly Button _search = new() { Text = "Automatisch suchen", AutoSize = true };
    private readonly Button _browse = new() { Text = "Auswählen…", AutoSize = true };
    private readonly Button _sync = new() { Text = "Jetzt synchronisieren", AutoSize = true };
    private readonly Button _retry = new() { Text = "Abgelehnte erneut versuchen", AutoSize = true };
    private readonly CheckBox _enabled = new() { Text = "Automatischen Datenupload erlauben", AutoSize = true };
    private readonly CheckBox _startup = new() { Text = "Mit Windows starten", AutoSize = true };
    private readonly LinkLabel _privacy = new() { Text = "Datenschutz", AutoSize = true, Anchor = AnchorStyles.Right };
    private readonly Label _status = UploaderTheme.Label("Initialisierung…", UploaderTheme.Bright);
    private readonly Label _pending = UploaderTheme.Label("0", UploaderTheme.Gold, 18, FontStyle.Bold);
    private readonly Label _confirmed = UploaderTheme.Label("0", UploaderTheme.Green, 18, FontStyle.Bold);
    private readonly Label _rejected = UploaderTheme.Label("0", UploaderTheme.Amber, 18, FontStyle.Bold);
    private readonly Label _last = UploaderTheme.Label("", UploaderTheme.Muted, 9);
    private readonly Label _cleanupNote = UploaderTheme.Label("Upload nach /reload; Bereinigung erst nach Spielende.", UploaderTheme.Muted, 9);
    private readonly Label _receiptState = UploaderTheme.Label("", UploaderTheme.Green, 10, FontStyle.Bold);
    private readonly Label _submittedLeft = UploaderTheme.Label("", UploaderTheme.Bright);
    private readonly Label _submittedRight = UploaderTheme.Label("", UploaderTheme.Bright);
    private readonly Label _dbChanges = UploaderTheme.Label("", UploaderTheme.Bright);
    private readonly Button _history = new() { Text = "Upload-Verlauf…", AutoSize = true };
    private readonly Icon _brandIcon = UploaderTheme.LoadIcon();
    private readonly Image _brandLogo = UploaderTheme.LoadLogo();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 30_000 };
    private readonly NotifyIcon _tray;
    private readonly HttpClient _http = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = TimeSpan.FromMinutes(2) };
    private readonly ExportQueue _queue = new(Path.Combine(Settings.DataDirectory, "outbox"));
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime Modified, long Length)> _seen = new(StringComparer.OrdinalIgnoreCase);
    private Settings _settings = Settings.Load();
    private CancellationTokenSource? _cycle, _discovery;
    private DateTimeOffset _nextAttempt;
    private bool _closing, _initializing = true;
    private bool? _wasWowStopped;

    public MainForm()
    {
        Text = "ForeverBar Uploader";
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10);
        BackColor = UploaderTheme.Background;
        ForeColor = UploaderTheme.Bright;
        Icon = _brandIcon;
        ClientSize = new Size(780, 788);
        MinimumSize = SizeFromClientSize(new Size(740, 788));
        HandleCreated += (_, _) => UploaderTheme.DarkTitleBar(this);
        BuildLayout();

        var menu = new ContextMenuStrip { BackColor = UploaderTheme.Panel, ForeColor = UploaderTheme.Bright };
        menu.Items.Add("Öffnen", null, (_, _) => ShowWindow());
        menu.Items.Add("Jetzt synchronisieren", null, async (_, _) => await SyncAsync());
        menu.Items.Add("Beenden", null, (_, _) => { _closing = true; Close(); });
        _tray = new NotifyIcon { Text = "ForeverBar Uploader", Icon = _brandIcon, ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => ShowWindow();

        _path.Text = _settings.WowPath;
        _enabled.Checked = _settings.Enabled;
        _startup.Checked = InitializeStartup();
        _initializing = false;
        _search.Click += async (_, _) => await DiscoverAsync(false);
        _browse.Click += (_, _) => ChooseFolder();
        _enabled.CheckedChanged += (_, _) => ChangeConsent();
        _privacy.LinkClicked += (_, _) => MessageBox.Show(this, PrivacyNotice, "Datenschutz – ForeverBar Uploader", MessageBoxButtons.OK, MessageBoxIcon.Information);
        _startup.CheckedChanged += (_, _) => ChangeStartup();
        _history.Click += (_, _) => ShowHistory();
        _sync.Click += async (_, _) => await SyncAsync();
        _retry.Click += async (_, _) => {
            if (_cycle is not null || _discovery is not null) return;
            try { _queue.RetryRejected(); }
            catch (IOException) { _status.Text = "Warteschlange derzeit nicht verfügbar."; return; }
            await SyncAsync();
        };
        _timer.Tick += async (_, _) => await SyncAsync();
        Shown += async (_, _) => {
            _timer.Start();
            if (Environment.GetCommandLineArgs().Contains("--tray") && _settings.Enabled) Hide();
            await DiscoverAsync(true);
        };
        FormClosing += (_, e) => {
            if (!_closing && e.CloseReason == CloseReason.UserClosing && _settings.Enabled)
            { e.Cancel = true; Hide(); return; }
            _closing = true;
            _timer.Stop(); _cycle?.Cancel(); _discovery?.Cancel(); _tray.Visible = false;
        };
        FormClosed += (_, _) => { _timer.Dispose(); _tray.Dispose(); menu.Dispose(); _http.Dispose(); _brandLogo.Dispose(); _brandIcon.Dispose(); };
        Resize += (_, _) => { if (WindowState == FormWindowState.Minimized && _settings.Enabled) Hide(); };
        RefreshCounts();
    }

    private void BuildLayout()
    {
        var t = UploaderTheme.Table(1, UploaderTheme.Background);
        t.Padding = new Padding(18);
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 170));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 172));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 232));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var header = UploaderTheme.Table(2, UploaderTheme.Background);
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var logo = new PictureBox { Image = _brandLogo, SizeMode = PictureBoxSizeMode.Zoom,
            Dock = DockStyle.Fill, Margin = new Padding(0, 0, 12, 12), AccessibleName = "ForeverBar Logo" };
        header.Controls.Add(logo, 0, 0);
        var heading = UploaderTheme.Table(1, UploaderTheme.Background);
        heading.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        heading.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        heading.Controls.Add(UploaderTheme.Label("ForeverBar Uploader", UploaderTheme.Gold, 22, FontStyle.Bold), 0, 0);
        var intro = UploaderTheme.Label("Überträgt gespeicherte ForeverBar-Exportblöcke an Azeroth Forever.", UploaderTheme.Muted, 10);
        intro.AutoSize = false; intro.Dock = DockStyle.Fill;
        heading.Controls.Add(intro, 0, 1);
        header.Controls.Add(heading, 1, 0);
        t.Controls.Add(header, 0, 0);

        var setupCard = new UploaderTheme.Card();
        var setup = UploaderTheme.Table(1, UploaderTheme.Panel);
        foreach (var height in new[] { 23, 40, 31, 31 }) setup.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        setup.Controls.Add(UploaderTheme.Label("WoW-Installationsordner", UploaderTheme.Gold, 11, FontStyle.Bold), 0, 0);
        var pathRow = UploaderTheme.Table(3, UploaderTheme.Panel);
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _path.BackColor = UploaderTheme.Input;
        _path.ForeColor = UploaderTheme.Bright;
        _path.BorderStyle = BorderStyle.FixedSingle;
        _path.Margin = new Padding(0, 7, 7, 0);
        _path.AccessibleName = "WoW-Installationsordner";
        UploaderTheme.StyleButton(_search); UploaderTheme.StyleButton(_browse);
        _search.Margin = new Padding(0, 2, 6, 2); _browse.Margin = new Padding(0, 2, 0, 2);
        pathRow.Controls.Add(_path, 0, 0);
        pathRow.Controls.Add(_search, 1, 0);
        pathRow.Controls.Add(_browse, 2, 0);
        setup.Controls.Add(pathRow, 0, 1);
        UploaderTheme.StyleCheck(_enabled); UploaderTheme.StyleCheck(_startup);
        var consentRow = UploaderTheme.Table(2, UploaderTheme.Panel);
        consentRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        consentRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _privacy.LinkColor = UploaderTheme.Gold;
        _privacy.ActiveLinkColor = UploaderTheme.Bright;
        _privacy.VisitedLinkColor = UploaderTheme.Gold;
        _privacy.Margin = new Padding(6, 5, 0, 0);
        consentRow.Controls.Add(_enabled, 0, 0);
        consentRow.Controls.Add(_privacy, 1, 0);
        setup.Controls.Add(consentRow, 0, 2);
        setup.Controls.Add(_startup, 0, 3);
        setupCard.Controls.Add(setup);
        t.Controls.Add(setupCard, 0, 1);

        var statusCard = new UploaderTheme.Card();
        var statusTable = UploaderTheme.Table(1, UploaderTheme.Panel);
        foreach (var height in new[] { 20, 32, 56, 22 }) statusTable.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        statusTable.Controls.Add(UploaderTheme.Label("Upload-Status", UploaderTheme.Gold, 11, FontStyle.Bold), 0, 0);
        _status.AutoSize = false; _status.Dock = DockStyle.Fill;
        _status.TextAlign = ContentAlignment.MiddleLeft;
        _status.TextChanged += (_, _) =>
        {
            _status.ForeColor = (_status.Text.StartsWith("Keine ausstehenden", StringComparison.Ordinal) ||
                _status.Text.StartsWith("Upload erfolgreich", StringComparison.Ordinal))
                ? UploaderTheme.Green : _status.Text.StartsWith("Pausiert", StringComparison.Ordinal) ||
                _status.Text.StartsWith("Momentan", StringComparison.Ordinal) ||
                _status.Text.StartsWith("Einige", StringComparison.Ordinal) ||
                _status.Text.StartsWith("Upload nicht", StringComparison.Ordinal) ||
                _status.Text.StartsWith("Warte auf", StringComparison.Ordinal) ? UploaderTheme.Amber : UploaderTheme.Bright;
        };
        statusTable.Controls.Add(_status, 0, 1);
        var meters = UploaderTheme.Table(3, UploaderTheme.Panel);
        meters.RowCount = 2;
        meters.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        meters.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        for (var i = 0; i < 3; i++) meters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
        void AddMeter(int column, string title, Label value)
        {
            value.AutoSize = false; value.Dock = DockStyle.Fill;
            value.TextAlign = ContentAlignment.MiddleLeft;
            meters.Controls.Add(UploaderTheme.Label(title, UploaderTheme.Muted, 9), column, 0);
            meters.Controls.Add(value, column, 1);
        }
        AddMeter(0, "Wartend", _pending); AddMeter(1, "Bestätigt", _confirmed); AddMeter(2, "Abgelehnt", _rejected);
        statusTable.Controls.Add(meters, 0, 2);
        statusTable.Controls.Add(_last, 0, 3);
        statusCard.Controls.Add(statusTable);
        t.Controls.Add(statusCard, 0, 2);
        t.Controls.Add(BuildReceiptCard(), 0, 3);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty, BackColor = UploaderTheme.Background };
        UploaderTheme.StyleButton(_sync, true); UploaderTheme.StyleButton(_retry);
        _sync.Margin = new Padding(0, 3, 10, 0); _retry.Margin = new Padding(0, 3, 0, 0);
        actions.Controls.AddRange([_sync, _retry]);
        t.Controls.Add(actions, 0, 4);
        _cleanupNote.AutoSize = false; _cleanupNote.Dock = DockStyle.Fill;
        _cleanupNote.TextAlign = ContentAlignment.MiddleLeft;
        var footer = UploaderTheme.Table(2, UploaderTheme.Background);
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var assembly = typeof(MainForm).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString(3) ?? "unbekannt";
        var versionLabel = UploaderTheme.Label($"v{version}", UploaderTheme.Muted, 9);
        versionLabel.AccessibleName = $"Programmversion {version}";
        versionLabel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        versionLabel.TextAlign = ContentAlignment.BottomRight;
        footer.Controls.Add(_cleanupNote, 0, 0);
        footer.Controls.Add(versionLabel, 1, 0);
        t.Controls.Add(footer, 0, 5);
        Controls.Add(t);
    }

    private Control BuildReceiptCard()
    {
        var card = new UploaderTheme.Card();
        var layout = UploaderTheme.Table(3, UploaderTheme.Panel);
        layout.RowCount = 4;
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 27));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        foreach (var height in new[] { 36, 27, 24, 108 })
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        var title = UploaderTheme.Label("Details zum letzten Exportblock", UploaderTheme.Gold, 11, FontStyle.Bold);
        layout.Controls.Add(title, 0, 0); layout.SetColumnSpan(title, 2);
        UploaderTheme.StyleButton(_history);
        _history.Anchor = AnchorStyles.Right;
        _history.Margin = Padding.Empty;
        layout.Controls.Add(_history, 2, 0);
        _receiptState.AutoSize = false; _receiptState.Dock = DockStyle.Fill;
        _receiptState.TextAlign = ContentAlignment.MiddleLeft;
        layout.Controls.Add(_receiptState, 0, 1); layout.SetColumnSpan(_receiptState, 3);
        var submittedTitle = UploaderTheme.Label("Übermittelte Beobachtungen", UploaderTheme.Gold, 10, FontStyle.Bold);
        layout.Controls.Add(submittedTitle, 0, 2); layout.SetColumnSpan(submittedTitle, 2);
        layout.Controls.Add(UploaderTheme.Label("Änderungen in der Datenbank", UploaderTheme.Gold, 10, FontStyle.Bold), 2, 2);
        foreach (var label in new[] { _submittedLeft, _submittedRight, _dbChanges })
        {
            label.AutoSize = false; label.Dock = DockStyle.Fill;
            label.TextAlign = ContentAlignment.TopLeft;
        }
        layout.Controls.Add(_submittedLeft, 0, 3);
        layout.Controls.Add(_submittedRight, 1, 3);
        layout.Controls.Add(_dbChanges, 2, 3);
        card.Controls.Add(layout);
        return card;
    }

    private static string ReceiptState(UploadReceipt receipt) => receipt.Duplicate == true
        ? "Bereits verarbeitet – Upload bestätigt."
        : "Upload erfolgreich bestätigt.";

    private static string[] SubmittedLines(UploadSummary summary)
    {
        var s = summary.Submitted;
        return new[] { (s.Quests, "Quests"), (s.Items, "Gegenstände"), (s.Npcs, "NPCs und Gegner"),
            (s.Instances, "Instanzen"), (s.Flights, "Flugbeobachtungen"), (s.Stops, "Haltestellenvorschläge"),
            (s.Travel, "Reisebeobachtungen"), (s.MerchantOffers, "Händlerangebote") }
            .Where(item => item.Item1 > 0).Select(item => $"{item.Item1:N0} {item.Item2}").ToArray();
    }

    private static string ChangeText(UploadReceipt receipt)
    {
        if (receipt.Summary is not { } summary) return "Keine Statistik verfügbar.";
        if (receipt.Duplicate == true) return "Bereits importiert.\r\nKeine neuen Änderungen.";
        var c = summary.Changes;
        var lines = new[] { (c.Created, "neue Einträge"), (c.Enriched, "ergänzte Einträge"),
            (c.NewStops, "neue Haltestellenvorschläge (ungeprüft)"), (c.NewTravel, "neue Reisebeobachtungen"),
            (c.NewFlights, "neue Flugbeobachtungen") }
            .Where(item => item.Item1 > 0).Select(item => $"{item.Item1:N0} {item.Item2}").ToArray();
        return lines.Length > 0 ? string.Join(Environment.NewLine, lines) : "Keine neuen oder ergänzten Einträge.";
    }

    private void RefreshReceipt(UploadReceipt? receipt)
    {
        _history.Enabled = receipt is not null;
        _receiptState.ForeColor = receipt is null ? UploaderTheme.Muted : UploaderTheme.Green;
        _receiptState.Text = receipt is null ? "Noch kein Upload bestätigt." : ReceiptState(receipt);
        _submittedRight.Text = "";
        if (receipt?.Summary is not { } summary)
        {
            _submittedLeft.Text = receipt is null ? "–" : "Keine Statistik verfügbar.";
            _dbChanges.Text = receipt is null ? "–" : "Keine Statistik verfügbar.";
            return;
        }
        var lines = SubmittedLines(summary);
        var split = (lines.Length + 1) / 2;
        _submittedLeft.Text = lines.Length == 0 ? "Keine Beobachtungen." : string.Join(Environment.NewLine, lines.Take(split));
        _submittedRight.Text = string.Join(Environment.NewLine, lines.Skip(split));
        _dbChanges.Text = ChangeText(receipt);
    }

    private void ShowHistory()
    {
        IReadOnlyList<UploadReceipt> receipts;
        try { receipts = _queue.ConfirmedUploads(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { _status.Text = "Upload-Verlauf derzeit nicht verfügbar."; return; }
        using var dialog = new Form { Text = "Upload-Verlauf – letzte 100 Bestätigungen",
            StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(660, 540),
            MinimumSize = new Size(540, 450), BackColor = UploaderTheme.Background,
            ForeColor = UploaderTheme.Bright, Icon = _brandIcon, Font = Font, MinimizeBox = false };
        dialog.HandleCreated += (_, _) => UploaderTheme.DarkTitleBar(dialog);
        var layout = UploaderTheme.Table(1, UploaderTheme.Background);
        layout.Padding = new Padding(15);
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 130));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        layout.Controls.Add(UploaderTheme.Label("Bestätigte Exportblöcke", UploaderTheme.Gold, 11, FontStyle.Bold), 0, 0);
        var list = new ListBox { Dock = DockStyle.Fill, BackColor = UploaderTheme.Input,
            ForeColor = UploaderTheme.Bright, IntegralHeight = false, AccessibleName = "Bestätigte Exportblöcke" };
        foreach (var receipt in receipts)
            list.Items.Add($"{receipt.ConfirmedAt.ToLocalTime():g} – {(receipt.Duplicate == true ? "Bereits verarbeitet" : "Bestätigt")}");
        var details = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
            ScrollBars = ScrollBars.Vertical, BackColor = UploaderTheme.Panel, ForeColor = UploaderTheme.Bright,
            BorderStyle = BorderStyle.FixedSingle, AccessibleName = "Importstatistik" };
        list.SelectedIndexChanged += (_, _) =>
        {
            if (list.SelectedIndex < 0) return;
            var receipt = receipts[list.SelectedIndex];
            string[] submitted = receipt.Summary is { } summary ? SubmittedLines(summary) : ["Keine Statistik verfügbar."];
            details.Text = ReceiptState(receipt) + "\r\n\r\nÜbermittelte Beobachtungen:\r\n" +
                (submitted.Length == 0 ? "Keine Beobachtungen." : string.Join(Environment.NewLine, submitted)) +
                "\r\n\r\nÄnderungen in der Datenbank:\r\n" + ChangeText(receipt);
        };
        var close = new Button { Text = "Schließen", AutoSize = true, DialogResult = DialogResult.OK,
            Anchor = AnchorStyles.Right };
        UploaderTheme.StyleButton(close);
        layout.Controls.Add(list, 0, 1); layout.Controls.Add(details, 0, 2);
        layout.Controls.Add(close, 0, 3);
        dialog.Controls.Add(layout); dialog.AcceptButton = close; dialog.CancelButton = close;
        if (list.Items.Count > 0) list.SelectedIndex = 0;
        dialog.ShowDialog(this);
    }

    private void ShowWindow() { Show(); WindowState = FormWindowState.Normal; Activate(); }

    private async void ChooseFolder()
    {
        using var dialog = new FolderBrowserDialog { Description = "WoW Forever-Installationsordner", SelectedPath = _path.Text };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (!InstallationDiscovery.IsValidSelection(dialog.SelectedPath))
        { _status.Text = "Kein gültiger WoW-Ordner gefunden. Bitte den Spielordner auswählen."; return; }
        if (SetFolder(dialog.SelectedPath)) await SyncAsync();
    }

    private bool SetFolder(string path)
    {
        try
        {
            var next = _settings with { WowPath = path };
            next.Save();
            _settings = next;
            _path.Text = next.WowPath;
            _seen.Clear();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { _status.Text = "Einstellungen konnten nicht gespeichert werden."; return false; }
    }

    private async Task DiscoverAsync(bool onlyIfInvalid)
    {
        if (_closing || _cycle is not null || _discovery is not null) return;
        using var discovery = new CancellationTokenSource();
        _discovery = discovery;
        _browse.Enabled = _search.Enabled = _sync.Enabled = _retry.Enabled = false;
        var saved = _settings.WowPath;
        var sync = false;
        try
        {
            _status.Text = "Suche nach WoW-Installationen…";
            var found = await Task.Run(() =>
            {
                if (onlyIfInvalid && InstallationDiscovery.IsValidSelection(saved))
                    return (SavedValid: true, Paths: (IReadOnlyList<string>)Array.Empty<string>());
                return (SavedValid: false, Paths: InstallationDiscovery.Find(
                    WindowsInstallationHints.Get(), WindowsInstallationHints.LocalRoots(), discovery.Token));
            }, discovery.Token);
            discovery.Token.ThrowIfCancellationRequested();
            if (found.SavedValid) { sync = true; return; }
            if (found.Paths.Count == 0)
            { _status.Text = "Kein WoW-Ordner erkannt. Bitte manuell auswählen."; return; }
            var selected = found.Paths.Count == 1 ? found.Paths[0]
                : Visible ? ChooseDetectedFolder(found.Paths) : null;
            if (selected is null)
            { _status.Text = "Mehrere WoW-Ordner gefunden. Bitte einen auswählen."; return; }
            sync = SetFolder(selected);
            if (sync) _status.Text = "WoW-Installationsordner erkannt.";
        }
        catch (OperationCanceledException) when (discovery.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        { if (!_closing) _status.Text = "Automatische Suche nicht verfügbar. Bitte manuell auswählen."; }
        finally
        {
            _discovery = null;
            if (!_closing) _browse.Enabled = _search.Enabled = _sync.Enabled = _retry.Enabled = true;
            if (sync && !_closing) await SyncAsync();
        }
    }

    private string? ChooseDetectedFolder(IReadOnlyList<string> paths)
    {
        using var dialog = new Form { Text = "WoW-Installation auswählen", StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(650, 310), MinimumSize = new Size(590, 290), BackColor = UploaderTheme.Background,
            ForeColor = UploaderTheme.Bright, Icon = _brandIcon, Font = Font, MinimizeBox = false, MaximizeBox = false };
        dialog.HandleCreated += (_, _) => UploaderTheme.DarkTitleBar(dialog);
        var layout = UploaderTheme.Table(1, UploaderTheme.Background);
        layout.Padding = new Padding(15);
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.Controls.Add(UploaderTheme.Label("Mehrere passende Installationen gefunden:", UploaderTheme.Gold, 11, FontStyle.Bold), 0, 0);
        var list = new ListBox { Dock = DockStyle.Fill, BackColor = UploaderTheme.Input, ForeColor = UploaderTheme.Bright,
            HorizontalScrollbar = true, IntegralHeight = false, AccessibleName = "Gefundene WoW-Installationen" };
        list.Items.AddRange(paths.Cast<object>().ToArray());
        var select = new Button { Text = "Übernehmen", AutoSize = true, DialogResult = DialogResult.OK, Enabled = false };
        var cancel = new Button { Text = "Abbrechen", AutoSize = true, DialogResult = DialogResult.Cancel };
        UploaderTheme.StyleButton(select, true); UploaderTheme.StyleButton(cancel);
        list.SelectedIndexChanged += (_, _) => select.Enabled = list.SelectedIndex >= 0;
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        actions.Controls.Add(cancel); actions.Controls.Add(select);
        layout.Controls.Add(list, 0, 1); layout.Controls.Add(actions, 0, 2);
        dialog.Controls.Add(layout);
        dialog.AcceptButton = select; dialog.CancelButton = cancel;
        return dialog.ShowDialog(this) == DialogResult.OK ? list.SelectedItem as string : null;
    }

    private const string PrivacyNotice =
        "Bei aktivierter Automatik werden ausschließlich die vom ForeverBar-Addon bereitgestellten AFD-Exportblöcke " +
        "über HTTPS an azeroth-forever.net übertragen. Der Server erhält dabei auch technisch notwendige Verbindungsdaten (z. B. die IP-Adresse).\n\n" +
        "Einstellungen, Warteschlange und Importbestätigungen bleiben lokal gespeichert. Bei kompatiblem Addon wird nach " +
        "vollständigem Spielende und bestätigtem Upload aller Teile der finalen Sammlung ausschließlich deren Bereich in " +
        "ForeverBar.lua bereinigt; eine lokale Sicherung (.uploader-backup) bleibt erhalten. Während WoW läuft, werden keine " +
        "SavedVariables geändert. Sonstige Einstellungen und unbestätigte Daten bleiben erhalten.\n\n" +
        "Die Automatik ist freiwillig und kann jederzeit deaktiviert werden. Eine installierte ClickOnce-Version prüft vor dem Start " +
        "am HTTPS-Installationsort auf Programmupdates; dabei werden keine AFD-Daten übertragen. Weitere Informationen: PRIVACY.md im öffentlichen " +
        "ForeverBar-Uploader-Repository und die Datenschutzerklärung auf azeroth-forever.net.";

    private void ChangeConsent()
    {
        if (_initializing) return;
        if (_enabled.Checked && !_settings.Enabled &&
            MessageBox.Show(this, PrivacyNotice + "\n\nAutomatischen Upload jetzt erlauben?",
                "Datenschutz – Datenupload erlauben", MessageBoxButtons.YesNo, MessageBoxIcon.Information,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            _initializing = true;
            _enabled.Checked = false;
            _initializing = false;
            return;
        }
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
    private const string RunValue = "ForeverBarUploader";
    private static bool IsClickOnce => StartupCommand.IsClickOnce(
        Environment.GetEnvironmentVariable("ClickOnce_IsNetworkDeployed"));

    private static string? GetStartupCommand() => StartupCommand.Create(
        IsClickOnce, Application.ExecutablePath,
        Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        Environment.GetFolderPath(Environment.SpecialFolder.Windows), File.Exists);

    private static bool IsStartupEnabled()
    {
        try { using var key = Registry.CurrentUser.OpenSubKey(RunKey); return key?.GetValue(RunValue) is string; }
        catch { return false; }
    }

    private bool InitializeStartup()
    {
        if (!IsStartupEnabled()) return false;
        if (!IsClickOnce) return true;
        // Transfer an already enabled startup entry to the stable installed shortcut.
        // On first launch the shortcut might not yet be available; never fall back
        // to the version-specific ClickOnce cache executable.
        try
        {
            var command = GetStartupCommand();
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (command is null)
            {
                key?.DeleteValue(RunValue, false);
                MessageBox.Show(this, "ClickOnce-Startverknüpfung fehlt. Der bisherige Autostart wurde deaktiviert. Bitte nach der Installation erneut aktivieren.", "ForeverBar Uploader", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            if (key?.GetValue(RunValue) is string old && !string.Equals(old, command, StringComparison.Ordinal))
                key.SetValue(RunValue, command);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { MessageBox.Show(this, "Windows-Autostart konnte nicht aktualisiert werden.", "ForeverBar Uploader"); }
        return IsStartupEnabled();
    }

    private void ChangeStartup()
    {
        if (_initializing) return;
        try
        {
            if (_startup.Checked)
            {
                var command = GetStartupCommand();
                if (command is null)
                    throw new InvalidOperationException("ClickOnce-Startverknüpfung fehlt.");
                using var key = Registry.CurrentUser.CreateSubKey(RunKey);
                key.SetValue(RunValue, command);
            }
            else
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
                key?.DeleteValue(RunValue, false);
            }
        }
        catch
        {
            _initializing = true; _startup.Checked = IsStartupEnabled(); _initializing = false;
            _status.Text = "Windows-Autostart konnte nicht geändert werden. Bei ClickOnce muss die Startmenü-Verknüpfung vorhanden sein.";
        }
    }

    private async Task SyncAsync()
    {
        if (_closing || _cycle is not null || _discovery is not null) return;
        if (!_settings.Enabled) { _status.Text = "Pausiert – Upload zuerst erlauben."; RefreshCounts(); return; }
        if (string.IsNullOrWhiteSpace(_settings.WowPath) || !Directory.Exists(_settings.WowPath))
        { _status.Text = "Bitte den WoW-Installationsordner auswählen."; return; }

        using var cycle = new CancellationTokenSource();
        _cycle = cycle;
        _browse.Enabled = _search.Enabled = _sync.Enabled = _retry.Enabled = false;
        var path = _settings.WowPath;
        IReadOnlyList<string>? scan = null;
        try
        {
            _status.Text = "Suche nach neuen Exportblöcken…";
            scan = await Task.Run(() => Collect(path, cycle.Token), cycle.Token);
            var found = scan.Count;
            cycle.Token.ThrowIfCancellationRequested();
            _status.Text = found == 0 ? "Noch keine ForeverBar-Speicherdatei gefunden." : "Suche abgeschlossen.";
            if (DateTimeOffset.UtcNow < _nextAttempt)
            {
                _status.Text = "Warte auf erneuten Übertragungsversuch.";
                return;
            }
            var uploader = new UploadClient(_http, Endpoint);
            var confirmedThisCycle = 0;
            string? rejection = null;
            foreach (var pending in _queue.Pending())
            {
                cycle.Token.ThrowIfCancellationRequested();
                // A missing or mismatched receipt must leave the block on disk.
                string code;
                try { code = _queue.Read(pending); }
                catch (InvalidDataException) { _queue.Reject(pending); rejection = "Prüfsumme ungültig."; continue; }
                _status.Text = "Übertrage AFD-Exportblock…";
                var result = await uploader.SendAsync(code, cycle.Token);
                if (result.Outcome == UploadOutcome.Accepted)
                {
                    _queue.Acknowledge(pending, result.Receipt);
                    confirmedThisCycle++;
                }
                else if (result.Outcome == UploadOutcome.Rejected)
                {
                    _queue.Reject(pending);
                    rejection = result.Message;
                }
                else
                {
                    _nextAttempt = DateTimeOffset.UtcNow + (result.RetryAfter ?? TimeSpan.FromMinutes(1));
                    _status.Text = result.Message;
                    return;
                }
            }
            if (_queue.RejectedCount > 0) _status.Text = rejection is null
                ? "Einige Blöcke wurden abgelehnt und bleiben lokal erhalten."
                : $"Einige Blöcke abgelehnt: {rejection}";
            else if (confirmedThisCycle > 0) _status.Text = $"Upload erfolgreich – {confirmedThisCycle} {(confirmedThisCycle == 1 ? "Exportblock" : "Exportblöcke")} bestätigt.";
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
            if (!_closing && _settings.Enabled && !cycle.IsCancellationRequested && scan is { } collected)
            {
                try
                {
                    var progress = await Task.Run(() => CleanupAfterExit(collected, cycle.Token), cycle.Token);
                    if (!_closing && _settings.Enabled)
                        _cleanupNote.Text = progress;
                }
                catch (OperationCanceledException) when (cycle.IsCancellationRequested) { }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    if (!_closing) _cleanupNote.Text = "Bereinigung verschoben – Daten bleiben erhalten.";
                }
            }
            _cycle = null;
            if (!_closing)
            {
                _browse.Enabled = _search.Enabled = _sync.Enabled = _retry.Enabled = true;
                RefreshCounts();
            }
        }
    }

    private IReadOnlyList<string> Collect(string root, CancellationToken token)
    {
        var files = SavedExports.FindFiles(root);
        // Force a fresh final scan on transition to a stopped game, even if a
        // previous /reload produced an equal-sized file with a similar timestamp.
        var stopped = WindowsInstallationHints.WowStopped();
        if (stopped && _wasWowStopped != true) _seen.Clear();
        _wasWowStopped = stopped;
        foreach (var file in files)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var info = new FileInfo(file);
                var stamp = (info.LastWriteTimeUtc, info.Length);
                if (_seen.TryGetValue(file, out var previous) && previous.Modified == stamp.LastWriteTimeUtc && previous.Length == stamp.Length)
                    continue;
                // A recently written file will be examined on the next timer tick.
                if (DateTime.UtcNow - stamp.LastWriteTimeUtc < TimeSpan.FromSeconds(2)) continue;
                var transport = SavedExports.ReadTransport(file);
                foreach (var code in transport.Blocks)
                {
                    token.ThrowIfCancellationRequested();
                    _queue.Enqueue(code);
                }
                _seen[file] = (stamp.LastWriteTimeUtc, stamp.Length);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.DecoderFallbackException)
            { /* Save in progress or unreadable file: do not mark as seen. */ }
        }
        // Do not keep stamps from an account/installation that was no longer found.
        foreach (var file in _seen.Keys)
            if (!files.Contains(file, StringComparer.OrdinalIgnoreCase)) _seen.TryRemove(file, out _);
        return files;
    }

    private string CleanupAfterExit(IReadOnlyList<string> files, CancellationToken token)
    {
        if (!WindowsInstallationHints.WowStopped()) return "Upload nach /reload möglich – Bereinigung nach Spielende.";
        var cleaned = 0;
        var waiting = false;
        var deferred = false;
        foreach (var file in files)
        {
            token.ThrowIfCancellationRequested();
            var result = OfflineCleanup.TryClean(file, _queue, WindowsInstallationHints.WowStopped, token);
            switch (result)
            {
                case CleanupResult.Cleaned: cleaned++; _seen.TryRemove(file, out _); break;
                case CleanupResult.WaitingForUpload: waiting = true; _seen.TryRemove(file, out _); break;
                case CleanupResult.Deferred: deferred = true; break;
            }
        }
        if (deferred) return "Bereinigung verschoben – Daten bleiben erhalten.";
        if (waiting) return "Bereinigung wartet auf den letzten bestätigten Upload.";
        if (cleaned > 0) return "Bestätigte Addon-Daten wurden nach Spielende bereinigt.";
        return "Upload nach /reload; Bereinigung erst nach Spielende.";
    }

    private void RefreshCounts()
    {
        try
        {
            _pending.Text = _queue.PendingCount.ToString();
            _confirmed.Text = _queue.SentCount.ToString();
            _rejected.Text = _queue.RejectedCount.ToString();
            var latest = _queue.ConfirmedUploads(1).FirstOrDefault();
            _last.Text = $"Letzter bestätigter Upload: {latest?.ConfirmedAt.ToLocalTime().ToString("g") ?? "–"}";
            RefreshReceipt(latest);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _pending.Text = _confirmed.Text = _rejected.Text = "–"; _last.Text = "Warteschlange derzeit nicht verfügbar."; RefreshReceipt(null); }
    }
}

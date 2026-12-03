using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        string? bundledRoot;
        try { bundledRoot = EmbeddedPortable.Extract(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            if (args is not ["--ui-smoke"])
                MessageBox.Show($"Could not prepare the portable runtime.\n\n{e.Message}", "iPhone Recovery", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
        using var iconStream = typeof(Program).Assembly.GetManifestResourceStream("iPhoneRecovery.Icon")!;
        using var icon = new Icon(iconStream);
        using var form = new RecoveryForm(bundledRoot) { Icon = icon };
        if (args is ["--ui-smoke"])
        {
            using var timer = new System.Windows.Forms.Timer { Interval = 500 };
            var shown = false;
            var aboutVerified = false;
            var progressVerified = false;
            IEnumerable<Control> ControlsIn(Control parent) => parent.Controls.Cast<Control>()
                .SelectMany(control => new[] { control }.Concat(ControlsIn(control)));
            form.Shown += (_, _) =>
            {
                shown = form.Visible && form.IsHandleCreated;
                form.BeginInvoke(() =>
                {
                    progressVerified = form.VerifyProgressDisplay();
                    timer.Start();
                    ControlsIn(form).OfType<Button>().SingleOrDefault(button => button.Text == "About")?.PerformClick();
                    form.Close();
                });
            };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                if (form.OwnedForms.SingleOrDefault(window => window.Visible && window.Text == "About iPhone Recovery") is not { } about) return;
                var controls = ControlsIn(about).ToArray();
                aboutVerified = controls.Any(control => control.Text.Contains("Majed-allababedi", StringComparison.Ordinal)) &&
                    controls.OfType<LinkLabel>().Any(link => link.Text == "https://github.com/Majed-allababedi/iphone-recovery") &&
                    controls.Any(control => control.Text.Contains("storage", StringComparison.OrdinalIgnoreCase));
                about.Close();
            };
            Application.Run(form);
            return shown && aboutVerified && progressVerified ? 0 : 1;
        }
        Application.Run(form);
        return 0;
    }
}

sealed class RecoveryForm : Form
{
    readonly TextBox ecid = new() { Dock = DockStyle.Fill, PlaceholderText = "0x…" };
    readonly TextBox ipsw = new() { Dock = DockStyle.Fill };
    readonly TextBox restoreLog = new() { Dock = DockStyle.Fill, PlaceholderText = "Optional; use a prior attempt with this IPSW" };
    readonly TextBox size = new() { Dock = DockStyle.Fill };
    readonly TextBox python = new() { Dock = DockStyle.Fill };
    readonly TextBox output = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font(FontFamily.GenericMonospace, 9) };
    readonly Label status = new() { Dock = DockStyle.Fill, Text = "Ready", AutoSize = true };
    readonly Label phaseStatus = new() { Dock = DockStyle.Fill, Text = "Update progress: —", AutoSize = true };
    readonly ProgressBar phaseBar = new() { Dock = DockStyle.Fill, Height = 16, AccessibleName = "Update phase progress" };
    readonly string root;
    string? capturedLog;
    bool running;
    const uint Continuous = 0x80000000;
    const uint SystemRequired = 0x00000001;

    [DllImport("kernel32.dll")]
    static extern uint SetThreadExecutionState(uint flags);

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (running && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            status.Text = "Wait for the current command to finish.";
        }
    }

    public RecoveryForm(string? bundledRoot)
    {
        root = bundledRoot ?? FindWorkspace();
        Text = "Storage Recovery";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(800, 560);
        MinimumSize = new Size(720, 460);
        AutoScaleMode = AutoScaleMode.Dpi;
        var embeddedPython = Path.Combine(root, "python", "python.exe");
        python.Text = Environment.GetEnvironmentVariable("STORAGE_RECOVERY_PYTHON") ??
            (File.Exists(embeddedPython) ? embeddedPython : "python.exe");
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 3 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        Controls.Add(layout);
        void Field(string title, Control edit, Button? button = null)
        {
            var row = layout.RowCount++;
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(new Label { Text = title, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
            layout.Controls.Add(edit, 1, row);
            if (button is not null) layout.Controls.Add(button, 2, row);
        }
        void FullRow(Control control, bool fill = false)
        {
            var row = layout.RowCount++;
            layout.RowStyles.Add(fill ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(control, 0, row);
            layout.SetColumnSpan(control, 3);
        }
        Button Action(string text, Action execute)
        {
            var button = new Button { Text = text, AutoSize = true };
            button.Click += (_, _) => execute();
            return button;
        }
        void ClearCapturedLog()
        {
            if (capturedLog is not null && restoreLog.Text == capturedLog) restoreLog.Clear();
            capturedLog = null;
        }
        ipsw.TextChanged += (_, _) => { size.Clear(); ClearCapturedLog(); };
        ecid.TextChanged += (_, _) => { size.Clear(); ClearCapturedLog(); };
        restoreLog.TextChanged += (_, _) => size.Clear();
        Field("Device ECID", ecid, Action("Query Recovery", async () =>
        {
            var result = await Run(Workflow.Query(root));
            var value = Regex.Match(result, @"(?im)^ECID:\s*(0x[0-9a-f]+)\s*$");
            if (value.Success) ecid.Text = value.Groups[1].Value;
        }));
        Field("Signed IPSW", ipsw, Action("Browse…", () => Browse(ipsw, "IPSW firmware (*.ipsw)|*.ipsw|All files (*.*)|*.*")));
        Field("Restore log", restoreLog, Action("Browse…", () => Browse(restoreLog, "Restore logs (*.log)|*.log|All files (*.*)|*.*")));
        Field("Python executable", python, Action("Browse…", () => Browse(python, "Programs (*.exe)|*.exe")));
        Field("Declared size (MiB)", size, Action("Suggest Size", async () =>
        {
            if (running || !Need(ipsw, "Select an IPSW first.")) return;
            var selected = ipsw.Text.Trim();
            var log = restoreLog.Text.Trim();
            size.Clear();
            var result = await Run(Workflow.Suggest(root, python.Text.Trim(), selected, log));
            var value = Regex.Match(result, @"(?m)^IDEVICERESTORE_CRYPTEX_SIZE_MIB=(\d+)\s*$");
            if (value.Success && selected == ipsw.Text.Trim() && log == restoreLog.Text.Trim()) size.Text = value.Groups[1].Value;
        }));
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        actions.Controls.Add(Action("Update without override", async () => await Update(null)));
        actions.Controls.Add(Action("Update with override", async () =>
        {
            if (!ulong.TryParse(size.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var mib) || mib == 0)
            {
                status.Text = "Enter a positive whole number in MiB.";
                size.Focus();
                return;
            }
            await Update(mib.ToString(CultureInfo.InvariantCulture));
        }));
        actions.Controls.Add(Action("About", ShowAbout));
        FullRow(actions);
        FullRow(new Label { AutoSize = true, Text = "No restore log? Start with Update without override to capture one automatically." });
        FullRow(new Label { AutoSize = true, Text = "Both update buttons write to the phone. Data preservation is not guaranteed." });
        FullRow(status);
        FullRow(phaseStatus);
        FullRow(phaseBar);
        FullRow(output, true);
    }

    void ShowPhaseProgress(string phase, int percent)
    {
        var text = $"{phase} — {percent}% of phase";
        if (phaseStatus.Text == text) return;
        phaseBar.Style = ProgressBarStyle.Continuous;
        phaseBar.Value = percent;
        phaseStatus.Text = text;
    }

    void DisplayToolLine(string line, bool restoreStdout)
    {
        if (restoreStdout)
        {
            if (RestoreDisplay.ParseProgress(line) is { } sample)
            {
                ShowPhaseProgress(sample.Phase, sample.Percent);
                return;
            }
            if (RestoreDisplay.IsTransferSample(line)) return;
        }
        if (output.TextLength > 400000)
        {
            output.Select(0, 100000);
            output.SelectedText = "";
        }
        output.AppendText(line + Environment.NewLine);
    }

    internal bool VerifyProgressDisplay()
    {
        for (var i = 0; i < 2000; i++) DisplayToolLine("Cryptex1,SystemOS:   0.9", true);
        DisplayToolLine("progress: 7 0.930000", true);
        DisplayToolLine("ERROR: example diagnostic", false);
        var verified = phaseBar.Visible && phaseBar.Value == 93 && phaseStatus.Text == "Sending restore image — 93% of phase" &&
            output.Text.TrimEnd() == "ERROR: example diagnostic";
        output.Clear();
        return verified;
    }

    void ShowAbout()
    {
        const string repository = "https://github.com/Majed-allababedi/iphone-recovery";
        using var dialog = new Form
        {
            Text = "About iPhone Recovery", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, AutoScaleMode = AutoScaleMode.Dpi
        };
        var content = new FlowLayoutPanel
        {
            AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(16)
        };
        content.Controls.Add(new Label { AutoSize = true, Text = "Windows port by Majed Allababedi (@Majed-allababedi)" });
        content.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(390, 0),
            Text = "Attempts to update an iPhone stuck in Recovery after an iOS update failed because storage was nearly full. Based on 3SENN's recovery method. Data preservation is not guaranteed." });
        var link = new LinkLabel { AutoSize = true, Text = repository };
        link.LinkClicked += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(repository) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception)
            {
                MessageBox.Show(dialog, repository, "Repository", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        };
        content.Controls.Add(link);
        var close = new Button { AutoSize = true, Text = "Close", DialogResult = DialogResult.OK };
        content.Controls.Add(close);
        dialog.Controls.Add(content);
        dialog.AcceptButton = dialog.CancelButton = close;
        dialog.ShowDialog(this);
    }

    static string FindWorkspace()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "tools", "suggest_cryptex_size.py"))) return dir.FullName;
        return AppContext.BaseDirectory;
    }

    static void Browse(TextBox field, string filter)
    {
        using var dialog = new OpenFileDialog { Filter = filter };
        if (dialog.ShowDialog() == DialogResult.OK) field.Text = dialog.FileName;
    }

    bool Need(TextBox field, string message)
    {
        if (!string.IsNullOrWhiteSpace(field.Text)) return true;
        status.Text = message;
        field.Focus();
        return false;
    }

    async Task Update(string? value)
    {
        if (running || !Need(ecid, "Query or enter the device ECID first.") || !Need(ipsw, "Select an IPSW first.")) return;
        var device = ecid.Text.Trim();
        var image = ipsw.Text.Trim();
        var previousLog = restoreLog.Text;
        var logName = value is null ? $"restore_{Guid.NewGuid():N}.log" : null;
        var info = Workflow.Update(root, device, image, value, logName);
        await Run(info, keepAwake: true);
        if (logName is null) return;

        var path = Path.Combine(info.WorkingDirectory, logName);
        if (!File.Exists(path))
        {
            output.AppendText("No restore log was created for this attempt.\r\n");
            return;
        }
        if (device != ecid.Text.Trim() || image != ipsw.Text.Trim() || previousLog != restoreLog.Text)
        {
            output.AppendText($"Restore log saved (selection changed): {path}\r\n");
            return;
        }

        capturedLog = path;
        restoreLog.Text = path;
        output.AppendText($"Restore log selected: {path}\r\n");
        try
        {
            if (Workflow.ShouldSuggestOverride(File.ReadLines(path)))
                output.AppendText("Storage preallocation failed at install_splat. Click Suggest Size, then review the value before choosing Update with override.\r\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            output.AppendText($"Could not inspect the restore log: {e.Message}\r\n");
        }
    }

    async Task<string> Run(ProcessStartInfo info, bool keepAwake = false)
    {
        if (running) { status.Text = "A command is already running."; return ""; }
        running = true;
        status.Text = $"Running {Path.GetFileName(info.FileName)}…";
        if (keepAwake)
        {
            phaseBar.Value = 0;
            phaseBar.Style = ProgressBarStyle.Marquee;
            phaseStatus.Text = "Waiting for update progress…";
        }
        output.AppendText($"\r\n> {Path.GetFileName(info.FileName)}\r\nWorking folder: {info.WorkingDirectory}\r\n");
        var stdout = new System.Text.StringBuilder();
        var restoreFinished = false;
        async Task Pump(StreamReader reader, bool capture)
        {
            while (await reader.ReadLineAsync() is { } line)
            {
                if (capture && !keepAwake) stdout.AppendLine(line);
                if (keepAwake && line.TrimEnd() == "Status: Restore Finished") restoreFinished = true;
                DisplayToolLine(line, restoreStdout: keepAwake && capture);
            }
        }
        try
        {
            if (keepAwake && SetThreadExecutionState(Continuous | SystemRequired) == 0)
                output.AppendText("Windows did not accept the keep-awake request.\r\n");
            using var process = Process.Start(info) ?? throw new InvalidOperationException("Could not launch the tool.");
            await Task.WhenAll(Pump(process.StandardOutput, true), Pump(process.StandardError, false), process.WaitForExitAsync());
            status.Text = $"Exit code: {process.ExitCode}";
            if (keepAwake)
            {
                if (process.ExitCode == 0 && restoreFinished)
                {
                    phaseBar.Style = ProgressBarStyle.Continuous;
                    phaseBar.Value = 100;
                    phaseStatus.Text = "Restore finished — 100%";
                }
                else
                {
                    phaseStatus.Text = process.ExitCode == 0 ? "Restore completion not reported; check the log." : "Update failed; check the log.";
                    phaseBar.Value = 0;
                }
            }
            return process.ExitCode == 0 ? stdout.ToString() : "";
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException or ArgumentException)
        {
            status.Text = "Tool could not run.";
            if (keepAwake) phaseStatus.Text = "Update progress unavailable.";
            output.AppendText(e.Message + "\r\n");
            return "";
        }
        finally
        {
            if (keepAwake)
            {
                phaseBar.Style = ProgressBarStyle.Continuous;
                SetThreadExecutionState(Continuous);
            }
            running = false;
        }
    }
}

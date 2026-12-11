using MimuMon.Core.Config;
using MimuMon.Core.Models;
using MimuMon.Core.Service;

namespace MimuMon.Settings;

public sealed class MainForm : Form
{
    private string _lang = "zh";

    private readonly Label _lblPort = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label _lblBind = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label _lblCache = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label _lblRate = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label _lblBurst = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label _lblService = new() { AutoSize = true, Anchor = AnchorStyles.Left };

    private readonly NumericUpDown _port = new() { Minimum = 1, Maximum = 65535, Value = 18888, Width = 120 };
    private readonly TextBox _bind = new() { Text = "0.0.0.0", Width = 220 };
    private readonly NumericUpDown _cacheTtl = new() { Minimum = 100, Maximum = 10000, Value = 800, Width = 120 };
    private readonly NumericUpDown _rate = new() { Minimum = 1, Maximum = 1000, Value = 5, Width = 120 };
    private readonly NumericUpDown _burst = new() { Minimum = 1, Maximum = 1000, Value = 10, Width = 120 };
    private readonly CheckBox _autoStart = new() { AutoSize = true, Checked = true };
    private readonly Label _status = new() { AutoSize = true };
    private readonly Label _configPath = new() { AutoSize = true, MaximumSize = new Size(420, 0) };
    private readonly TextBox _serviceExe = new() { Width = 300 };
    private readonly Button _browse = new() { AutoSize = true };
    private readonly Button _save = new() { AutoSize = true };
    private readonly Button _install = new() { AutoSize = true };
    private readonly Button _start = new() { AutoSize = true };
    private readonly Button _stop = new() { AutoSize = true };
    private readonly Button _uninstall = new() { AutoSize = true };
    private readonly Button _refresh = new() { AutoSize = true };
    private readonly Button _btnLang = new() { AutoSize = true };

    public MainForm()
    {
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(500, 450);
        Font = new Font("Segoe UI", 9.75f);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            ColumnCount = 2,
            RowCount = 13
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        void AddRow(Label label, Control control, int row)
        {
            layout.Controls.Add(label, 0, row);
            layout.Controls.Add(control, 1, row);
        }

        AddRow(_lblPort, _port, 0);
        AddRow(_lblBind, _bind, 1);
        AddRow(_lblCache, _cacheTtl, 2);
        AddRow(_lblRate, _rate, 3);
        AddRow(_lblBurst, _burst, 4);

        layout.Controls.Add(_autoStart, 1, 5);

        var exeRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        exeRow.Controls.Add(_serviceExe);
        exeRow.Controls.Add(_browse);
        AddRow(_lblService, exeRow, 6);

        layout.Controls.Add(_status, 0, 7);
        layout.SetColumnSpan(_status, 2);
        layout.Controls.Add(_configPath, 0, 8);
        layout.SetColumnSpan(_configPath, 2);

        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Fill };
        actions.Controls.AddRange([_save, _install, _start, _stop, _uninstall, _refresh, _btnLang]);
        layout.Controls.Add(actions, 0, 9);
        layout.SetColumnSpan(actions, 2);

        Controls.Add(layout);

        _browse.Click += (_, _) => BrowseService();
        _save.Click += (_, _) => SaveAndApply();
        _install.Click += (_, _) => InstallService();
        _start.Click += (_, _) => RunAction(WindowsServiceManager.Start);
        _stop.Click += (_, _) => RunAction(WindowsServiceManager.Stop);
        _uninstall.Click += (_, _) => RunAction(WindowsServiceManager.Uninstall);
        _refresh.Click += (_, _) => RefreshStatus();
        _btnLang.Click += (_, _) =>
        {
            _lang = _lang == "zh" ? "en" : "zh";
            ApplyLanguage();
            PersistLangOnly();
        };

        LoadConfig();
        GuessServicePath();
        ApplyLanguage();
        RefreshStatus();
    }

    private string T(string zh, string en) => _lang == "en" ? en : zh;

    private void ApplyLanguage()
    {
        Text = T("mimu-mon 设置", "mimu-mon Settings");
        _lblPort.Text = T("端口", "Port");
        _lblBind.Text = T("绑定地址", "Bind address");
        _lblCache.Text = T("缓存 TTL (ms)", "Cache TTL (ms)");
        _lblRate.Text = T("限流 / 秒", "Rate limit / sec");
        _lblBurst.Text = T("限流突发", "Rate burst");
        _autoStart.Text = T("开机自动启动服务", "Start service at boot");
        _lblService.Text = T("服务程序", "Service binary");
        _browse.Text = T("浏览…", "Browse…");
        _save.Text = T("保存并应用", "Save & apply");
        _install.Text = T("安装服务", "Install service");
        _start.Text = T("启动", "Start");
        _stop.Text = T("停止", "Stop");
        _uninstall.Text = T("卸载服务", "Uninstall");
        _refresh.Text = T("刷新状态", "Refresh");
        _btnLang.Text = _lang == "en" ? "中文" : "English";
        _configPath.Text = T("配置: ", "Config: ") + AppConfig.ConfigPath;
        RefreshStatus();
    }

    private string StatusText(string key) => key switch
    {
        "not_installed" => T("未安装", "Not installed"),
        "running" => T("运行中", "Running"),
        "stopped" => T("已停止", "Stopped"),
        "starting" => T("正在启动", "Starting"),
        "stopping" => T("正在停止", "Stopping"),
        _ => T("未知", "Unknown")
    };

    private void LoadConfig()
    {
        var cfg = AppConfig.LoadOrCreate();
        cfg.Normalize();
        _port.Value = cfg.Port;
        _bind.Text = cfg.Bind;
        _cacheTtl.Value = cfg.CacheTtlMs;
        _rate.Value = (decimal)cfg.RateLimitPerSec;
        _burst.Value = (decimal)cfg.RateLimitBurst;
        _autoStart.Checked = cfg.AutoStart;
        _lang = cfg.UiLang == "en" ? "en" : "zh";
    }

    private void PersistLangOnly()
    {
        try
        {
            var cfg = AppConfig.LoadOrCreate();
            cfg.UiLang = _lang;
            cfg.Save();
        }
        catch
        {
            // ignore
        }
    }

    private void GuessServicePath()
    {
        var beside = Path.Combine(AppContext.BaseDirectory, "MimuMon.Service.exe");
        if (File.Exists(beside))
        {
            _serviceExe.Text = beside;
            return;
        }

        var candidate = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..",
            "MimuMon.Service", "bin", "Release", "net8.0-windows", "MimuMon.Service.exe"));
        if (File.Exists(candidate))
            _serviceExe.Text = candidate;
    }

    private void BrowseService()
    {
        using var dlg = new OpenFileDialog
        {
            Filter = T("可执行文件|*.exe", "Executable|*.exe"),
            Title = T("选择 MimuMon.Service.exe", "Select MimuMon.Service.exe")
        };
        if (dlg.ShowDialog(this) == DialogResult.OK)
            _serviceExe.Text = dlg.FileName;
    }

    private AppConfig ReadUiConfig()
    {
        var cfg = new AppConfig
        {
            Port = (int)_port.Value,
            Bind = _bind.Text.Trim(),
            CacheTtlMs = (int)_cacheTtl.Value,
            RateLimitPerSec = (double)_rate.Value,
            RateLimitBurst = (double)_burst.Value,
            AutoStart = _autoStart.Checked,
            UiLang = _lang
        };
        cfg.Normalize();
        return cfg;
    }

    private void SaveAndApply()
    {
        try
        {
            var cfg = ReadUiConfig();
            cfg.Save();
            UrlAcl.Ensure(cfg.Bind, cfg.Port);

            if (WindowsServiceManager.IsInstalled())
            {
                WindowsServiceManager.SetStartType(cfg.AutoStart);
                WindowsServiceManager.Restart();
            }

            var msg = WindowsServiceManager.IsInstalled()
                ? T("配置已保存。服务已重启。", "Settings saved. Service restarted.")
                : T("配置已保存。请先安装并启动服务。", "Settings saved. Please install and start the service.");
            MessageBox.Show(this, msg, "mimu-mon", MessageBoxButtons.OK, MessageBoxIcon.Information);
            RefreshStatus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, T("保存失败", "Save failed"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void InstallService()
    {
        try
        {
            var cfg = ReadUiConfig();
            cfg.Save();
            var exe = _serviceExe.Text.Trim();
            if (!File.Exists(exe))
                throw new FileNotFoundException(T("请指定有效的 MimuMon.Service.exe 路径", "Select a valid MimuMon.Service.exe"));

            UrlAcl.Ensure(cfg.Bind, cfg.Port);
            WindowsServiceManager.Install(exe, cfg.AutoStart);
            WindowsServiceManager.Start();
            MessageBox.Show(this,
                T("服务已安装并启动。", "Service installed and started."),
                "mimu-mon", MessageBoxButtons.OK, MessageBoxIcon.Information);
            RefreshStatus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this,
                ex.Message + "\n\n" + T("提示：安装服务通常需要以管理员身份运行本设置程序。",
                    "Tip: installing the service usually requires running Settings as Administrator."),
                T("安装失败", "Install failed"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void RunAction(Action action)
    {
        try
        {
            action();
            RefreshStatus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, T("操作失败", "Operation failed"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void RefreshStatus()
    {
        var key = WindowsServiceManager.GetStatusKey();
        _status.Text = T("服务状态: ", "Service: ") + StatusText(key) + "  |  " + AppInfo.ServiceName;
    }
}

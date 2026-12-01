using System.Runtime.InteropServices;
using System.Text.Json;
using CallBell.Config;
using CallBell.Core.Entities;
using CallBell.Core.Models;
using CallBell.Data.Repositories;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace CallBell.MonitorApp;

public sealed class MonitorMainForm : Form
{
    private const string ProfileFileName = "monitor-selection.json";
    private const uint ExecutionContinuous = 0x80000000;
    private const uint ExecutionSystemRequired = 0x00000001;
    private const uint ExecutionDisplayRequired = 0x00000002;

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern uint SetThreadExecutionState(uint flags);

    private readonly CallBellSettings _settings;
    private readonly MasterDataRepository _masterDataRepository;
    private readonly RequestRepository _requestRepository;
    private readonly WebView2 _webView = new();
    private readonly System.Windows.Forms.Timer _refreshTimer = new();

    private FileSystemWatcher? _triggerWatcher;
    private List<Sector> _sectorOptions = [];
    private int _selectedSectorId;
    private bool _boardReady;
    private bool _keepAwake;
    private bool _hasLoadedBoard;
    private int _lastLatestOpenRequestId;

    public MonitorMainForm(
        CallBellSettings settings,
        MasterDataRepository masterDataRepository,
        RequestRepository requestRepository)
    {
        _settings = settings;
        _masterDataRepository = masterDataRepository;
        _requestRepository = requestRepository;

        Text = "CallBell - Monitor / モニター";
        WindowState = FormWindowState.Maximized;
        BackColor = Color.Black;

        BuildLayout();

        _refreshTimer.Interval = settings.MonitorRefreshSeconds * 1000;
        _refreshTimer.Tick += async (_, _) => await RefreshBoardAsync();
    }

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        await LoadSectorsAsync();
        await InitializeWebViewAsync();
        ConfigureTriggerWatcher();
        _refreshTimer.Start();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _refreshTimer.Stop();
        if (_keepAwake)
        {
            SetThreadExecutionState(ExecutionContinuous);
        }
        _triggerWatcher?.Dispose();
        base.OnFormClosed(e);
    }

    private void BuildLayout()
    {
        _webView.Dock = DockStyle.Fill;
        Controls.Add(_webView);
    }

    private async Task InitializeWebViewAsync()
    {
        await _webView.EnsureCoreWebView2Async();
        var core = _webView.CoreWebView2;
        core.Settings.IsWebMessageEnabled = true;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreDevToolsEnabled = false;
        core.WebMessageReceived += CoreOnWebMessageReceived;
        core.SetVirtualHostNameToFolderMapping(
            "app",
            Path.Combine(Application.StartupPath, "ui", "monitor-board"),
            CoreWebView2HostResourceAccessKind.Allow);
        core.NavigationCompleted += async (_, _) =>
        {
            _boardReady = true;
            SendKeepAwakeState();
            await RefreshBoardAsync();
        };
        core.Navigate("https://app/index.html");
    }

    private async Task LoadSectorsAsync()
    {
        _sectorOptions =
        [
            new Sector { Id = 0, Code = "ALL", NamePt = "Todos os setores", NameJp = "全部門", IsActive = true }
        ];
        _sectorOptions.AddRange((await _masterDataRepository.GetSectorsAsync()).Where(x => x.IsActive));

        var profile = AppSettingsProvider.LoadProfile<MonitorSelectionProfile>(_settings, ProfileFileName);
        if (profile?.KeepAwake == true)
        {
            ApplyKeepAwake(true);
        }
        if (profile is not null && _sectorOptions.Any(x => x.Id == profile.SectorId))
        {
            _selectedSectorId = profile.SectorId;
        }
    }

    private void SaveSelection()
    {
        AppSettingsProvider.SaveProfile(_settings, ProfileFileName, new MonitorSelectionProfile
        {
            SectorId = _selectedSectorId,
            KeepAwake = _keepAwake
        });
    }

    private bool ApplyKeepAwake(bool enabled)
    {
        var flags = enabled
            ? ExecutionContinuous | ExecutionSystemRequired | ExecutionDisplayRequired
            : ExecutionContinuous;
        if (SetThreadExecutionState(flags) == 0)
        {
            MessageBox.Show(this, "O Windows não conseguiu aplicar a opção de energia. / 電源設定を適用できませんでした。", Text);
            return false;
        }

        _keepAwake = enabled;
        return true;
    }

    private void SendKeepAwakeState()
    {
        _webView.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "keepAwake", enabled = _keepAwake }));
    }

    private async Task RefreshBoardAsync()
    {
        if (!_boardReady || _webView.CoreWebView2 is null)
        {
            return;
        }

        try
        {
            var snapshot = await _requestRepository.GetMonitorSnapshotAsync(
                _settings.MonitorBoardTitle,
                _selectedSectorId > 0 ? _selectedSectorId : null);

            var playAlert = _hasLoadedBoard
                && snapshot.LatestOpenRequestId > _lastLatestOpenRequestId
                && snapshot.TotalOpenRequests > 0;

            _lastLatestOpenRequestId = Math.Max(_lastLatestOpenRequestId, snapshot.LatestOpenRequestId);
            _hasLoadedBoard = true;

            var payload = JsonSerializer.Serialize(new
            {
                type = "board",
                playAlert,
                data = new
                {
                    title = snapshot.BoardTitle,
                    sectorLabel = snapshot.SectorLabel,
                    sectors = _sectorOptions.Select(x => new
                    {
                        id = x.Id,
                        name = string.IsNullOrWhiteSpace(x.NameJp) || x.NameJp == x.NamePt
                            ? x.NamePt
                            : $"{x.NamePt} / {x.NameJp}"
                    }),
                    selectedSectorId = _selectedSectorId,
                    generatedAt = snapshot.GeneratedAtUtc.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss"),
                    totalOpenRequests = snapshot.TotalOpenRequests,
                    requests = snapshot.Requests.Select(card => new
                    {
                        requestId = card.RequestId,
                        ticketNumber = card.TicketNumber,
                        sectorNamePt = card.SectorNamePt,
                        sectorNameJp = card.SectorNameJp,
                        workAreaNamePt = card.WorkAreaNamePt,
                        workAreaNameJp = card.WorkAreaNameJp,
                        reasonNamePt = card.ReasonNamePt,
                        reasonNameJp = card.ReasonNameJp,
                        machineCode = card.MachineCode ?? string.Empty,
                        machineNamePt = card.MachineNamePt ?? string.Empty,
                        machineNameJp = card.MachineNameJp ?? string.Empty,
                        requestedByFjCode = card.RequestedByFjCode,
                        requestedAt = card.RequestedAtUtc.LocalDateTime.ToString("HH:mm"),
                        openMinutes = Math.Max(0, (long)(snapshot.GeneratedAtUtc - card.RequestedAtUtc).TotalMinutes)
                    })
                }
            });

            _webView.CoreWebView2.PostWebMessageAsJson(payload);
            await _webView.CoreWebView2.ExecuteScriptAsync($"window.renderMonitorBoard?.({payload});");
            Text = $"CallBell - Monitor / モニター | Atualizado / 更新 {DateTime.Now:HH:mm:ss} | Abertos / 未対応: {snapshot.TotalOpenRequests}";
        }
        catch (Exception ex)
        {
            Text = $"CallBell - Monitor / モニター | {ex.Message}";
        }
    }

    private async void CoreOnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var document = JsonDocument.Parse(e.WebMessageAsJson);
            var root = document.RootElement;
            if (e.Source != "https://app/index.html" || !root.TryGetProperty("type", out var typeElement))
            {
                return;
            }

            if (typeElement.GetString() == "keepAwake")
            {
                if (ApplyKeepAwake(root.GetProperty("enabled").GetBoolean()))
                {
                    try
                    {
                        SaveSelection();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, $"Não foi possível salvar a preferência. / 設定を保存できませんでした。\n{ex.Message}", Text);
                    }
                }
                SendKeepAwakeState();
                return;
            }

            if (typeElement.GetString() != "sectorSelection")
            {
                return;
            }

            if (!root.TryGetProperty("sectorId", out var sectorIdElement))
            {
                return;
            }

            var sectorId = sectorIdElement.GetInt32();
            if (_selectedSectorId == sectorId)
            {
                return;
            }

            _selectedSectorId = sectorId;
            SaveSelection();
            _hasLoadedBoard = false;
            await RefreshBoardAsync();
        }
        catch
        {
        }
    }

    private void ConfigureTriggerWatcher()
    {
        Directory.CreateDirectory(_settings.TriggerDirectory);
        _triggerWatcher = new FileSystemWatcher(_settings.TriggerDirectory)
        {
            Filter = "*.trigger",
            IncludeSubdirectories = false,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.CreationTime | NotifyFilters.LastWrite,
            EnableRaisingEvents = true
        };

        _triggerWatcher.Created += TriggerWatcherOnChanged;
        _triggerWatcher.Changed += TriggerWatcherOnChanged;
        _triggerWatcher.Renamed += TriggerWatcherOnChanged;
    }

    private void TriggerWatcherOnChanged(object sender, FileSystemEventArgs e)
    {
        if (!IsHandleCreated)
        {
            return;
        }

        BeginInvoke(new Action(async () =>
        {
            await Task.Delay(150);
            await RefreshBoardAsync();
        }));
    }
}

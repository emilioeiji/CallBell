using CallBell.Config;
using CallBell.Core.Entities;
using CallBell.Core.Models;
using CallBell.Data.Repositories;
using CallBell.Data.Services;

namespace CallBell.AttendantApp;

public sealed class AttendantMainForm : Form
{
    private const string ProfileFileName = "attendant-selection.json";

    private readonly CallBellSettings _settings;
    private readonly MasterDataRepository _masterDataRepository;
    private readonly RequestRepository _requestRepository;
    private readonly CallBellRequestService _requestService;
    private readonly System.Windows.Forms.Timer _refreshTimer = new();

    private readonly ComboBox _cboSector = new();
    private readonly Button _btnRefresh = new();
    private readonly Label _lblSummary = new();
    private readonly DataGridView _grid = new();
    private readonly TableLayoutPanel _rootLayout = new();
    private readonly TableLayoutPanel _filtersLayout = new();

    private Control? _sectorFilter;
    private Control? _refreshFilter;
    private Control? _summaryPanel;

    private IReadOnlyList<Sector> _sectors = Array.Empty<Sector>();

    public AttendantMainForm(
        CallBellSettings settings,
        MasterDataRepository masterDataRepository,
        RequestRepository requestRepository,
        CallBellRequestService requestService)
    {
        _settings = settings;
        _masterDataRepository = masterDataRepository;
        _requestRepository = requestRepository;
        _requestService = requestService;

        Text = "CallBell - Atendimento / 対応";
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(720, 600);
        BackColor = Color.FromArgb(243, 246, 250);
        Font = new Font("Segoe UI", 10F, FontStyle.Regular, GraphicsUnit.Point);

        BuildLayout();
        SizeChanged += (_, _) => ApplyResponsiveLayout();
        ApplyResponsiveLayout();

        _refreshTimer.Interval = settings.MonitorRefreshSeconds * 1000;
        _refreshTimer.Tick += async (_, _) => await RefreshRequestsAsync();
    }

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        await LoadSectorsAsync();
        _refreshTimer.Start();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _refreshTimer.Stop();
        base.OnFormClosed(e);
    }

    private void BuildLayout()
    {
        _rootLayout.Dock = DockStyle.Fill;
        _rootLayout.ColumnCount = 1;
        _rootLayout.RowCount = 3;
        _rootLayout.Padding = new Padding(20);
        _rootLayout.AutoScroll = true;
        _rootLayout.BackColor = BackColor;
        _rootLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 102));
        _rootLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 132));
        _rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(_rootLayout);

        _rootLayout.Controls.Add(BuildHero(), 0, 0);
        _rootLayout.Controls.Add(BuildFiltersCard(), 0, 1);
        _rootLayout.Controls.Add(BuildGridCard(), 0, 2);
    }

    private Control BuildHero()
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(23, 37, 84),
            Margin = new Padding(0, 0, 0, 8),
            Padding = new Padding(26, 18, 26, 16)
        };

        panel.Controls.Add(new Label
        {
            Text = "Para fechar um chamado, informe seu código FJ. / 完了するには社員コードを入力してください。",
            Dock = DockStyle.Top,
            Height = 28,
            ForeColor = Color.FromArgb(191, 219, 254),
            Font = new Font("Segoe UI", 10.5F, FontStyle.Regular, GraphicsUnit.Point)
        });
        panel.Controls.Add(new Label
        {
            Text = "CallBell Atendimento / 対応",
            Dock = DockStyle.Top,
            Height = 38,
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 19F, FontStyle.Bold, GraphicsUnit.Point)
        });

        return panel;
    }

    private Control BuildFiltersCard()
    {
        var shell = BuildCard();
        shell.Padding = new Padding(12, 8, 12, 8);

        _filtersLayout.Dock = DockStyle.Fill;
        _filtersLayout.BackColor = shell.BackColor;
        shell.Controls.Add(_filtersLayout);

        _cboSector.DropDownStyle = ComboBoxStyle.DropDownList;
        _cboSector.Font = new Font("Segoe UI", 11F, FontStyle.Regular, GraphicsUnit.Point);
        _cboSector.SelectedValueChanged += async (_, _) =>
        {
            SaveSelection();
            await RefreshRequestsAsync();
        };

        _btnRefresh.Text = "Atualizar / 更新";
        _btnRefresh.Dock = DockStyle.Top;
        _btnRefresh.Height = 42;
        _btnRefresh.FlatStyle = FlatStyle.Flat;
        _btnRefresh.FlatAppearance.BorderSize = 0;
        _btnRefresh.BackColor = Color.FromArgb(37, 99, 235);
        _btnRefresh.ForeColor = Color.White;
        _btnRefresh.Font = new Font("Segoe UI Semibold", 10.5F, FontStyle.Bold, GraphicsUnit.Point);
        _btnRefresh.Click += async (_, _) => await RefreshRequestsAsync();

        _lblSummary.Dock = DockStyle.Fill;
        _lblSummary.Font = new Font("Segoe UI Semibold", 12F, FontStyle.Bold, GraphicsUnit.Point);
        _lblSummary.ForeColor = Color.FromArgb(15, 23, 42);
        _lblSummary.TextAlign = ContentAlignment.MiddleLeft;
        _lblSummary.Text = "Carregando solicitações / 読み込み中...";

        _sectorFilter = BuildField("Filtrar por setor / 部門で絞り込み", _cboSector);
        _refreshFilter = _btnRefresh;
        _btnRefresh.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
        _btnRefresh.Dock = DockStyle.None;
        _btnRefresh.Margin = new Padding(8, 0, 14, 5);
        _summaryPanel = BuildSummaryPanel();

        return shell;
    }

    private Control BuildSummaryPanel()
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(239, 246, 255),
            Padding = new Padding(12, 4, 12, 4)
        };

        panel.Controls.Add(_lblSummary);
        panel.Controls.Add(new Label
        {
            Text = "Resumo da fila / 対応状況",
            Dock = DockStyle.Top,
            Height = 24,
            Font = new Font("Segoe UI Semibold", 11F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = Color.FromArgb(30, 41, 59)
        });

        return panel;
    }

    private Control BuildGridCard()
    {
        var shell = BuildCard();
        shell.Padding = new Padding(16, 4, 16, 16);

        _grid.Dock = DockStyle.Fill;
        _grid.BackgroundColor = Color.White;
        _grid.BorderStyle = BorderStyle.None;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.ReadOnly = true;
        _grid.AutoGenerateColumns = false;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.MultiSelect = false;
        _grid.RowHeadersVisible = false;
        _grid.EnableHeadersVisualStyles = false;
        _grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(15, 23, 42);
        _grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
        _grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold, GraphicsUnit.Point);
        _grid.ColumnHeadersHeight = 46;
        _grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = _grid.ColumnHeadersDefaultCellStyle.BackColor;
        _grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Color.White;
        _grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        _grid.DefaultCellStyle.Font = new Font("Segoe UI", 11F);
        _grid.DefaultCellStyle.Padding = new Padding(5, 2, 5, 2);
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.RowTemplate.Height = 50;
        _grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(248, 250, 252);
        _grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(219, 234, 254);
        _grid.DefaultCellStyle.SelectionForeColor = Color.FromArgb(15, 23, 42);
        _grid.GridColor = Color.FromArgb(226, 232, 240);
        _grid.CellContentClick += GridCellContentClick;
        _grid.CellFormatting += GridCellFormatting;


        DataGridViewTextBoxColumn AddColumn(string title, string property, int minimum, int weight)
        {
            var column = new DataGridViewTextBoxColumn
            {
                HeaderText = title, DataPropertyName = property,
                MinimumWidth = minimum, FillWeight = weight
            };
            _grid.Columns.Add(column);
            return column;
        }

        var location = AddColumn("Local / 場所", nameof(AssistanceRequest.WorkAreaNamePt), 110, 14);
        location.DefaultCellStyle.Font = new Font("Segoe UI Semibold", 12F);
        AddColumn("Motivo / 理由", nameof(AssistanceRequest.ReasonNamePt), 155, 19);
        AddColumn("Equipamento / 設備", nameof(AssistanceRequest.EquipmentNamePt), 130, 13);
        AddColumn("Máquina / 機械", nameof(AssistanceRequest.MachineCode), 105, 9);
        AddColumn("Setor / 部門", nameof(AssistanceRequest.SectorNamePt), 100, 9);
        AddColumn("Solicitante / 申請者", nameof(AssistanceRequest.RequestedByFjCode), 116, 10);
        AddColumn("Abertura / 受付", nameof(AssistanceRequest.RequestedAtUtc), 152, 12);
        AddColumn("Ticket / 受付番号", nameof(AssistanceRequest.TicketNumber), 192, 16);
        _grid.Columns.Add(new DataGridViewButtonColumn
        {
            HeaderText = "Fechar / 完了",
            Text = "Fechar / 完了",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            Width = 116,
            FlatStyle = FlatStyle.Flat,
            DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(219, 234, 254),
                ForeColor = Color.FromArgb(30, 64, 175),
                Padding = new Padding(5)
            },
            UseColumnTextForButtonValue = true
        });

        shell.Controls.Add(_grid);
        return shell;
    }

    private async Task LoadSectorsAsync()
    {
        _sectors = await _masterDataRepository.GetSectorsAsync();
        var options = new List<Sector>
        {
            new() { Id = 0, NamePt = "Todos os setores / 全部門", NameJp = "全部門", Code = "ALL", IsActive = true }
        };
        options.AddRange(_sectors.Where(x => x.IsActive));

        _cboSector.DisplayMember = nameof(Sector.NamePt);
        _cboSector.ValueMember = nameof(Sector.Id);
        _cboSector.DataSource = options;

        var selection = AppSettingsProvider.LoadProfile<MonitorSelectionProfile>(_settings, ProfileFileName);
        if (selection is not null)
        {
            _cboSector.SelectedValue = selection.SectorId;
        }

        await RefreshRequestsAsync();
    }

    private void SaveSelection()
    {
        if (_cboSector.SelectedValue is not int sectorId)
        {
            return;
        }

        AppSettingsProvider.SaveProfile(_settings, ProfileFileName, new MonitorSelectionProfile
        {
            SectorId = sectorId
        });
    }

    private async Task RefreshRequestsAsync()
    {
        try
        {
            UseWaitCursor = true;
            var sectorId = SelectedSectorId();
            var rows = await _requestRepository.GetOpenRequestsAsync(sectorId == 0 ? null : sectorId);
            var orderedRows = rows
                .OrderBy(x => x.RequestedAtUtc)
                .ThenBy(x => x.Id)
                .ToList();

            _grid.DataSource = orderedRows;
            _lblSummary.Text = $"Em aberto: {rows.Count}   /   未対応：{rows.Count}件";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "CallBell", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            UseWaitCursor = false;
        }
    }

    private async void GridCellContentClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex != _grid.Columns.Count - 1)
        {
            return;
        }

        if (_grid.Rows[e.RowIndex].DataBoundItem is not AssistanceRequest request)
        {
            return;
        }

        using var dialog = new FjClosePromptForm(request);
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            var closed = await _requestService.CloseAsync(new CloseAssistanceRequestCommand
            {
                RequestId = request.Id,
                ClosedByFjCode = dialog.EnteredFjCode
            });

            if (!closed)
            {
                MessageBox.Show(this, "A solicitação não está mais em aberto. / この依頼はすでに完了しています。", "CallBell", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }

            await RefreshRequestsAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "CallBell", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void GridCellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (_grid.Columns[e.ColumnIndex].DataPropertyName == nameof(AssistanceRequest.RequestedAtUtc)
            && e.Value is DateTimeOffset requestedAt)
        {
            e.Value = requestedAt.LocalDateTime.ToString("yyyy-MM-dd HH:mm");
            e.FormattingApplied = true;
        }
    }

    private int SelectedSectorId()
    {
        return _cboSector.SelectedValue is int sectorId ? sectorId : 0;
    }

    private void ApplyResponsiveLayout()
    {
        if (_sectorFilter is null || _refreshFilter is null || _summaryPanel is null)
        {
            return;
        }

        var compact = ClientSize.Width < LogicalToDeviceUnits(1000);
        var columns = compact ? 2 : 3;
        if (_filtersLayout.ColumnCount == columns)
            return;

        _filtersLayout.SuspendLayout();
        _filtersLayout.Controls.Clear();
        _filtersLayout.ColumnStyles.Clear();
        _filtersLayout.RowStyles.Clear();
        _filtersLayout.ColumnCount = columns;
        _filtersLayout.RowCount = compact ? 2 : 1;
        _filtersLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, compact ? 100 : 48));
        _filtersLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LogicalToDeviceUnits(165)));
        _filtersLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _filtersLayout.Controls.Add(_sectorFilter, 0, 0);
        _filtersLayout.Controls.Add(_refreshFilter, 1, 0);
        if (compact)
        {
            _filtersLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, LogicalToDeviceUnits(64)));
            _filtersLayout.Controls.Add(_summaryPanel, 0, 1);
            _filtersLayout.SetColumnSpan(_summaryPanel, 2);
        }
        else
        {
            _filtersLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));
            _filtersLayout.SetColumnSpan(_summaryPanel, 1);
            _filtersLayout.Controls.Add(_summaryPanel, 2, 0);
        }
        _rootLayout.RowStyles[1].Height = LogicalToDeviceUnits(compact ? 156 : 92);
        _grid.Columns[_grid.Columns.Count - 1].DisplayIndex = compact ? 0 : _grid.Columns.Count - 1;
        _filtersLayout.ResumeLayout();
    }

    private static Control BuildField(string title, Control control)
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(8, 0, 8, 0)
        };

        panel.Controls.Add(control);
        panel.Controls.Add(new Label
        {
            Text = title,
            Dock = DockStyle.Top,
            Height = 24,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI Semibold", 11F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = Color.FromArgb(30, 41, 59)
        });

        control.Dock = DockStyle.Top;
        control.Height = 42;
        return panel;
    }

    private static Panel BuildCard()
    {
        return new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            Margin = new Padding(0)
        };
    }
}

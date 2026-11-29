using CallBell.Config;
using CallBell.Core.Entities;
using CallBell.Core.Models;
using CallBell.Data.Repositories;
using CallBell.Data.Services;

namespace CallBell.OperatorApp;

public sealed class OperatorMainForm : Form
{
    private const string ProfileFileName = "operator-station.json";

    private readonly CallBellSettings _settings;
    private readonly MasterDataRepository _masterDataRepository;
    private readonly CallBellRequestService _requestService;

    private readonly TextBox _txtFjCode = new();
    private readonly ComboBox _cboSector = new();
    private readonly ComboBox _cboWorkArea = new();
    private readonly ComboBox _cboEquipment = new();
    private readonly ComboBox _cboMachine = new();
    private readonly Button _btnSaveProfile = new();
    private readonly Button _btnSubmit = new();
    private readonly Label _lblSelectedReason = new();
    private readonly Label _lblStatus = new();
    private readonly Label _lblMachineHint = new();
    private readonly FlowLayoutPanel _reasonsPanel = new();
    private readonly Panel _machinePanel = new();
    private readonly Label _machineError = new();
    private static readonly Color Ink = Color.FromArgb(23, 37, 84);
    private static readonly Color Accent = Color.FromArgb(30, 64, 175);
    private static readonly Color PaleBlue = Color.FromArgb(239, 246, 255);
    private readonly TableLayoutPanel _rootLayout = new();
    private readonly TableLayoutPanel _stationLayout = new();
    private readonly TableLayoutPanel _footerLayout = new();
    private TableLayoutPanel? _reasonLayout;

    private Control? _stationTitle;
    private Control? _fjField;
    private Control? _sectorField;
    private Control? _workAreaField;
    private Control? _saveProfileField;

    private CatalogSnapshot _catalog = new();
    private RequestReason? _selectedReason;
    private bool _loadingSelections;

    public OperatorMainForm(
        CallBellSettings settings,
        MasterDataRepository masterDataRepository,
        CallBellRequestService requestService)
    {
        _settings = settings;
        _masterDataRepository = masterDataRepository;
        _requestService = requestService;

        Text = "CallBell - Solicitação / 呼出依頼";
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(720, 600);
        BackColor = Color.FromArgb(244, 247, 251);
        Font = new Font("Segoe UI", 10F, FontStyle.Regular, GraphicsUnit.Point);

        BuildLayout();
        SizeChanged += (_, _) => ApplyResponsiveLayout();
        ApplyResponsiveLayout();
    }

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        await LoadCatalogAsync();
    }

    private void BuildLayout()
    {
        _rootLayout.Dock = DockStyle.Fill;
        _rootLayout.ColumnCount = 1;
        _rootLayout.RowCount = 3;
        _rootLayout.Padding = new Padding(24);
        _rootLayout.AutoScroll = true;
        _rootLayout.BackColor = BackColor;
        _rootLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 124));
        _rootLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 208));
        _rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(_rootLayout);

        _rootLayout.Controls.Add(BuildHeaderPanel(), 0, 0);
        _rootLayout.Controls.Add(BuildStationPanel(), 0, 1);
        _rootLayout.Controls.Add(BuildReasonPanel(), 0, 2);
    }

    private Control BuildHeaderPanel()
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill, BackColor = Ink, Margin = new Padding(0, 0, 0, 12),
            Padding = new Padding(26, 12, 20, 8)
        };
        panel.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var ring = new Pen(Color.FromArgb(48, 69, 124), 1.5f);
            for (var radius = 36; radius <= 188; radius += 22)
                e.Graphics.DrawEllipse(ring, panel.Width - 68 - radius, 14 - radius, radius * 2, radius * 2);
        };
        panel.Resize += (_, _) => panel.Invalidate();
        panel.Controls.Add(new Label
        {
            Text = "Solicitação de ajuda  /  呼出依頼", AutoSize = true,
            Location = new Point(26, 42), ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 23F)
        });
        panel.Controls.Add(new Label
        {
            Text = "CallBell", AutoSize = true, Location = new Point(28, 14),
            ForeColor = Color.FromArgb(191, 219, 254), Font = new Font("Segoe UI Semibold", 12F)
        });
        return panel;
    }

    private Control BuildStationPanel()
    {
        var shell = BuildCard();
        shell.Padding = new Padding(24, 14, 12, 10);

        _stationLayout.Dock = DockStyle.Fill;
        _stationLayout.BackColor = shell.BackColor;
        shell.Controls.Add(_stationLayout);

        ConfigureCombo(_cboSector, CboSectorChanged);
        ConfigureCombo(_cboWorkArea, CboWorkAreaChanged);

        _txtFjCode.CharacterCasing = CharacterCasing.Upper;
        _txtFjCode.Dock = DockStyle.Top;
        _txtFjCode.Height = 40;
        _txtFjCode.Font = new Font("Segoe UI Semibold", 14F, FontStyle.Bold, GraphicsUnit.Point);
        _txtFjCode.Margin = new Padding(0);

        _btnSaveProfile.Text = "Salvar posto / この端末に保存";
        _btnSaveProfile.Height = 46;
        _btnSaveProfile.Width = 220;
        _btnSaveProfile.BackColor = Color.FromArgb(226, 232, 240);
        _btnSaveProfile.ForeColor = Accent;
        _btnSaveProfile.FlatStyle = FlatStyle.Flat;
        _btnSaveProfile.FlatAppearance.BorderSize = 0;
        _btnSaveProfile.Font = new Font("Segoe UI Semibold", 10.5F, FontStyle.Bold, GraphicsUnit.Point);
        _btnSaveProfile.Click += (_, _) => SaveProfile(showFeedback: true);

        _stationTitle = BuildSectionTitle("01", "Identificação  /  申請者情報");
        _txtFjCode.PlaceholderText = "FJ12345";
        _fjField = BuildField("Código FJ / 社員コード", _txtFjCode);
        _sectorField = BuildField("Setor / 部門", _cboSector);
        _workAreaField = BuildField("Local / 場所", _cboWorkArea);
        _saveProfileField = BuildField("Posto / この端末", _btnSaveProfile);
        return shell;
    }

    private Control BuildReasonPanel()
    {
        var shell = BuildCard();
        shell.Padding = new Padding(24, 14, 24, 20);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = shell.BackColor
        };
        _reasonLayout = layout;
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 150));
        shell.Controls.Add(layout);

        layout.Controls.Add(BuildSectionTitle("02", "Equipamento e motivo  /  設備・理由"), 0, 0);

        ConfigureCombo(_cboEquipment, CboEquipmentChanged);
        ConfigureCombo(_cboMachine, (_, _) =>
        {
            if (_cboMachine.SelectedValue is int id && id > 0)
                SetMachineError(false);
        });

        layout.Controls.Add(BuildField("Equipamento / 設備", _cboEquipment), 0, 1);

        _reasonsPanel.Dock = DockStyle.Fill;
        _reasonsPanel.WrapContents = true;
        _reasonsPanel.AutoScroll = true;
        _reasonsPanel.Padding = new Padding(8);
        _reasonsPanel.BackColor = Color.FromArgb(248, 250, 252);
        _reasonsPanel.Margin = new Padding(0, 0, 0, 12);
        _reasonsPanel.Resize += (_, _) => UpdateReasonButtonWidths();
        layout.Controls.Add(_reasonsPanel, 0, 2);

        _footerLayout.Dock = DockStyle.Fill;
        _footerLayout.BackColor = shell.BackColor;

        var statusPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            RowCount = 2,
            BackColor = PaleBlue,
            Padding = new Padding(16, 12, 16, 10),
            Margin = new Padding(0, 0, 12, 0)
        };
        statusPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 62));
        statusPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 38));

        _lblSelectedReason.Dock = DockStyle.Fill;
        _lblSelectedReason.Text = "Selecione equipamento e motivo / 設備と理由を選択";
        _lblSelectedReason.Font = new Font("Segoe UI Semibold", 12F, FontStyle.Bold, GraphicsUnit.Point);
        _lblSelectedReason.ForeColor = Color.FromArgb(30, 41, 59);

        _lblStatus.Dock = DockStyle.Fill;
        _lblStatus.ForeColor = Color.FromArgb(22, 101, 52);
        _lblStatus.TextAlign = ContentAlignment.MiddleLeft;
        _lblStatus.Font = new Font("Segoe UI", 10.5F, FontStyle.Regular, GraphicsUnit.Point);

        statusPanel.Controls.Add(_lblSelectedReason, 0, 0);
        statusPanel.Controls.Add(_lblStatus, 0, 1);

        _lblMachineHint.Dock = DockStyle.Fill;
        _lblMachineHint.Text = "Máquina só quando necessário / 必要な場合のみ";
        _lblMachineHint.ForeColor = Color.FromArgb(71, 85, 105);
        _lblMachineHint.TextAlign = ContentAlignment.MiddleLeft;
        _lblMachineHint.Font = new Font("Segoe UI", 11F, FontStyle.Regular, GraphicsUnit.Point);

        _machinePanel.Dock = DockStyle.Fill;
        _machinePanel.Visible = false;
        _machinePanel.Padding = new Padding(12, 6, 0, 4);
        _machinePanel.Controls.Add(BuildField("Máquina obrigatória / 機械（必須）", _cboMachine));
        _machineError.Text = "Selecione a máquina.\n機械を選択してください。";
        _machineError.Dock = DockStyle.Bottom;
        _machineError.Height = 48;
        _machineError.ForeColor = Color.FromArgb(153, 27, 27);
        _machineError.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
        _machineError.AccessibleRole = AccessibleRole.Alert;
        _machinePanel.Controls.Add(_machineError);
        SetMachineError(false);

        var actionPanel = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(0, 10, 0, 0)
        };
        _btnSubmit.Text = "Confirmar / 依頼する";
        _btnSubmit.Dock = DockStyle.None;
        _btnSubmit.Width = 290;
        _btnSubmit.Height = 52;
        _btnSubmit.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _btnSubmit.BackColor = Accent;
        _btnSubmit.ForeColor = Color.White;
        _btnSubmit.FlatStyle = FlatStyle.Flat;
        _btnSubmit.FlatAppearance.BorderSize = 0;
        _btnSubmit.Font = new Font("Segoe UI Semibold", 13F, FontStyle.Bold, GraphicsUnit.Point);
        ResizeSubmitButton(actionPanel);
        actionPanel.Resize += (_, _) =>
        {
            ResizeSubmitButton(actionPanel);
        };
        _btnSubmit.Click += async (_, _) => await SubmitRequestAsync();
        actionPanel.Controls.Add(_btnSubmit);

        var machineSlot = new Panel { Dock = DockStyle.Fill };
        machineSlot.Controls.Add(BuildInfoCard("Máquina / 機械", _lblMachineHint));
        machineSlot.Controls.Add(_machinePanel);
        _machinePanel.BringToFront();
        _footerLayout.Controls.Add(statusPanel, 0, 0);
        _footerLayout.Controls.Add(machineSlot, 1, 0);
        _footerLayout.Controls.Add(actionPanel, 2, 0);

        layout.Controls.Add(_footerLayout, 0, 3);
        return shell;
    }

    private async Task LoadCatalogAsync()
    {
        UseWaitCursor = true;
        try
        {
            _catalog = await _masterDataRepository.GetCatalogAsync();
            BindSectors();
            BindEmptyWorkAreas();
            BindEmptyEquipments();
            BindEmptyMachines();
            RestoreProfile();
            RenderReasonButtons();
            UpdateReasonHeader();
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

    private void BindSectors()
    {
        _loadingSelections = true;
        try
        {
            var items = new List<Sector>
            {
                new() { Id = 0, Code = string.Empty, NamePt = "Selecione... / 選択", NameJp = "選択", IsActive = true }
            };
            items.AddRange(_catalog.Sectors.Where(x => x.IsActive).OrderBy(x => x.SortOrder).ThenBy(x => x.NamePt));

            _cboSector.DisplayMember = nameof(Sector.NamePt);
            _cboSector.ValueMember = nameof(Sector.Id);
            _cboSector.DataSource = items;
            _cboSector.SelectedIndex = 0;
        }
        finally
        {
            _loadingSelections = false;
        }
    }

    private void SaveProfile(bool showFeedback)
    {
        if (_cboSector.SelectedValue is not int sectorId || sectorId <= 0)
        {
            MessageBox.Show(this, "Selecione o setor antes de salvar. / 先に部門を選択してください。", "CallBell", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (_cboWorkArea.SelectedValue is not int workAreaId || workAreaId <= 0)
        {
            MessageBox.Show(this, "Selecione o local antes de salvar. / 先に場所を選択してください。", "CallBell", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var profile = new OperatorStationProfile
        {
            RequestedByFjCode = _txtFjCode.Text.Trim().ToUpperInvariant(),
            SectorId = sectorId,
            WorkAreaId = workAreaId
        };

        AppSettingsProvider.SaveProfile(_settings, ProfileFileName, profile);
        if (showFeedback)
        {
            _lblStatus.Text = "Posto salvo nesta estação. / この端末に保存しました。";
            _lblStatus.ForeColor = Color.FromArgb(22, 101, 52);
        }
    }

    private void RestoreProfile()
    {
        var profile = AppSettingsProvider.LoadProfile<OperatorStationProfile>(_settings, ProfileFileName);
        if (profile is null)
        {
            return;
        }

        _txtFjCode.Text = profile.RequestedByFjCode;

        if (!_catalog.Sectors.Any(x => x.IsActive && x.Id == profile.SectorId))
        {
            return;
        }

        _cboSector.SelectedValue = profile.SectorId;

        if (_catalog.WorkAreas.Any(x => x.IsActive && x.Id == profile.WorkAreaId && x.SectorId == profile.SectorId))
        {
            _cboWorkArea.SelectedValue = profile.WorkAreaId;
        }

        _lblStatus.Text = "Posto restaurado. / 保存した作業場所を読み込みました。";
        _lblStatus.ForeColor = Color.FromArgb(22, 101, 52);
    }

    private void UpdateWorkAreas()
    {
        if (_cboSector.SelectedValue is not int sectorId || sectorId <= 0)
        {
            BindEmptyWorkAreas();
            return;
        }

        var areas = new List<WorkArea>
        {
            new() { Id = 0, SectorId = sectorId, Code = string.Empty, NamePt = "Selecione... / 選択", NameJp = "選択", IsActive = true }
        };
        areas.AddRange(_catalog.WorkAreas
            .Where(x => x.IsActive && x.SectorId == sectorId)
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.NamePt));

        _loadingSelections = true;
        try
        {
            _cboWorkArea.DisplayMember = nameof(WorkArea.NamePt);
            _cboWorkArea.ValueMember = nameof(WorkArea.Id);
            _cboWorkArea.DataSource = areas;
            _cboWorkArea.SelectedIndex = 0;
        }
        finally
        {
            _loadingSelections = false;
        }
    }

    private void BindEmptyWorkAreas()
    {
        _loadingSelections = true;
        try
        {
            _cboWorkArea.DisplayMember = nameof(WorkArea.NamePt);
            _cboWorkArea.ValueMember = nameof(WorkArea.Id);
            _cboWorkArea.DataSource = new List<WorkArea>
            {
                new() { Id = 0, NamePt = "Selecione o setor / 部門を選択", NameJp = "部門を選択", IsActive = true }
            };
            _cboWorkArea.SelectedIndex = 0;
        }
        finally
        {
            _loadingSelections = false;
        }
    }

    private void UpdateEquipments()
    {
        if (_cboSector.SelectedValue is not int sectorId || sectorId <= 0)
        {
            BindEmptyEquipments();
            return;
        }

        var equipments = new List<Equipment>
        {
            new() { Id = 0, SectorId = sectorId, Code = string.Empty, NamePt = "Selecione... / 選択", NameJp = "選択", IsActive = true }
        };
        equipments.AddRange(_catalog.Equipments
            .Where(x => x.IsActive && x.SectorId == sectorId)
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.Code));

        _loadingSelections = true;
        try
        {
            _cboEquipment.DisplayMember = nameof(Equipment.NamePt);
            _cboEquipment.ValueMember = nameof(Equipment.Id);
            _cboEquipment.DataSource = equipments;
            _cboEquipment.SelectedIndex = 0;
        }
        finally
        {
            _loadingSelections = false;
        }

        _selectedReason = null;
        UpdateReasonHeader();
        RenderReasonButtons();
    }

    private void BindEmptyEquipments()
    {
        _loadingSelections = true;
        try
        {
            _cboEquipment.DisplayMember = nameof(Equipment.NamePt);
            _cboEquipment.ValueMember = nameof(Equipment.Id);
            _cboEquipment.DataSource = new List<Equipment>
            {
                new() { Id = 0, NamePt = "Selecione o setor / 部門を選択", NameJp = "部門を選択", IsActive = true }
            };
            _cboEquipment.SelectedIndex = 0;
        }
        finally
        {
            _loadingSelections = false;
        }
    }

    private void UpdateMachineOptions()
    {
        if (_cboSector.SelectedValue is not int sectorId || sectorId <= 0 ||
            _cboWorkArea.SelectedValue is not int workAreaId || workAreaId <= 0)
        {
            BindEmptyMachines();
            return;
        }

        var machines = new List<Machine>
        {
            new() { Id = 0, SectorId = sectorId, WorkAreaId = workAreaId, Code = string.Empty, NamePt = "Selecione... / 選択", NameJp = "選択", IsActive = true }
        };
        machines.AddRange(_catalog.Machines
            .Where(x => x.IsActive && x.SectorId == sectorId && x.WorkAreaId == workAreaId)
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.Code));

        _loadingSelections = true;
        try
        {
            _cboMachine.DisplayMember = nameof(Machine.NamePt);
            _cboMachine.ValueMember = nameof(Machine.Id);
            _cboMachine.DataSource = machines;
            _cboMachine.SelectedIndex = 0;
        }
        finally
        {
            _loadingSelections = false;
        }
    }

    private void BindEmptyMachines()
    {
        _loadingSelections = true;
        try
        {
            _cboMachine.DisplayMember = nameof(Machine.NamePt);
            _cboMachine.ValueMember = nameof(Machine.Id);
            _cboMachine.DataSource = new List<Machine>
            {
                new() { Id = 0, NamePt = "Selecione o local / 場所を選択", NameJp = "場所を選択", IsActive = true }
            };
            _cboMachine.SelectedIndex = 0;
        }
        finally
        {
            _loadingSelections = false;
        }
    }

    private void RenderReasonButtons()
    {
        _reasonsPanel.Controls.Clear();

        var equipmentId = _cboEquipment.SelectedValue is int value ? value : 0;
        if (equipmentId <= 0)
        {
            AddPlaceholder("Selecione o equipamento para ver os motivos. / 設備を選択してください。");
            return;
        }

        var allowedReasonIds = _catalog.EquipmentReasonMappings
            .Where(x => x.EquipmentId == equipmentId)
            .Select(x => x.ReasonId)
            .ToHashSet();

        var reasons = _catalog.Reasons
            .Where(x => x.IsActive && allowedReasonIds.Contains(x.Id))
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.NamePt)
            .ToList();

        if (!reasons.Any())
        {
            AddPlaceholder("Nenhum motivo disponível. / 理由がありません。");
            return;
        }

        foreach (var reason in reasons)
        {
            var button = new Button
            {
                Width = 320,
                Height = 82,
                Margin = new Padding(5),
                Padding = new Padding(38, 0, 8, 0),
                Tag = reason,
                Text = $"{reason.NamePt}{Environment.NewLine}{reason.NameJp}",
                TextAlign = ContentAlignment.MiddleLeft,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                ForeColor = Color.FromArgb(15, 23, 42),
                Font = new Font("Segoe UI Semibold", 13F, FontStyle.Bold, GraphicsUnit.Point)
            };
            button.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            button.FlatAppearance.BorderSize = 1;
            button.Paint += (_, e) =>
            {
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                var top = (button.Height - 16) / 2;
                using var outline = new Pen(_selectedReason?.Id == reason.Id ? Accent : Color.SlateGray, 1.5f);
                e.Graphics.DrawEllipse(outline, 15, top, 16, 16);
                if (_selectedReason?.Id == reason.Id)
                {
                    using var dot = new SolidBrush(Accent);
                    e.Graphics.FillEllipse(dot, 19, top + 4, 8, 8);
                }
            };
            button.Click += (_, _) => SelectReason(reason);
            _reasonsPanel.Controls.Add(button);
        }
        UpdateReasonButtonWidths();
    }

    private void AddPlaceholder(string text)
    {
        var label = new Label
        {
            AutoSize = false,
            Width = Math.Max(200, _reasonsPanel.ClientSize.Width - 32),
            Height = 96,
            Margin = new Padding(12),
            Text = text,
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = Color.FromArgb(71, 85, 105),
            Font = new Font("Segoe UI", 12F, FontStyle.Regular, GraphicsUnit.Point)
        };
        _reasonsPanel.Controls.Add(label);
    }

    private void SelectReason(RequestReason reason)
    {
        _selectedReason = reason;
        UpdateReasonHeader();

        foreach (Control control in _reasonsPanel.Controls)
        {
            if (control is not Button button || button.Tag is not RequestReason item)
            {
                continue;
            }

            var isSelected = item.Id == reason.Id;
            button.BackColor = isSelected ? Color.FromArgb(219, 234, 254) : Color.White;
            button.FlatAppearance.BorderColor = isSelected ? Accent : Color.FromArgb(203, 213, 225);
        }
    }

    private void UpdateReasonHeader()
    {
        if (_selectedReason?.RequiresMachine != true)
            SetMachineError(false);
        if (_selectedReason is null)
        {
            _lblSelectedReason.Text = "Selecione um motivo / 理由を選択";
            _lblMachineHint.Text = "Máquina só quando necessário / 必要な場合のみ";
            _machinePanel.Visible = false;
            return;
        }

        _lblSelectedReason.Text = $"Motivo / 理由: {_selectedReason.NamePt} / {_selectedReason.NameJp}";
        _lblMachineHint.Text = _selectedReason.RequiresMachine
            ? "Selecione a máquina / 機械を選択"
            : "Máquina não necessária / 機械は不要";
        _machinePanel.Visible = _selectedReason.RequiresMachine;
    }

    private void SetMachineError(bool show)
    {
        _machineError.Visible = show;
        _machinePanel.BackColor = show ? Color.FromArgb(254, 226, 226) : PaleBlue;
        _cboMachine.AccessibleDescription = show ? _machineError.Text : null;
    }

    private async Task SubmitRequestAsync()
    {
        _btnSubmit.Enabled = false;
        try
        {
            if (_selectedReason is null)
            {
                throw new InvalidOperationException("Selecione um motivo. / 理由を選択してください。");
            }

            if (_cboSector.SelectedValue is not int sectorId || sectorId <= 0)
            {
                throw new InvalidOperationException("Selecione o setor. / 部門を選択してください。");
            }

            if (_cboWorkArea.SelectedValue is not int workAreaId || workAreaId <= 0)
            {
                throw new InvalidOperationException("Selecione o local. / 場所を選択してください。");
            }

            if (_cboEquipment.SelectedValue is not int equipmentId || equipmentId <= 0)
            {
                throw new InvalidOperationException("Selecione o equipamento. / 設備を選択してください。");
            }

            int? machineId = _selectedReason.RequiresMachine && _cboMachine.SelectedValue is int machineValue && machineValue > 0
                ? machineValue
                : null;

            if (_selectedReason.RequiresMachine && machineId is null)
            {
                _lblStatus.Text = string.Empty;
                SetMachineError(true);
                _rootLayout.ScrollControlIntoView(_machinePanel);
                _cboMachine.Focus();
                return;
            }

            var request = await _requestService.CreateAsync(new CreateAssistanceRequestCommand
            {
                RequestedByFjCode = _txtFjCode.Text,
                SectorId = sectorId,
                WorkAreaId = workAreaId,
                EquipmentId = equipmentId,
                ReasonId = _selectedReason.Id,
                MachineId = machineId
            });

            MessageBox.Show(this,
                $"Solicitação enviada com sucesso.\n依頼を送信しました。\n\nNº do chamado / 受付番号\n{request.TicketNumber}",
                "CallBell · Confirmação / 送信完了", MessageBoxButtons.OK, MessageBoxIcon.Information);

            SaveProfile(showFeedback: false);
            _lblStatus.Text = $"Solicitação {request.TicketNumber} enviada. / 依頼を送信しました。";
            _lblStatus.ForeColor = Color.FromArgb(22, 101, 52);

            _loadingSelections = true;
            try
            {
                _cboEquipment.SelectedIndex = 0;
            }
            finally
            {
                _loadingSelections = false;
            }

            _selectedReason = null;
            UpdateReasonHeader();
            RenderReasonButtons();
        }
        catch (Exception ex)
        {
            _lblStatus.Text = ex.Message;
            _lblStatus.ForeColor = Color.FromArgb(185, 28, 28);
        }
        finally
        {
            _btnSubmit.Enabled = true;
        }
    }

    private void CboSectorChanged(object? sender, EventArgs e)
    {
        if (_loadingSelections)
        {
            return;
        }

        UpdateWorkAreas();
        UpdateEquipments();
        UpdateMachineOptions();
        _selectedReason = null;
        RenderReasonButtons();
        UpdateReasonHeader();
    }

    private void CboEquipmentChanged(object? sender, EventArgs e)
    {
        if (_loadingSelections)
        {
            return;
        }

        _selectedReason = null;
        UpdateReasonHeader();
        RenderReasonButtons();
    }

    private void CboWorkAreaChanged(object? sender, EventArgs e)
    {
        if (_loadingSelections)
        {
            return;
        }

        UpdateMachineOptions();
    }

    private void ApplyResponsiveLayout()
    {
        if (_stationTitle is null || _fjField is null || _sectorField is null ||
            _workAreaField is null || _saveProfileField is null || _reasonLayout is null)
        {
            return;
        }

        var width = ClientSize.Width;
        var side = Math.Clamp(width / 64, 12, 40);
        _rootLayout.Padding = new Padding(side, 18, side, 18);
        var stationColumns = width < 1000 ? 2 : 4;
        var compactFooter = width < 900;
        if (_stationLayout.ColumnCount == stationColumns && _footerLayout.ColumnCount == (compactFooter ? 1 : 3))
            return;

        var stationFields = new[] { _fjField, _sectorField, _workAreaField, _saveProfileField };
        var stationRows = (int)Math.Ceiling(stationFields.Length / (double)stationColumns);

        _stationLayout.SuspendLayout();
        _stationLayout.Controls.Clear();
        _stationLayout.ColumnStyles.Clear();
        _stationLayout.RowStyles.Clear();
        _stationLayout.ColumnCount = stationColumns;
        _stationLayout.RowCount = stationRows + 1;
        for (var column = 0; column < stationColumns; column++)
        {
            _stationLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / stationColumns));
        }
        _stationLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        for (var row = 0; row < stationRows; row++)
        {
            _stationLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        }
        _stationLayout.Controls.Add(_stationTitle, 0, 0);
        _stationLayout.SetColumnSpan(_stationTitle, stationColumns);
        for (var index = 0; index < stationFields.Length; index++)
        {
            _stationLayout.Controls.Add(stationFields[index], index % stationColumns, (index / stationColumns) + 1);
        }
        _stationLayout.ResumeLayout();

        _rootLayout.RowStyles[1].Height = 86 + (stationRows * 68);

        var footerControls = _footerLayout.Controls.Cast<Control>().ToArray();
        _footerLayout.SuspendLayout();
        _footerLayout.Controls.Clear();
        _footerLayout.ColumnStyles.Clear();
        _footerLayout.RowStyles.Clear();
        _footerLayout.ColumnCount = compactFooter ? 1 : 3;
        _footerLayout.RowCount = compactFooter ? 3 : 1;
        if (compactFooter)
        {
            _footerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _footerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
            _footerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 126));
            _footerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
            for (var index = 0; index < footerControls.Length; index++)
            {
                _footerLayout.Controls.Add(footerControls[index], 0, index);
            }
        }
        else
        {
            _footerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 43));
            _footerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 27));
            _footerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
            for (var index = 0; index < footerControls.Length; index++)
            {
                _footerLayout.Controls.Add(footerControls[index], index, 0);
            }
        }
        _footerLayout.ResumeLayout();
        _reasonLayout.RowStyles[3].Height = compactFooter ? 280 : 134;
        _rootLayout.AutoScrollMinSize = new Size(0, (int)(_rootLayout.RowStyles[0].Height +
            _rootLayout.RowStyles[1].Height + _reasonLayout.RowStyles[3].Height) + 320);

        UpdateReasonButtonWidths();
    }

    private void ResizeSubmitButton(Panel actionPanel)
    {
        _btnSubmit.Width = Math.Min(290, Math.Max(180, actionPanel.ClientSize.Width));
        _btnSubmit.Location = new Point(Math.Max(0, actionPanel.ClientSize.Width - _btnSubmit.Width), 10);
    }

    private void UpdateReasonButtonWidths()
    {
        var availableWidth = Math.Max(220, _reasonsPanel.ClientSize.Width - _reasonsPanel.Padding.Horizontal - 32);
        var columns = Math.Clamp(availableWidth / 300, 1, 6);
        columns = Math.Min(columns, Math.Max(1, _reasonsPanel.Controls.Count));
        var buttonWidth = availableWidth / columns - 10;

        foreach (var button in _reasonsPanel.Controls.OfType<Button>())
        {
            button.Size = new Size(buttonWidth, Math.Clamp(_reasonsPanel.ClientSize.Height / 3, 82, 132));
        }

        foreach (var label in _reasonsPanel.Controls.OfType<Label>())
        {
            label.Width = availableWidth;
        }
    }

    private static Panel BuildField(string title, Control input)
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(0, 0, 12, 0),
            Margin = new Padding(0)
        };

        var titleLabel = new Label
        {
            Text = title,
            Dock = DockStyle.Top,
            Height = 26,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI Semibold", 11.5F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = Color.FromArgb(15, 23, 42)
        };

        input.AccessibleName = title;
        input.Dock = DockStyle.Top;
        input.Height = 34;
        input.Margin = new Padding(0);

        panel.Controls.Add(input);
        panel.Controls.Add(titleLabel);
        return panel;
    }

    private static void ConfigureCombo(ComboBox comboBox, EventHandler? onChanged)
    {
        comboBox.DropDownStyle = ComboBoxStyle.DropDownList;
        comboBox.Font = new Font("Segoe UI", 12F, FontStyle.Regular, GraphicsUnit.Point);
        comboBox.Dock = DockStyle.Top;
        comboBox.Height = 46;
        if (onChanged is not null)
        {
            comboBox.SelectedValueChanged += onChanged;
        }
    }

    private static Panel BuildCard()
    {
        return new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            Margin = new Padding(0, 0, 0, 12),
            Padding = new Padding(18)
        };
    }

    private static Control BuildSectionTitle(string step, string title)
    {
        var panel = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        panel.Controls.Add(new Label
        {
            Text = step, BackColor = PaleBlue, ForeColor = Accent,
            Size = new Size(34, 28), TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI Semibold", 10F)
        });
        panel.Controls.Add(new Label
        {
            Text = title, AutoSize = true, Location = new Point(45, 0),
            ForeColor = Ink, Font = new Font("Segoe UI Semibold", 15F)
        });
        return panel;
    }

    private static Panel BuildInfoCard(string title, Label contentLabel)
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(248, 250, 252),
            Padding = new Padding(16, 12, 16, 12),
            Margin = new Padding(0, 0, 0, 0)
        };

        panel.Controls.Add(contentLabel);
        panel.Controls.Add(new Label
        {
            Text = title,
            Dock = DockStyle.Top,
            Height = 24,
            ForeColor = Color.FromArgb(30, 41, 59),
            Font = new Font("Segoe UI Semibold", 11F, FontStyle.Bold, GraphicsUnit.Point)
        });

        return panel;
    }
}

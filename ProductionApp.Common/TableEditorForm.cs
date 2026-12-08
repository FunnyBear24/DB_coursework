using System.Data;
using System.Globalization;
using Npgsql;

namespace ProductionApp.Common;

// Одна форма обслуживает все справочники. Имена объектов берутся только из ReferenceDefinitions.
public sealed partial class TableEditorForm : Form
{
    private const string DateError = "Введите корректную дату в формате ДД.ММ.ГГГГ";
    private ReferenceDefinition definition;
    private readonly ModuleContext context;
    private readonly DataGridView grid = new();
    private readonly TextBox searchBox = new();
    private readonly TextBox dateFromBox = new() { Width = 110 }, dateToBox = new() { Width = 110 };
    private readonly FlowLayoutPanel dateRangePanel = new() { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
    private readonly ComboBox filterColumn = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 195 };
    private readonly ComboBox filterCondition = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    private string? sortedField;
    private bool sortDescending;
    private readonly Panel editorHost = new();
    private readonly FlowLayoutPanel editorPanel = new();
    private readonly TableLayoutPanel layout = new();
    private readonly Panel viewport = new() { Dock = DockStyle.Fill, AutoScroll = true };
    private bool arrangingHeight;
    private readonly Dictionary<string, Control> editors = new();
    private readonly Dictionary<string, List<LookupItem>> lookups = new();
    private readonly Dictionary<string, ColumnInfo> columns = new();
    private readonly Dictionary<string, object?> originalValues = new();
    private readonly Label message = new(), modeLabel = new();
    private readonly ErrorProvider fieldErrors = new() { BlinkStyle = ErrorBlinkStyle.NeverBlink };
    private readonly ToolTip hints = new();
    private readonly Button addButton, editButton, deleteButton, cancelButton, searchButton;
    private DataTable? records;
    private DataRowView? selectedRow;
    private object? selectedId;
    private bool adding, editing, changing, busy, ready, dirty;
    private Task? initialization;
    private readonly SemaphoreSlim filterLock = new(1, 1);
    public object? SelectedValue(string column) => selectedRow?[column];
    public event EventHandler? RecordSelected;
    public bool CanLeave() => !busy && ConfirmDiscard();
    [System.ComponentModel.Browsable(false)]
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Func<bool>? CanChangeRecord { get; set; }

    public async Task<bool> ApplyFilterAsync(object? value, bool showAllParents = false)
    {
        // Не теряем выбор родителя, сделанный во время загрузки справочника.
        await filterLock.WaitAsync();
        try
        {
            await EnsureInitializedAsync();
            if (IsDisposed || !ready || busy) return false;
            if ((definition.FilterValue is not null || selectedId is not null || dirty) && !CanLeave()) return false;
            var oldDefinition = definition;
            string oldSearch = searchBox.Text, oldFrom = dateFromBox.Text, oldTo = dateToBox.Text;
            // При выборе другого склада/документа сначала показываем весь его состав.
            if (!Equals(definition.FilterValue, value) || definition.ShowAllParents != showAllParents)
            { searchBox.Clear(); dateFromBox.Clear(); dateToBox.Clear(); }
            definition = definition with { FilterValue = value is DBNull ? null : value, ShowAllParents = showAllParents };
            SetBusy(true);
            try { await LoadRowsAsync(); return true; }
            catch (NpgsqlException ex) { definition = oldDefinition; searchBox.Text = oldSearch; dateFromBox.Text = oldFrom; dateToBox.Text = oldTo; ShowDatabaseError(ex); return false; }
            finally { SetBusy(false); }
        }
        finally { filterLock.Release(); }
    }
    private Task EnsureInitializedAsync() => initialization ??= InitializeAsync();
    private bool ShowInstanceNumber => definition.Command == "ToolInstance";

    public TableEditorForm(ReferenceDefinition definition, ModuleContext context)
    {
        this.definition = definition;
        this.context = context;
        AppTheme.Apply(this);
        fieldErrors.ContainerControl = this;
        Disposed += (_, _) => { fieldErrors.Dispose(); hints.Dispose(); };
        Text = definition.Title;
        ClientSize = new Size(960, 640);

        layout.Dock = DockStyle.Fill;
        layout.Padding = new Padding(12);
        layout.ColumnCount = 1;
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowCount = 7;
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Заголовок.
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Поиск.
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // Таблица занимает свободное место.
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Режим работы.
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 100)); // Прокручиваемые поля.
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Кнопки.
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Сообщение.
        layout.Controls.Add(new Label
        {
            Text = definition.Title, AutoSize = true, Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 12F, FontStyle.Bold), ForeColor = AppTheme.Primary,
            Margin = new Padding(0, 0, 0, 8)
        }, 0, 0);

        var filterRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        var choices = definition.Columns.Select(c => new FieldChoice(c.Name, c.Label)).ToList();
        if (ShowInstanceNumber) choices.Insert(0, new FieldChoice("id", "Номер экземпляра"));
        filterColumn.DisplayMember = nameof(FieldChoice.Label);
        filterColumn.DataSource = choices.Prepend(new FieldChoice(null, "Все поля")).ToList();
        filterCondition.Items.AddRange(["Содержит", "Равно", "Больше", "Меньше"]); filterCondition.SelectedIndex = 0;
        searchBox.Width = 200;
        searchButton = MakeButton("Найти", AppTheme.Primary);
        var resetFilter = MakeButton("Сбросить фильтр", AppTheme.Primary);
        resetFilter.Click += (_, _) =>
        {
            if (!ready || busy || !ConfirmDiscard()) return;
            searchBox.Clear(); dateFromBox.Clear(); dateToBox.Clear(); filterColumn.SelectedIndex = 0; filterCondition.SelectedIndex = 0; ApplySearch();
        };
        dateRangePanel.Controls.AddRange([new Label { Text = "с", AutoSize = true, Margin = new Padding(3, 5, 3, 0) }, dateFromBox,
            new Label { Text = "по", AutoSize = true, Margin = new Padding(3, 5, 3, 0) }, dateToBox]);
        filterRow.Controls.AddRange([new Label { Text = "Фильтр:", AutoSize = true, Margin = new Padding(0, 8, 6, 0) },
            filterColumn, filterCondition, searchBox, dateRangePanel, searchButton, resetFilter]);
        filterColumn.SelectedIndexChanged += (_, _) => UpdateFilterControls();
        dateFromBox.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Search(); } };
        dateToBox.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Search(); } };
        UpdateFilterControls();
        searchButton.Click += (_, _) => Search();
        searchBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Search(); }
        };
        layout.Controls.Add(filterRow, 0, 1);

        grid.Dock = DockStyle.Fill;
        grid.AutoGenerateColumns = false;
        grid.BackgroundColor = AppTheme.Surface;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.ReadOnly = true;
        grid.MultiSelect = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.CellFormatting += FormatCell;
        grid.SelectionChanged += Grid_SelectionChanged;
        grid.ColumnHeaderMouseClick += (_, e) => SortByHeader(e.ColumnIndex);
        // После привязки WinForms иногда уже выделил первую строку во время загрузки.
        // Повторный щелчок по ней тоже должен разрешать изменение и удаление.
        grid.CellClick += (_, e) => { if (e.RowIndex >= 0) Grid_SelectionChanged(grid, EventArgs.Empty); };
        layout.Controls.Add(grid, 0, 2);

        modeLabel.AutoSize = true;
        modeLabel.ForeColor = AppTheme.Primary;
        modeLabel.Margin = new Padding(0, 8, 0, 4);
        layout.Controls.Add(modeLabel, 0, 3);
        editorHost.Dock = DockStyle.Fill;
        editorHost.AutoScroll = true;
        editorHost.BackColor = AppTheme.Surface;
        editorHost.Margin = Padding.Empty;
        editorPanel.AutoSize = true;
        editorPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        editorPanel.WrapContents = true;
        editorHost.Controls.Add(editorPanel);
        editorHost.SizeChanged += (_, _) => ArrangeEditors();
        layout.Controls.Add(editorHost, 0, 4);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, WrapContents = true,
            Margin = new Padding(0, 8, 0, 4)
        };
        addButton = MakeButton("Добавить", AppTheme.Accent);
        editButton = MakeButton("Изменить", AppTheme.Primary);
        deleteButton = MakeButton("Удалить", AppTheme.Error);
        cancelButton = MakeButton("Отмена", AppTheme.Primary);
        var exportButton = MakeButton("Экспорт CSV", AppTheme.Primary);
        exportButton.Click += (_, _) => { if (ready && !busy && context.MenuItem.CanRead) CsvExport.SaveGrid(this, grid, definition.Table); };
        addButton.Click += async (_, _) =>
        {
            if (editing && adding) await SaveAsync();
            else if (ConfirmDiscard()) StartNewRecord();
        };
        editButton.Click += async (_, _) =>
        {
            if (editing && !adding) await SaveAsync();
            else StartEditRecord();
        };
        deleteButton.Click += async (_, _) => await DeleteAsync();
        cancelButton.Click += (_, _) => CancelChanges();
        buttons.Controls.AddRange([addButton, editButton, deleteButton, cancelButton, exportButton]);
        layout.Controls.Add(buttons, 0, 5);
        message.AutoSize = true;
        message.Dock = DockStyle.Fill;
        message.ForeColor = AppTheme.Error;
        message.Margin = Padding.Empty;
        layout.Controls.Add(message, 0, 6);
        viewport.Controls.Add(layout); Controls.Add(viewport);
        layout.Layout += (_, _) => UpdateMinimumHeight();
        SizeChanged += (_, _) => ArrangeEditors();
        UpdateState();
        Load += async (_, _) => await EnsureInitializedAsync();
    }

    private Button MakeButton(string text, Color color)
    {
        var button = AppTheme.CreateButton(text, color);
        button.Dock = DockStyle.None;
        button.AutoSize = true;
        button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        // Общая минимальная ширина рассчитана по самому длинному тексту кнопки.
        int width = Math.Max(112, TextRenderer.MeasureText("Экспорт CSV", Font).Width + 36);
        button.MinimumSize = new Size(width, 38);
        button.Padding = new Padding(12, 4, 12, 4);
        button.Margin = new Padding(0, 0, 8, 6);
        return button;
    }

    // После переноса кнопок на узком окне таблица должна сохранять несколько видимых строк.
    // Если места не хватает, прокручивается вся форма, а не сжимается DataGridView до полоски.
    private void UpdateMinimumHeight()
    {
        if (arrangingHeight) return;
        arrangingHeight = true;
        try
        {
            // Фиксированной ширины недостаточно при крупном шрифте Windows.
            filterCondition.Width = Math.Max(130, TextRenderer.MeasureText("Содержит", filterCondition.Font).Width + 40);
            int fieldWidth = filterColumn.Items.Cast<FieldChoice>().Select(c => TextRenderer.MeasureText(c.Label, filterColumn.Font).Width + 40).DefaultIfEmpty(195).Max();
            filterColumn.Width = Math.Max(195, fieldWidth);
            int[] rows = layout.GetRowHeights();
            int otherRows = rows.Where((_, index) => index != 2).Sum();
            int height = otherRows + layout.Padding.Vertical + Math.Max(140, Font.Height * 8);
            if (viewport.AutoScrollMinSize.Height != height) viewport.AutoScrollMinSize = new Size(0, height);
        }
        finally { arrangingHeight = false; }
    }

    private void BuildEditors()
    {
        foreach (var column in definition.Columns)
        {
            if (column.Name == definition.FilterColumn) continue;
            var field = new TableLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1, RowCount = 2, Margin = new Padding(6), Padding = new Padding(2)
            };
            field.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            field.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            field.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            string suffix = IsDate(columns[column.Name].DataType) ? " (ДД.ММ.ГГГГ)" : "";
            if (column.LookupTable is not null && !lookups.ContainsKey(column.Name)) suffix += " (список недоступен)";
            field.Controls.Add(new Label
            {
                Text = column.Label + suffix, AutoSize = true, Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 4)
            }, 0, 0);
            Control editor;
            if (lookups.TryGetValue(column.Name, out var options))
            {
                var combo = new ComboBox
                {
                    Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList,
                    DataSource = new List<LookupItem>(options), DisplayMember = nameof(LookupItem.Label)
                };
                combo.SelectedIndexChanged += (_, _) => EditorChanged();
                editor = combo;
            }
            else
            {
                var box = new TextBox { Dock = DockStyle.Top, Margin = Padding.Empty };
                if (column.Name.Contains("description", StringComparison.OrdinalIgnoreCase))
                { box.Multiline = true; box.Height = Font.Height * 3; box.ScrollBars = ScrollBars.Vertical; }
                box.TextChanged += (_, _) => EditorChanged();
                editor = box;
            }
            field.Controls.Add(editor, 0, 1);
            if (column.Hint is not null) { hints.SetToolTip(editor, column.Hint); hints.SetToolTip(field.Controls[0], column.Hint); }
            editorPanel.Controls.Add(field);
            editors[column.Name] = editor;
        }
        ArrangeEditors();
    }

    private void ArrangeEditors()
    {
        bool showEditors = editing;
        editorHost.Visible = showEditors;
        if (!showEditors) { layout.RowStyles[4].Height = 0; return; }
        if (editorHost.ClientSize.Width <= 0) return;
        // На узком окне поля переносятся в меньшее количество колонок.
        int gap = Math.Max(12, Font.Height);
        int width = Math.Max(100, editorHost.ClientSize.Width - SystemInformation.VerticalScrollBarWidth);
        int count = Math.Clamp(width / Math.Max(240, Font.Height * 14), 1, 3);
        editorPanel.SuspendLayout();
        editorPanel.MinimumSize = new Size(width, 0);
        editorPanel.MaximumSize = new Size(width, 0);
        foreach (Control field in editorPanel.Controls)
        {
            int fieldWidth = Math.Max(80, width / count - field.Margin.Horizontal - 2);
            // AutoSize рассчитывает высоту, но ширина остаётся общей для всех полей строки.
            field.MinimumSize = new Size(fieldWidth, 0);
            field.MaximumSize = new Size(fieldWidth, 0);
            if (field.Controls[0] is Label label) label.MaximumSize = new Size(Math.Max(60, field.Width - gap), 0);
        }
        editorPanel.ResumeLayout(true);
        int preferred = editorPanel.GetPreferredSize(new Size(width, 0)).Height + gap;
        int maximum = Math.Max(Font.Height * 4, ClientSize.Height / 3);
        layout.RowStyles[4].Height = Math.Min(Math.Max(Font.Height * 3, preferred), maximum);
    }

    private void BuildGridColumns()
    {
        grid.Columns.Clear();
        if (ShowInstanceNumber)
            grid.Columns.Add(new DataGridViewTextBoxColumn
            { Name = "id", DataPropertyName = "id", HeaderText = "Номер экземпляра", ReadOnly = true, MinimumWidth = 100, SortMode = DataGridViewColumnSortMode.Programmatic });
        foreach (var column in definition.Columns)
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = column.Name, HeaderText = column.Label, DataPropertyName = column.LookupTable is null ? column.Name : column.Name + "_display",
                ToolTipText = column.Hint ?? "",
                ReadOnly = true, MinimumWidth = 100, SortMode = DataGridViewColumnSortMode.Programmatic
            });
    }

    private string DisplayValue(string name, object value)
    {
        if (value is DBNull) return "";
        if (columns.TryGetValue(name, out var info) && IsDate(info.DataType))
            return value switch
            {
                DateOnly date => date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
                DateTime date => date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
                DateTimeOffset date => date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
                _ => Convert.ToString(value, CultureInfo.CurrentCulture) ?? ""
            };
        if (lookups.TryGetValue(name, out var items))
            return items.FirstOrDefault(x => Equals(x.Id, value))?.Label ?? "";
        if (definition.Columns.Any(c => c.Name == name && c.LookupTable is not null)) return "Связанный объект недоступен";
        return Convert.ToString(value, CultureInfo.CurrentCulture) ?? "";
    }

    private void FormatCell(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.Value is null) return;
        e.Value = DisplayValue(grid.Columns[e.ColumnIndex].DataPropertyName, e.Value);
        e.FormattingApplied = true;
    }

    private void Search()
    {
        if (!ready || busy || !ConfirmDiscard()) return;
        ApplySearch();
    }

    // Единственный способ сортировки - заголовок столбца. Повторный щелчок меняет направление.
    private void SortByHeader(int index)
    {
        if (!ready || busy || index < 0 || !ConfirmDiscard()) return;
        string field = grid.Columns[index].DataPropertyName;
        sortDescending = sortedField == field && !sortDescending;
        sortedField = field;
        ApplySearch();
    }

    private bool IsNumericFilter(string name)
    {
        var column = definition.Columns.FirstOrDefault(c => c.Name == name);
        if (column?.LookupTable is not null) return column.LookupLabel is "number" or "id";
        return columns.TryGetValue(name, out var info) && info.DataType is "smallint" or "integer" or "bigint" or "numeric" or "decimal" or "real" or "double precision" or "money";
    }
    private bool IsDateFilter => (filterColumn.SelectedItem as FieldChoice)?.Name is string name
        && columns.TryGetValue(name, out var info) && IsDate(info.DataType);

    private void UpdateFilterControls()
    {
        string previous = Convert.ToString(filterCondition.SelectedItem) ?? "Содержит";
        filterCondition.Items.Clear(); filterCondition.Items.AddRange(["Содержит", "Равно"]);
        if ((filterColumn.SelectedItem as FieldChoice)?.Name is string name && IsNumericFilter(name))
            filterCondition.Items.AddRange(["Больше", "Меньше"]);
        filterCondition.SelectedItem = filterCondition.Items.Contains(previous) ? previous : "Содержит";
        filterCondition.Visible = searchBox.Visible = !IsDateFilter;
        dateRangePanel.Visible = IsDateFilter;
    }

    private void ApplySearch()
    {
        if (records is null) return;
        string query = searchBox.Text.Trim();
        // Поиск по значениям, которые пользователь видит: названия связей и даты ДД.ММ.ГГГГ.
        var filtered = records.Clone();
        // Видимые номера складов/цехов сортируются как числа: 1, 2, 10, а не 1, 10, 2.
        var numericLabels = definition.Columns.Where(c => c.LookupLabel == "number"
            && records.AsEnumerable().All(r => r[c.Name] is DBNull || DisplayValue(c.Name, r[c.Name]).Length == 0 || decimal.TryParse(DisplayValue(c.Name, r[c.Name]), out _)))
            .Select(c => c.Name).ToHashSet();
        foreach (var column in definition.Columns.Where(c => c.LookupTable is not null))
            filtered.Columns.Add(column.Name + "_display", numericLabels.Contains(column.Name) ? typeof(decimal) : typeof(string));
        var names = (filterColumn.SelectedItem as FieldChoice)?.Name is string field ? new List<string> { field }
            : definition.Columns.Select(c => c.Name).Concat(ShowInstanceNumber ? new[] { "id" } : []).ToList();
        List<DataRow> matches;
        try
        {
            if (IsDateFilter && (dateFromBox.Text.Length > 0 || dateToBox.Text.Length > 0))
            {
                if (!DateOnly.TryParseExact(dateFromBox.Text, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var first)
                    || !DateOnly.TryParseExact(dateToBox.Text, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var last)) throw new FormatException(DateError);
                if (first > last) throw new FormatException("Дата «с» не должна быть позже даты «по».");
                matches = records.AsEnumerable().Where(row => row[names[0]] is not DBNull
                    && AsDate(row[names[0]]) >= first && AsDate(row[names[0]]) <= last).ToList();
            }
            else matches = records.AsEnumerable().Where(row => IsDateFilter || query.Length == 0 || names.Any(name => MatchesFilter(name, row[name], query))).ToList();
        }
        catch (FormatException ex) { message.Text = ex.Message; return; }
        foreach (DataRow row in matches)
            {
                filtered.ImportRow(row);
                foreach (var column in definition.Columns.Where(c => c.LookupTable is not null))
                {
                    string shown = DisplayValue(column.Name, row[column.Name]);
                    filtered.Rows[^1][column.Name + "_display"] = numericLabels.Contains(column.Name)
                        ? shown.Length == 0 ? DBNull.Value : decimal.Parse(shown) : shown;
                }
            }
        changing = true;
        if (sortedField is not null && filtered.Columns.Contains(sortedField))
            filtered.DefaultView.Sort = "[" + sortedField + "] " + (sortDescending ? "DESC" : "ASC");
        grid.DataSource = filtered;
        foreach (DataGridViewColumn column in grid.Columns)
            column.HeaderCell.SortGlyphDirection = column.DataPropertyName == sortedField
                ? sortDescending ? SortOrder.Descending : SortOrder.Ascending : SortOrder.None;
        grid.ClearSelection();
        grid.CurrentCell = null;
        changing = false;
        SetRecord(null, false);
        message.Text = $"Записей: {filtered.Rows.Count}";
    }

    private bool MatchesFilter(string name, object value, string query)
    {
        if (value is DBNull) return false;
        string shown = DisplayValue(name, value);
        if (filterCondition.SelectedIndex == 0) return shown.Contains(query, StringComparison.CurrentCultureIgnoreCase);
        if ((filterColumn.SelectedItem as FieldChoice)?.Name is null)
            return shown.Equals(query, StringComparison.CurrentCultureIgnoreCase);
        int comparison;
        if (IsNumericFilter(name))
        {
            if (!decimal.TryParse(query, NumberStyles.Number, CultureInfo.CurrentCulture, out var target)) throw new FormatException("Введите число для выбранного поля.");
            // Сравниваем видимый номер склада/цеха, а не технический внешний ключ.
            var column = definition.Columns.FirstOrDefault(c => c.Name == name);
            string number = column?.LookupLabel == "number" ? shown : Convert.ToString(value, CultureInfo.CurrentCulture) ?? "";
            if (!decimal.TryParse(number, NumberStyles.Number, CultureInfo.CurrentCulture, out var actual)) return false;
            comparison = actual.CompareTo(target);
        }
        else
        {
            if (filterCondition.SelectedIndex >= 2) throw new FormatException("Сравнение «Больше/Меньше» применяется к числам и датам.");
            comparison = string.Compare(shown, query, StringComparison.CurrentCultureIgnoreCase);
        }
        return filterCondition.SelectedIndex switch { 1 => comparison == 0, 2 => comparison > 0, 3 => comparison < 0, _ => false };
    }
    private static DateOnly AsDate(object value) => value is DateOnly only ? only : DateOnly.FromDateTime(Convert.ToDateTime(value));

    private void Grid_SelectionChanged(object? sender, EventArgs e)
    {
        if (changing || busy || !ready || grid.CurrentRow?.DataBoundItem is not DataRowView row) return;
        if (selectedRow is not null && ReferenceEquals(selectedRow.Row, row.Row)) return;
        if (!ConfirmDiscard())
        {
            // Восстанавливаем прежнюю строку; её поля остаются нетронутыми.
            changing = true;
            grid.ClearSelection();
            grid.CurrentCell = null;
            if (selectedRow is not null)
                foreach (DataGridViewRow gridRow in grid.Rows)
                    if (gridRow.DataBoundItem is DataRowView old && ReferenceEquals(old.Row, selectedRow.Row))
                    { grid.CurrentCell = gridRow.Cells[0]; gridRow.Selected = true; break; }
            changing = false;
            return;
        }
        SetRecord(row, false);
    }

    private void SetRecord(DataRowView? row, bool newRecord, bool openEditor = false)
    {
        changing = true;
        fieldErrors.Clear();
        adding = newRecord;
        editing = openEditor;
        selectedRow = row;
        selectedId = row?["id"];
        foreach (var column in definition.Columns)
        {
            if (!editors.ContainsKey(column.Name)) continue;
            object value = row?[column.Name] ?? DBNull.Value;
            if (editors[column.Name] is ComboBox combo)
            {
                var options = (List<LookupItem>)combo.DataSource!;
                var choice = options.FirstOrDefault(x => Equals(x.Id, value is DBNull ? null : value));
                if (choice is null)
                {
                    choice = new LookupItem(value, "");
                    options.Add(choice);
                    combo.DataSource = null;
                    combo.DataSource = options;
                    combo.DisplayMember = nameof(LookupItem.Label);
                }
                combo.SelectedItem = choice;
            }
            else
                ((TextBox)editors[column.Name]).Text = column.LookupTable is null
                    ? DisplayValue(column.Name, value)
                    : value is DBNull ? "" : "Связанный объект недоступен";
            if (newRecord && column.LookupTable is null && editors[column.Name] is TextBox input)
                input.Text = DefaultText(column.Name);
        }
        originalValues.Clear();
        foreach (var name in editors.Keys) originalValues[name] = EditorRawValue(name);
        dirty = false;
        changing = false;
        UpdateState();
        RecordSelected?.Invoke(this, EventArgs.Empty);
    }

    private object? EditorRawValue(string name) => editors[name] is ComboBox combo
        ? (combo.SelectedItem as LookupItem)?.Id : ((TextBox)editors[name]).Text;

    // Только начальные значения формы: запись появится в БД после повторного «Добавить».
    private string DefaultText(string name)
    {
        if (columns[name].DataType == "date")
            return columns[name].Nullable ? "" : DateOnly.FromDateTime(DateTime.Today).ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        return name switch
        {
            "number" => ((records?.AsEnumerable().Where(r => r[name] is not DBNull)
                .Select(r => Convert.ToInt64(r[name])).DefaultIfEmpty(0).Max() ?? 0) + 1).ToString(CultureInfo.InvariantCulture),
            "unit_price" or "issued_count" => "0",
            "count" => definition.Table == "raw_material" ? "0" : "1",
            "detail_count" or "completion_period" or "average_duration" => "1",
            _ => "" // Названия, коды и ответственных пользователь указывает сам.
        };
    }

    private void EditorChanged()
    {
        if (changing) return;
        dirty = editors.Keys.Any(name => !Equals(EditorRawValue(name), originalValues.GetValueOrDefault(name)));
        UpdateState();
    }

    private void UpdateState()
    {
        bool writable = adding ? context.MenuItem.CanWrite : selectedId is not null && context.MenuItem.CanEdit;
        foreach (var pair in editors)
            pair.Value.Enabled = ready && !busy && editing && writable && !columns[pair.Key].IsGenerated && !columns[pair.Key].IsIdentity
                && (definition.Columns.First(c => c.Name == pair.Key).LookupTable is null || lookups.ContainsKey(pair.Key));
        addButton.Enabled = ready && !busy && context.MenuItem.CanWrite
            && (definition.FilterColumn is null || definition.FilterValue is not null) && !definition.ShowAllParents;
        editButton.Enabled = ready && !busy && !adding && writable;
        deleteButton.Enabled = ready && !busy && !adding && selectedId is not null && context.MenuItem.CanDelete;
        cancelButton.Enabled = ready && !busy && (editing || dirty);
        grid.Enabled = ready && !busy;
        searchBox.Enabled = searchButton.Enabled = ready && !busy;
        filterColumn.Enabled = filterCondition.Enabled = ready && !busy;
        dateFromBox.Enabled = dateToBox.Enabled = ready && !busy;
        modeLabel.Text = (editing ? adding ? "Добавление записи - заполните поля и снова нажмите «Добавить»" : "Изменение записи - исправьте поля и снова нажмите «Изменить»"
            : selectedId is null ? "Выберите запись или нажмите «Добавить»" : writable ? "Запись выбрана. Нажмите «Изменить» для открытия полей" : "Режим: просмотр записи")
            + (dirty ? " • Есть несохранённые изменения" : "");
        if (definition.ShowAllParents && selectedId is null) modeLabel.Text = "Обзор всех складов. Для добавления выберите конкретный склад.";
        ArrangeEditors();
    }

    private void SetBusy(bool value) { busy = value; UpdateState(); }

    private bool ConfirmDiscard() => (CanChangeRecord?.Invoke() ?? true) && (!dirty || MessageBox.Show(this,
        "Есть несохранённые изменения. Продолжить и потерять изменения?", "Несохранённые изменения",
        MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes);

    private void StartNewRecord()
    {
        if (!ready || busy || !context.MenuItem.CanWrite || definition.ShowAllParents) return;
        changing = true;
        grid.ClearSelection(); grid.CurrentCell = null;
        changing = false;
        SetRecord(null, true, true);
        message.Text = "Заполните поля и повторно нажмите «Добавить».";
    }

    private void StartEditRecord()
    {
        if (!ready || busy || selectedId is null || !context.MenuItem.CanEdit || !ConfirmDiscard()) return;
        SetRecord(selectedRow, false, true);
        message.Text = "Исправьте поля и повторно нажмите «Изменить».";
    }

    private void CancelChanges()
    {
        if (!ConfirmDiscard()) return;
        SetRecord(selectedRow, false);
        message.Text = "Изменения отменены.";
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!e.Cancel && (busy || !ConfirmDiscard())) e.Cancel = true;
    }

    private sealed record ColumnInfo(string DataType, bool Nullable, bool HasDefault, bool IsIdentity, bool IsGenerated,
        int? MaxLength, int? Precision, int? Scale);
    private sealed record LookupItem(object? Id, string Label);
    private sealed record FieldChoice(string? Name, string Label);
}

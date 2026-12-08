using System.Data;
using System.Globalization;
using Npgsql;
using NpgsqlTypes;
using ProductionApp.Common;
namespace ProductionApp.Modules.Documents;

internal sealed class DocumentsForm : Form
{
    private readonly ModuleContext context;
    private readonly bool custom;
    private readonly ReportDefinition? fixedReport;
    private readonly ComboBox report = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 450 };
    private readonly TextBox from = new() { Width = 110 }, to = new() { Width = 110 }, parameter = new() { Width = 140 };
    private readonly TextBox sql = new() { Multiline = true, AcceptsReturn = true, AcceptsTab = true, ScrollBars = ScrollBars.Both, Dock = DockStyle.Fill, Font = new Font("Consolas", 11) };
    private readonly Label message = new() { AutoSize = true, ForeColor = AppTheme.Error };
    private readonly DataGridView grid = new() { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
        BackgroundColor = AppTheme.Surface, ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells };
    private readonly Button run = UiHelpers.Button("Выполнить", AppTheme.Accent);
    private bool busy;
    public DocumentsForm(string command, ModuleContext context)
    {
        this.context = context; custom = command == "CustomQuery";
        bool reportHub = command == "Reports";
        fixedReport = reportHub || custom ? null : ReportDefinitions.All.FirstOrDefault(r => r.Command == command);
        AppTheme.Apply(this); Text = custom ? "SQL-запросы - только чтение" : reportHub ? "Готовые отчёты"
            : ReportDefinitions.All.FirstOrDefault(r => r.Command == command)?.Title ?? "Готовые отчёты";
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, custom ? 210 : 0)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(UiHelpers.Title(Text), 0, 0);
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        if (!custom)
        {
            var allowed = ReportDefinitions.All.Where(r => context.ForItem(r.Id) is not null && (reportHub || r.Command == command)).ToList();
            report.DataSource = allowed; report.DisplayMember = nameof(ReportDefinition.Title);
            var selected = allowed.FirstOrDefault(r => r.Command == command);
            if (selected is not null) report.SelectedItem = selected;
            // До миграции меню старый пункт открывает один отчёт, а не ещё один список всех отчётов.
            if (reportHub) toolbar.Controls.Add(report);
            from.Text = new DateOnly(DateTime.Today.Year, 1, 1).ToString("dd.MM.yyyy"); to.Text = DateTime.Today.ToString("dd.MM.yyyy");
            toolbar.Controls.Add(new Label { Text = "С:", AutoSize = true }); toolbar.Controls.Add(from);
            toolbar.Controls.Add(new Label { Text = "По:", AutoSize = true }); toolbar.Controls.Add(to);
            toolbar.Controls.Add(new Label { Text = "Номер цеха / код детали:", AutoSize = true }); toolbar.Controls.Add(parameter);
            report.SelectedIndexChanged += (_, _) => UpdateParameters();
            UpdateParameters();
        }
        else
        {
            var description = new Label { AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, 8) };
            void InsertTemplate(SqlTemplate template)
            { if (busy) return; sql.Text = template.Sql.ReplaceLineEndings(Environment.NewLine); description.Text = template.Description; }
            foreach (var template in SqlTemplates.All)
            {
                var button = UiHelpers.Button(template.Name);
                button.Click += (_, _) => InsertTemplate(template); toolbar.Controls.Add(button);
            }
            InsertTemplate(SqlTemplates.All[0]);
            var editor = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            editor.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            editor.SizeChanged += (_, _) => description.MaximumSize = new Size(Math.Max(160, editor.ClientSize.Width - 12), 0);
            editor.RowStyles.Add(new RowStyle(SizeType.AutoSize)); editor.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            editor.Controls.Add(description, 0, 0); editor.Controls.Add(sql, 0, 1); layout.Controls.Add(editor, 0, 2);
        }
        toolbar.Controls.Add(run); run.Click += async (_, _) => await ExecuteAsync();
        var clear = UiHelpers.Button("Очистить"); clear.Click += (_, _) => { if (!busy) { sql.Clear(); grid.DataSource = null; message.Text = ""; } };
        if (custom) toolbar.Controls.Add(clear);
        var export = UiHelpers.Button("Экспорт CSV"); export.Click += (_, _) => CsvExport.SaveGrid(this, grid, "report"); toolbar.Controls.Add(export);
        layout.Controls.Add(toolbar, 0, 1);
        layout.Controls.Add(message, 0, 3); layout.Controls.Add(grid, 0, 4); Controls.Add(layout);
        grid.CellFormatting += (_, e) => { if (e.Value is DateTime date) { e.Value = date.ToString("dd.MM.yyyy"); e.FormattingApplied = true; } };
    }
    private void UpdateParameters()
    {
        var definition = fixedReport ?? report.SelectedItem as ReportDefinition;
        if (definition is null) return;
        parameter.Enabled = definition.WorkshopParameter || definition.DetailParameter;
        from.Enabled = to.Enabled = !parameter.Enabled;
    }
    private async Task ExecuteAsync()
    {
        if (busy) return;
        // У старого отдельного отчёта ComboBox не размещён на форме и не имеет выбранного элемента.
        // Его определение храним явно; реальные права всё равно перечитываются перед выполнением.
        var definition = fixedReport ?? report.SelectedItem as ReportDefinition;
        if (!custom && definition is null) { message.Text = "Выберите доступный отчёт."; return; }
        int permission = custom ? 37 : definition?.Id ?? -1;
        busy = true; run.Enabled = false;
        try
        {
            var current = await context.Database.GetMenuAsync(context.User.Id);
            if (!current.Any(item => item.Id == permission && item.CanRead)) { message.Text = "Нет права выполнения выбранного запроса."; return; }
            DataTable result;
            if (custom) result = await ReadOnlySql.ExecuteAsync(context.Database, sql.Text);
            else
            {
                await using var connection = await context.Database.OpenConnectionAsync();
                await using var command = new NpgsqlCommand(definition!.Sql, connection);
                if (definition.WorkshopParameter)
                {
                    int number = 0;
                    if (!string.IsNullOrWhiteSpace(parameter.Text) && (!int.TryParse(parameter.Text, out number) || number <= 0)) { message.Text = "Введите положительный номер цеха либо оставьте поле пустым для всех цехов."; return; }
                    command.Parameters.AddWithValue("number", number);
                }
                else if (definition.DetailParameter) command.Parameters.AddWithValue("code", parameter.Text.Trim());
                else
                {
                    if (!DateOnly.TryParseExact(from.Text, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var begin)
                        || !DateOnly.TryParseExact(to.Text, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end) || begin > end)
                    { message.Text = "Введите корректный период в формате ДД.ММ.ГГГГ."; return; }
                    command.Parameters.AddWithValue("from", NpgsqlDbType.Date, begin); command.Parameters.AddWithValue("to", NpgsqlDbType.Date, end);
                }
                await using var reader = await command.ExecuteReaderAsync(); result = new DataTable(); result.Load(reader);
            }
            grid.DataSource = result; message.Text = $"Строк: {result.Rows.Count}" + (custom ? " (отображается не более 1000)" : "");
        }
        catch (ArgumentException ex) { message.Text = ex.Message; }
        catch (Exception ex) when (ex is FormatException or OverflowException or System.Xml.XmlException)
        { message.Text = "Результат содержит значения, которые нельзя отобразить в таблице. Уточните запрос или приведите такие столбцы к text."; }
        catch (NpgsqlException ex) { message.Text = UiHelpers.DatabaseError(ex); }
        finally { busy = false; run.Enabled = true; }
    }
    protected override void OnFormClosing(FormClosingEventArgs e) { base.OnFormClosing(e); if (busy) e.Cancel = true; }
}

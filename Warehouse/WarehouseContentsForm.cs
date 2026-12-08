using Npgsql;
using ProductionApp.Common;
namespace ProductionApp.Modules.Warehouse;

// Содержимое склада и управление перечнем складов размещены в одном окне.
internal sealed class WarehouseContentsForm : Form
{
    private Form? content;
    private readonly TableEditorForm management;
    private object? selected;
    private bool hasSelection;
    private bool loading;
    public WarehouseContentsForm(bool tools, ModuleContext context)
    {
        AppTheme.Apply(this); Text = tools ? "Инструментальные склады" : "Склады материалов";
        string command = tools ? "CentralToolWarehouse" : "Warehouse";
        var definition = ReferenceDefinitions.Get(command);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(8) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(UiHelpers.Title(Text), 0, 0);
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        var selector = new ComboBox { Width = 250, DropDownStyle = ComboBoxStyle.DropDownList };
        toolbar.Controls.AddRange([new Label { Text = "Номер склада:", AutoSize = true, Margin = new Padding(0, 8, 8, 0) }, selector]);
        layout.Controls.Add(toolbar, 0, 1);
        var tabs = new TabControl { Dock = DockStyle.Fill };
        var contents = new TabPage("Содержимое"); var warehouses = new TabPage("Перечень складов");
        tabs.TabPages.AddRange([contents, warehouses]); layout.Controls.Add(tabs, 0, 2);
        management = new TableEditorForm(definition, context); RelatedRecordsForm.Embed(management, warehouses);
        var itemContext = context.ForItem(tools ? 28 : 26);
        if (itemContext is not null)
        {
            var itemDefinition = ReferenceDefinitions.Get(tools ? "Tool" : "RawMaterial") with
            { FilterColumn = tools ? "central_tool_warehouse_id" : "warehouse_id" };
            // Справочник типов размещён здесь; используем его собственные права пункта 28.
            if (tools)
            {
                content = new RelatedRecordsForm("Тип инструмента → его физические экземпляры", itemDefinition, itemContext,
                    new RelatedTable("ToolInstance", 29, "tool_id"));
            }
            else content = new TableEditorForm(itemDefinition, itemContext);
            RelatedRecordsForm.Embed(content, contents);
        }
        else contents.Controls.Add(new Label { Text = "Нет права просмотра содержимого склада.", Dock = DockStyle.Fill });
        Controls.Add(layout);
        async Task LoadChoices()
        {
            if (loading || hasSelection && (!CanLeaveContent() || !management.CanLeave())) return;
            loading = true;
            try
            {
                await using var connection = await context.Database.OpenConnectionAsync();
                await using var query = new NpgsqlCommand($"SELECT id, number FROM public.\"{definition.Table}\" ORDER BY number", connection);
                await using var reader = await query.ExecuteReaderAsync();
                var list = new List<Choice> { new(null, "Все склады") };
                while (await reader.ReadAsync()) list.Add(new Choice(reader.GetInt32(0), reader.GetInt32(1).ToString()));
                selector.DisplayMember = nameof(Choice.Number); selector.DataSource = list;
                if (hasSelection && list.FirstOrDefault(c => Equals(c.Id, selected)) is Choice previous) selector.SelectedItem = previous;
            }
            catch (NpgsqlException ex) { MessageBox.Show(this, UiHelpers.DatabaseError(ex)); }
            finally { loading = false; }
            if (selector.SelectedItem is Choice choice) await Filter(choice.Id);
        }
        async Task Filter(object? id)
        {
            loading = true; selector.Enabled = false;
            try
            {
                bool applied = content switch
                {
                    RelatedRecordsForm linked => await linked.ApplyFilterAsync(id, showAllParents: id is null),
                    TableEditorForm table => await table.ApplyFilterAsync(id, showAllParents: id is null),
                    _ => true
                };
                if (applied) { selected = id; hasSelection = true; }
                else selector.SelectedItem = ((List<Choice>)selector.DataSource!).FirstOrDefault(x => Equals(x.Id, selected));
            }
            finally { loading = false; selector.Enabled = true; }
        }
        selector.SelectedIndexChanged += async (_, _) =>
        {
            if (loading || selector.SelectedItem is not Choice choice) return;
            if (hasSelection && !CanLeaveContent())
            {
                loading = true; selector.SelectedItem = ((List<Choice>)selector.DataSource!).FirstOrDefault(x => Equals(x.Id, selected)); loading = false;
                return;
            }
            await Filter(choice.Id);
        };
        tabs.SelectedIndexChanged += async (_, _) => { if (tabs.SelectedIndex == 0) await LoadChoices(); };
        Load += async (_, _) => await LoadChoices();
    }
    private bool CanLeaveContent() => content switch { RelatedRecordsForm linked => linked.CanLeave(), TableEditorForm table => table.CanLeave(), _ => true };
    protected override void OnFormClosing(FormClosingEventArgs e)
    { base.OnFormClosing(e); if (loading || !CanLeaveContent() || !management.CanLeave()) e.Cancel = true; }
    private sealed record Choice(int? Id, string Number);
}

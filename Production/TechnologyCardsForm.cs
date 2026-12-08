using Npgsql;
using ProductionApp.Common;
namespace ProductionApp.Modules.Production;

// Только операции выбранной детали. Нормы расхода и оснащение открываются отдельными командами.
internal sealed class TechnologyCardsForm : Form
{
    private readonly TableEditorForm records;
    private object? selected;
    private bool changing, loading;
    public TechnologyCardsForm(ModuleContext context)
    {
        AppTheme.Apply(this); Text = "Операции изготовления деталей";
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(8) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(UiHelpers.Title("Операции изготовления - выберите деталь"), 0, 0);
        var selector = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
        layout.Controls.Add(selector, 0, 1);
        records = new TableEditorForm(ReferenceDefinitions.Get("DetailOperation") with { FilterColumn = "detail_id" }, context);
        RelatedRecordsForm.Embed(records, layout); layout.SetCellPosition(records, new TableLayoutPanelCellPosition(0, 2));
        Controls.Add(layout);
        selector.SelectedIndexChanged += async (_, _) =>
        {
            if (changing || selector.SelectedItem is not Choice choice) return;
            if (selected is not null && !records.CanLeave())
            {
                changing = true; selector.SelectedItem = ((List<Choice>)selector.DataSource!).FirstOrDefault(c => Equals(c.Id, selected)); changing = false; return;
            }
            selected = choice.Id; await records.ApplyFilterAsync(selected);
        };
        Load += async (_, _) =>
        {
            loading = true;
            try
            {
                await using var connection = await context.Database.OpenConnectionAsync();
                await using var command = new NpgsqlCommand("SELECT id, code || ' - ' || name FROM public.detail ORDER BY code", connection);
                await using var reader = await command.ExecuteReaderAsync(); var choices = new List<Choice>();
                while (await reader.ReadAsync()) choices.Add(new Choice(reader.GetInt32(0), reader.GetString(1)));
                selector.DisplayMember = nameof(Choice.Label); selector.DataSource = choices;
            }
            catch (NpgsqlException ex) { selector.Enabled = false; MessageBox.Show(this, UiHelpers.DatabaseError(ex)); }
            finally { loading = false; }
        };
    }
    protected override void OnFormClosing(FormClosingEventArgs e) { base.OnFormClosing(e); if (loading || !records.CanLeave()) e.Cancel = true; }
    private sealed record Choice(int Id, string Label);
}

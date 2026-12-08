using Npgsql;

namespace ProductionApp.Common;

// Выбор объекта и независимые таблицы связей: например, две специализации цеха.
public sealed class SelectedTabsForm : Form
{
    private readonly List<TableEditorForm> editors = [];
    private object? currentId;
    private bool changing, loading;
    public SelectedTabsForm(string title, string selectorCommand, string labelColumn, ModuleContext context,
        params RelatedTable[] tabs)
    {
        AppTheme.Apply(this); Text = title;
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(10) };
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.Controls.Add(new Label { Text = title, AutoSize = true, Font = new Font(Font, FontStyle.Bold) }, 0, 0);
        var selector = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
        panel.Controls.Add(selector, 0, 1);
        var pages = new TabControl { Dock = DockStyle.Fill };
        panel.Controls.Add(pages, 0, 2);
        foreach (var tab in tabs)
        {
            var rights = context.ForItem(tab.PermissionId);
            if (rights is null) continue;
            var definition = ReferenceDefinitions.Get(tab.Command) with { FilterColumn = tab.ForeignKey };
            var editor = new TableEditorForm(definition, rights);
            var page = new TabPage(definition.Title);
            pages.TabPages.Add(page); RelatedRecordsForm.Embed(editor, page);
            editors.Add(editor);
        }
        Controls.Add(panel);
        Load += async (_, _) =>
        {
            loading = true;
            try
            {
                var source = ReferenceDefinitions.Get(selectorCommand);
                // Имена получены из фиксированного описания, значения здесь не конкатенируются.
                if (!source.Columns.Any(c => c.Name == labelColumn)) throw new InvalidOperationException();
                await using var connection = await context.Database.OpenConnectionAsync();
                await using var command = new NpgsqlCommand($"SELECT id, \"{labelColumn}\"::text AS label FROM public.\"{source.Table}\" ORDER BY 2", connection);
                await using var reader = await command.ExecuteReaderAsync();
                var choices = new List<Choice>();
                while (await reader.ReadAsync()) choices.Add(new Choice(reader.GetValue(0), reader.GetString(1)));
                selector.DisplayMember = nameof(Choice.Label);
                selector.DataSource = choices;
            }
            catch (NpgsqlException)
            {
                selector.Enabled = false;
                MessageBox.Show(this, "Не удалось прочитать список объектов. Проверьте подключение и права на связанный справочник.");
            }
            finally { loading = false; }
        };
        selector.SelectedIndexChanged += async (_, _) =>
        {
            if (changing || selector.SelectedItem is not Choice choice) return;
            if (currentId is not null && !editors.All(editor => editor.CanLeave()))
            {
                changing = true;
                selector.SelectedItem = ((List<Choice>)selector.DataSource!).FirstOrDefault(c => Equals(c.Id, currentId));
                changing = false; return;
            }
            currentId = choice.Id;
            foreach (var editor in editors) await editor.ApplyFilterAsync(currentId);
        };
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!e.Cancel && (loading || !editors.All(editor => editor.CanLeave()))) e.Cancel = true;
    }
    private sealed record Choice(object Id, string Label);
}

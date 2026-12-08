namespace ProductionApp.Common;

public sealed record RelatedTable(string Command, int PermissionId, string ForeignKey, string MasterColumn = "id");

// Одна схема master-detail для заявок, складов, деталей и операций.
// Связь подставляется формой, пользователь не вводит ID выбранного родителя.
public sealed class RelatedRecordsForm : Form
{
    private readonly TableEditorForm master;
    private readonly List<(TableEditorForm Editor, string MasterColumn)> details = [];
    public bool CanLeave() => master.CanLeave();
    public Task<bool> ApplyFilterAsync(object? id, bool showAllParents = false) => master.ApplyFilterAsync(id, showAllParents);

    public RelatedRecordsForm(string title, ReferenceDefinition masterDefinition, ModuleContext masterContext,
        params RelatedTable[] related)
    {
        AppTheme.Apply(this);
        Text = title;
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal,
            Panel1MinSize = 0, Panel2MinSize = 0 };
        master = new TableEditorForm(masterDefinition, masterContext);
        Embed(master, split.Panel1);
        var tabs = new TabControl { Dock = DockStyle.Fill };
        split.Panel2.Controls.Add(tabs);
        foreach (var child in related)
        {
            var childContext = masterContext.ForItem(child.PermissionId);
            if (childContext is null) continue;
            var definition = ReferenceDefinitions.Get(child.Command) with { FilterColumn = child.ForeignKey };
            var editor = new TableEditorForm(definition, childContext);
            var page = new TabPage(definition.Title);
            tabs.TabPages.Add(page);
            Embed(editor, page);
            details.Add((editor, child.MasterColumn));
        }
        if (details.Count == 0)
        {
            split.Panel2Collapsed = true;
        }
        // Две полноценные таблицы не должны сжиматься до нулевой высоты в небольшом окне.
        var viewport = new Panel { Dock = DockStyle.Fill, AutoScroll = true, AutoScrollMinSize = new Size(0, Font.Height * 56) };
        viewport.Controls.Add(split); Controls.Add(viewport);
        Shown += (_, _) => { if (!split.Panel2Collapsed) split.SplitterDistance = Math.Max(0, split.Height / 2); };
        master.CanChangeRecord = () => details.All(item => item.Editor.CanLeave());
        master.RecordSelected += async (_, _) =>
        {
            foreach (var detail in details)
                await detail.Editor.ApplyFilterAsync(master.SelectedValue(detail.MasterColumn));
        };
    }

    public static void Embed(Form form, Control parent)
    {
        form.TopLevel = false;
        form.FormBorderStyle = FormBorderStyle.None;
        form.Dock = DockStyle.Fill;
        parent.Controls.Add(form);
        form.Show();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!e.Cancel && !master.CanLeave()) e.Cancel = true;
    }
}

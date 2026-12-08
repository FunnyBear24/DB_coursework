using ProductionApp.Common;
namespace ProductionApp.Modules.Help;

internal sealed class HelpForm : Form
{
    public HelpForm()
    {
        AppTheme.Apply(this); Text = "О программе";
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(16) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(UiHelpers.Title(Text), 0, 0);
        var page = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        var text = new Label { AutoSize = true, ForeColor = AppTheme.Text, Padding = new Padding(12), TabStop = false };
        page.SizeChanged += (_, _) => text.MaximumSize = new Size(Math.Max(160, page.ClientSize.Width - 24), 0);
        text.Text = """
            АИС «Производственное предприятие»

            Учебное приложение для производственного и складского учёта.
            Автор: Дорошенко А. В.
            Группа: АВТ-412.

            C# • .NET 10 • Windows Forms • Npgsql • PostgreSQL • LiveCharts2
            Головное приложение EXE и функциональные DLL с явной загрузкой.
            Меню и права действий получаются из PostgreSQL.
            """;
        page.Controls.Add(text); layout.Controls.Add(page, 0, 1); Controls.Add(layout);
    }
}

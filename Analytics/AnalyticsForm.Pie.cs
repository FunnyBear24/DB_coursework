using System.Data;
using ProductionApp.Common;
using SkiaSharp;

namespace ProductionApp.Modules.Analytics;

// Оформление круговой диаграммы: крупный круг и отдельная обычная WinForms-легенда.
internal sealed partial class AnalyticsForm
{
    private static SKColor[] PieColors(int count)
    {
        var colors = new[] { SKColor.Parse("#4E9BD9"), SKColor.Parse("#DFA05B"), SKColor.Parse("#44AFA0"),
            SKColor.Parse("#D56B70"), SKColor.Parse("#A38BC4"), SKColor.Parse("#D5BA63"),
            SKColor.Parse("#68BAC9"), SKColor.Parse("#CF8FB1"), SKColor.Parse("#A98A70"), SKColor.Parse("#8FA3BA") };
        // При расширении справочника цвета не повторяются по кругу короткой палитры.
        return count <= colors.Length ? colors : Enumerable.Range(0, count)
            .Select(i => SKColor.FromHsv(360f * i / count, 60, 80)).ToArray();
    }

    private Control CreatePieLayout(ChartPanel panel)
    {
        panel.PieBody = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        panel.Legend = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = Padding.Empty,
            Font = new Font(InterfacePreferences.Current.FontName, InterfacePreferences.Current.FontSize * 0.9F) };
        panel.PieBody.Controls.Add(panel.Chart);
        panel.PieBody.Controls.Add(panel.Legend);
        panel.Chart.Paint += (_, e) =>
        {
            if (panel.Data is null || panel.Data.Rows.Count == 0) return;
            double total = panel.Data.AsEnumerable().Sum(row => Convert.ToDouble(row["value"]));
            var center = new Rectangle((panel.Chart.Width - 70) / 2, (panel.Chart.Height - 70) / 2, 70, 70);
            TextRenderer.DrawText(e.Graphics, total.ToString("0") + "\nшт.", panel.Chart.Font, center, AppTheme.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        };
        panel.PieBody.SizeChanged += (_, _) => ArrangePie(panel);
        ArrangePie(panel);
        return panel.PieBody;
    }

    private void BuildPieLegend(ChartPanel panel, DataTable data)
    {
        var legend = panel.Legend!;
        legend.SuspendLayout();
        foreach (Control item in legend.Controls.Cast<Control>().ToArray()) item.Dispose();
        legend.Controls.Clear();
        var colors = PieColors(data.Rows.Count);
        for (int i = 0; i < data.Rows.Count; i++)
        {
            var item = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, RowCount = 1,
                Dock = DockStyle.Fill, Margin = new Padding(3, 3, 8, 3) };
            item.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 18));
            item.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            item.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var color = colors[i];
            item.Controls.Add(new Panel { BackColor = Color.FromArgb(color.Red, color.Green, color.Blue),
                Size = new Size(10, 10), Anchor = AnchorStyles.None, Margin = Padding.Empty }, 0, 0);
            item.Controls.Add(new Label { Text = Convert.ToString(data.Rows[i]["label"]), AutoSize = true,
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty }, 1, 0);
            legend.Controls.Add(item);
        }
        legend.Visible = data.Rows.Count > 0;
        legend.ResumeLayout(true);
        ArrangePie(panel);
    }

    private void ArrangePie(ChartPanel panel)
    {
        var body = panel.PieBody!;
        var legend = panel.Legend!;
        if (body.ClientSize.Width < 50) return;
        bool sideBySide = body.ClientSize.Width >= 520;
        body.SuspendLayout(); legend.SuspendLayout();
        body.ColumnStyles.Clear(); body.RowStyles.Clear();
        body.ColumnCount = sideBySide ? 2 : 1;
        body.RowCount = sideBySide ? 1 : 2;
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        if (sideBySide) body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Math.Min(240, body.Width * 0.43F)));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        if (!sideBySide) body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.SetCellPosition(panel.Chart, new TableLayoutPanelCellPosition(0, 0));
        body.SetCellPosition(legend, new TableLayoutPanelCellPosition(sideBySide ? 1 : 0, sideBySide ? 0 : 1));
        legend.ColumnCount = 1;
        legend.RowCount = Math.Max(1, legend.Controls.Count);
        legend.ColumnStyles.Clear(); legend.RowStyles.Clear();
        legend.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < legend.RowCount; i++) legend.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        int cellWidth = sideBySide ? (int)body.ColumnStyles[1].Width : body.ClientSize.Width;
        for (int i = 0; i < legend.Controls.Count; i++)
        {
            var item = (TableLayoutPanel)legend.Controls[i];
            legend.SetCellPosition(item, new TableLayoutPanelCellPosition(0, i));
            // Длинные названия переносятся, а не обрезаются.
            item.Controls[1].MaximumSize = new Size(Math.Max(60, cellWidth - 34), 0);
        }
        legend.ResumeLayout(true); body.ResumeLayout(true);
        UpdateChartHeight();
    }

    private void UpdateChartHeight()
    {
        int height = Math.Max(440, Font.Height * 24);
        var pie = panels.FirstOrDefault(p => p.Kind == ChartKind.Pie);
        if (pie?.PieBody is not null && pie.Legend is not null && pie.Data?.Rows.Count > 0)
        {
            int legendHeight = pie.Legend.GetPreferredSize(new Size(pie.Legend.Width, 0)).Height;
            // Список не отнимает у круга всё место. При нехватке высоты доступна прокрутка.
            int contentHeight = pie.PieBody.Width >= 520 ? Math.Max(280, legendHeight) : 280 + legendHeight;
            height = Math.Max(height, contentHeight + Font.Height * 6);
        }
        chartViewport.AutoScrollMinSize = new Size(0, height);
    }
}

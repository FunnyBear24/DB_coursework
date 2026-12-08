using System.Data;
using System.Globalization;
using LiveChartsCore;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Drawing.Geometries;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView.SKCharts;
using LiveChartsCore.SkiaSharpView.VisualElements;
using Npgsql;
using NpgsqlTypes;
using ProductionApp.Common;
using SkiaSharp;
namespace ProductionApp.Modules.Analytics;

// Одна страница: столбцы, круг и линия видны одновременно. Доступ проверяется для каждого показателя.
internal sealed partial class AnalyticsForm : Form
{
    private readonly ModuleContext context;
    private readonly TextBox from = new() { Width = 110 }, to = new() { Width = 110 };
    private readonly ComboBox exportTarget = new() { Width = 340, DropDownWidth = 650, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Label status = new() { AutoSize = true };
    private readonly List<ChartPanel> panels = [];
    private readonly Panel chartViewport = new() { Dock = DockStyle.Fill, AutoScroll = true };
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 30000 };
    private readonly Button refresh = UiHelpers.Button("Обновить графики", AppTheme.Accent);
    private readonly CancellationTokenSource lifetime = new();
    private bool busy, resourcesReleased;

    public AnalyticsForm(ModuleContext context)
    {
        this.context = context; AppTheme.Apply(this); Text = "Аналитика";
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(10) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 4; i++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(UiHelpers.Title("Аналитика предприятия"), 0, 0);
        var filters = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        from.Text = new DateOnly(DateTime.Today.Year, 1, 1).ToString("dd.MM.yyyy"); to.Text = DateTime.Today.ToString("dd.MM.yyyy");
        var auto = new CheckBox { Text = "Обновлять раз в 30 секунд", AutoSize = true, Margin = new Padding(8) };
        filters.Controls.AddRange([new Label { Text = "Период с", AutoSize = true, Margin = new Padding(0, 8, 4, 0) }, from,
            new Label { Text = "по", AutoSize = true, Margin = new Padding(4, 8, 4, 0) }, to, refresh, auto]);
        layout.Controls.Add(filters, 0, 1);
        var export = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        var png = UiHelpers.Button("Экспорт PNG"); var csv = UiHelpers.Button("Экспорт CSV"); var data = UiHelpers.Button("Данные");
        export.Controls.AddRange([new Label { Text = "Показатель:", AutoSize = true, Margin = new Padding(0, 8, 4, 0) }, exportTarget, png, csv, data]);
        layout.Controls.Add(export, 0, 2); layout.Controls.Add(status, 0, 3);

        var charts = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
        charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34F));
        charts.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        // На небольшом окне графики прокручиваются, а не сжимаются до миниатюр.
        UpdateChartHeight(); FontChanged += (_, _) => UpdateChartHeight();
        chartViewport.Controls.Add(charts); layout.Controls.Add(chartViewport, 0, 4); Controls.Add(layout);
        AddPanel(charts, context.MenuItem.Id, "Выпуск по цехам, шт.", "Цех", "Детали, шт.", ChartKind.Column, """
            SELECT workshop_number::text AS label, SUM(produced_count)::double precision AS value
            FROM public.app_analytics_production_daily WHERE report_date BETWEEN @from AND @to
            GROUP BY workshop_id,workshop_number ORDER BY workshop_number
            """);
        // Круговая диаграмма использует одну единицу (штуки). Материалы с разными единицами не складываем.
        AddPanel(charts, context.MenuItem.Id, "Инструменты по заявкам, шт.", "Тип инструмента", "Запрошено, шт.", ChartKind.Pie, """
            SELECT tool_name AS label, SUM(requested_count)::double precision AS value
            FROM public.app_analytics_tools_daily WHERE report_date BETWEEN @from AND @to
            GROUP BY tool_id,tool_name ORDER BY tool_name
            """);
        AddPanel(charts, context.MenuItem.Id, "Наряды по месяцам, шт.", "Месяц", "Наряды, шт.", ChartKind.Line, """
            SELECT to_char(date_trunc('month',report_date), 'MM.YY') AS label, SUM(order_count)::double precision AS value
            FROM public.app_analytics_orders_daily WHERE report_date BETWEEN @from AND @to
            GROUP BY date_trunc('month',report_date) ORDER BY date_trunc('month',report_date)
            """);
        exportTarget.DisplayMember = nameof(ChartPanel.Title); exportTarget.DataSource = panels;
        // Потеря фокуса не запускает SQL: иначе переход по меню вызывает загрузку и мешает закрытию.
        refresh.Click += async (_, _) => await RefreshAsync();
        foreach (var input in new[] { from, to })
            input.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await RefreshAsync(); } };
        timer.Tick += async (_, _) => await UpdateChartsAsync(false); auto.CheckedChanged += (_, _) => timer.Enabled = auto.Checked;
        png.Click += (_, _) => { if (!busy && exportTarget.SelectedItem is ChartPanel panel) ExportImage(panel); };
        csv.Click += (_, _) => { if (!busy && exportTarget.SelectedItem is ChartPanel panel && panel.Data is not null) CsvExport.SaveGrid(this, panel.Grid, "analytics"); };
        data.Click += (_, _) =>
        {
            if (busy || exportTarget.SelectedItem is not ChartPanel { Data: not null } panel) return;
            using var viewer = new Form { Text = panel.Title, ClientSize = new Size(850, 500), StartPosition = FormStartPosition.CenterParent };
            AppTheme.Apply(viewer);
            viewer.Controls.Add(new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
                AllowUserToDeleteRows = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, DataSource = ((DataTable)panel.Grid.DataSource!).Copy() });
            viewer.ShowDialog(this);
        };
        Load += async (_, _) => await RefreshAsync();
        void ChangeTheme(InterfaceSettings previous, InterfaceSettings current)
        { foreach (var panel in panels) if (panel.Data is not null) Draw(panel, panel.Data); }
        InterfacePreferences.Changed += ChangeTheme;
        Disposed += (_, _) =>
        {
            // Close и последующий Dispose владельца не должны освобождать ресурсы повторно.
            if (resourcesReleased) return;
            resourcesReleased = true;
            lifetime.Cancel();
            if (!busy) lifetime.Dispose();
            timer.Dispose(); InterfacePreferences.Changed -= ChangeTheme;
            // Скрытые таблицы освобождает родительская форма вместе с остальными контролами.
            foreach (var panel in panels) panel.Chart.Image?.Dispose();
        };
    }

    private void AddPanel(TableLayoutPanel charts, int permission, string title, string x, string y, ChartKind kind, string sql)
    {
        var panel = new ChartPanel(permission, title, x, y, kind, sql);
        panels.Add(panel);
        // Без родителя DataGridView может активировать служебное ParkingWindow WinForms.
        // Скрытая таблица для экспорта должна принадлежать форме и не получать фокус.
        panel.Grid.Visible = false; panel.Grid.TabStop = false; Controls.Add(panel.Grid);
        var card = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3,
            BackColor = AppTheme.Surface, Margin = new Padding(5), Padding = new Padding(10) };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize)); card.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var heading = new Label { Text = title, AutoSize = true, Font = new Font(Font.FontFamily, 11F, FontStyle.Bold), Margin = new Padding(3, 5, 3, 10) };
        card.SizeChanged += (_, _) => heading.MaximumSize = new Size(Math.Max(100, card.ClientSize.Width - 18), 0);
        card.Controls.Add(heading, 0, 0);
        card.Controls.Add(kind == ChartKind.Pie ? CreatePieLayout(panel) : panel.Chart, 0, 1);
        card.Controls.Add(panel.Note, 0, 2);
        panel.Chart.SizeChanged += (_, _) => { if (panel.Data is not null) RenderPicture(panel); };
        charts.Controls.Add(card, panels.Count - 1, 0);
    }

    private Task RefreshAsync() => UpdateChartsAsync(true);

    private async Task UpdateChartsAsync(bool showValidationMessage)
    {
        if (busy || IsDisposed || resourcesReleased || lifetime.IsCancellationRequested) return;
        if (from.Text.Length != 10 || !DateOnly.TryParseExact(from.Text, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var first))
        { ShowPeriodError(from, "Введите корректную дату в формате ДД.ММ.ГГГГ", showValidationMessage); return; }
        if (to.Text.Length != 10 || !DateOnly.TryParseExact(to.Text, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var last))
        { ShowPeriodError(to, "Введите корректную дату в формате ДД.ММ.ГГГГ", showValidationMessage); return; }
        if (first > last)
        { ShowPeriodError(from, "Дата начала периода не должна быть позже даты окончания.", showValidationMessage); return; }
        busy = true;
        status.ForeColor = AppTheme.Text;
        refresh.Enabled = false;
        status.Text = "Загрузка данных… Можно перейти в другой раздел или закрыть окно.";
        CancellationToken token = lifetime.Token;
        var errors = new List<string>();
        try
        {
            var rights = await context.Database.GetMenuAsync(context.User.Id, token);
            token.ThrowIfCancellationRequested();
            foreach (var panel in panels)
            {
                token.ThrowIfCancellationRequested();
                panel.Data = null; panel.Grid.DataSource = null; ClearSeries(panel);
                if (!rights.Any(p => p.Id == panel.Permission && p.CanRead))
                { panel.Note.Text = "Нет права просмотра показателя."; continue; }
                try
                {
                    await using var connection = await context.Database.OpenConnectionAsync(token);
                    await using var command = new NpgsqlCommand(panel.Sql, connection);
                    command.Parameters.AddWithValue("from", NpgsqlDbType.Date, first); command.Parameters.AddWithValue("to", NpgsqlDbType.Date, last);
                    await using var reader = await command.ExecuteReaderAsync(token); var table = new DataTable(); table.Load(reader);
                    token.ThrowIfCancellationRequested();
                    panel.Data = table; panel.Period = first.ToString("dd.MM.yyyy") + " — " + last.ToString("dd.MM.yyyy"); Draw(panel, table);
                    panel.Note.Text = table.Rows.Count == 0 ? panel.Kind == ChartKind.Pie
                        ? "В заявках к нарядам этого периода нет данных об инструментах." : "За выбранный период данных нет." : panel.Kind == ChartKind.Pie
                        ? "Заявки к нарядам выбранного периода; не фактические выдачи." : panel.Kind == ChartKind.Column
                        ? "Завершённые наряды с зарегистрированным фактом." : "Месяцы с оформленными нарядами.";
                }
                catch (NpgsqlException ex) when (!token.IsCancellationRequested) { panel.Note.Text = UiHelpers.DatabaseError(ex); errors.Add(panel.Title); }
            }
            status.Text = errors.Count == 0 ? "Учебная база • Обновлено: " + DateTime.Now.ToString("HH:mm:ss") : "Не удалось получить: " + string.Join(", ", errors);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (NpgsqlException) when (token.IsCancellationRequested) { }
        catch (NpgsqlException ex) { if (!IsDisposed) status.Text = UiHelpers.DatabaseError(ex); }
        finally
        {
            busy = false;
            if (!IsDisposed) refresh.Enabled = true;
            else lifetime.Dispose();
        }
    }

    private void ShowPeriodError(TextBox input, string text, bool showMessage)
    {
        status.ForeColor = AppTheme.IsDark ? Color.LightCoral : AppTheme.Error;
        status.Text = "Графики не обновлены. " + text;
        if (!showMessage) return; // Таймер не должен открывать одинаковые диалоги каждые 30 секунд.
        MessageBox.Show(this, text, "Проверьте даты", MessageBoxButtons.OK, MessageBoxIcon.Information);
        input.Focus(); input.SelectAll();
    }

    private static void ClearSeries(ChartPanel panel)
    {
        var old = panel.Chart.Image; panel.Chart.Image = null; old?.Dispose();
        if (panel.Legend is not null) panel.Legend.Visible = false;
    }

    private void Draw(ChartPanel panel, DataTable table)
    {
        panel.Chart.BackColor = AppTheme.Surface;
        if (panel.Kind == ChartKind.Pie) BuildPieLegend(panel, table);
        RenderPicture(panel);
        var display = table.Copy(); display.Columns["label"]!.ColumnName = panel.X; display.Columns["value"]!.ColumnName = panel.Y;
        panel.Grid.DataSource = display;
    }

    private static string[] Labels(DataTable table) => table.AsEnumerable().Select(r => Convert.ToString(r["label"]) ?? "").ToArray();
    private static ISeries[] SeriesFor(ChartPanel panel, DataTable table, SKColor foreground)
    {
        var values = table.AsEnumerable().Select(r => Convert.ToDouble(r["value"])).ToArray();
        if (panel.Kind == ChartKind.Column)
            return [new ColumnSeries<double> { Name = panel.Y, Values = values, Fill = new SolidColorPaint(new SKColor(41, 157, 143)),
                DataLabelsPaint = new SolidColorPaint(foreground), DataLabelsSize = 11,
                DataLabelsPosition = DataLabelsPosition.Top }];
        if (panel.Kind == ChartKind.Line)
            return [new LineSeries<double> { Name = panel.Y, Values = values, Fill = null, LineSmoothness = 0,
                GeometrySize = 8, Stroke = new SolidColorPaint(new SKColor(41, 157, 143), 3) }];
        var colors = PieColors(table.Rows.Count);
        return table.AsEnumerable().Select((row, i) =>
        {
            var color = colors[i];
            // Число показывается на секторе; для светлой заливки выбираем тёмный текст.
            double brightness = color.Red * 0.299 + color.Green * 0.587 + color.Blue * 0.114;
            return (ISeries)new PieSeries<double>
            { Name = Convert.ToString(row["label"]), Values = [Convert.ToDouble(row["value"])], InnerRadius = 42,
                Fill = new SolidColorPaint(color),
                DataLabelsPaint = new SolidColorPaint(brightness > 140 ? new SKColor(36, 52, 71) : SKColors.White),
                DataLabelsSize = 12, DataLabelsFormatter = point => point.Coordinate.PrimaryValue.ToString("0") };
        }).ToArray();
    }

    // LiveCharts2 строит график в памяти; обычный PictureBox показывает его на странице.
    // Построение не зависит от сворачивания окна и подходит также для PNG-экспорта.
    private static void RenderPicture(ChartPanel panel)
    {
        if (panel.Chart.Width < 100 || panel.Chart.Height < 100 || panel.Data is null) return;
        using var rendered = BuildImage(panel, panel.Chart.Width, panel.Chart.Height, onPaper: false).GetImage();
        using var encoded = rendered.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = new MemoryStream(encoded.ToArray());
        using var source = Image.FromStream(stream); var image = new Bitmap(source);
        var old = panel.Chart.Image; panel.Chart.Image = image; old?.Dispose();
    }
    private static InMemorySkiaSharpChart BuildImage(ChartPanel panel, int width = 1200, int height = 700, bool onPaper = true)
    {
        var data = panel.Data ?? throw new InvalidOperationException("Сначала обновите данные.");
        var foreground = onPaper ? new SKColor(36,52,71) : new SKColor(AppTheme.Text.R,AppTheme.Text.G,AppTheme.Text.B);
        var background = onPaper ? SKColors.White : new SKColor(AppTheme.Surface.R,AppTheme.Surface.G,AppTheme.Surface.B);
        DrawnLabelVisual? title = onPaper ? new(new LabelGeometry { Text = panel.Title + " | " + panel.Period,
            TextSize = 17, Paint = new SolidColorPaint(new SKColor(36,71,107)) }) : null;
        if (panel.Kind == ChartKind.Pie)
        {
            var series = SeriesFor(panel, data, foreground);
            return new SKPieChart { Width = width, Height = height, Background = background, Title = title,
                Series = series, LegendPosition = onPaper ? LegendPosition.Right : LegendPosition.Hidden,
                LegendTextPaint = new SolidColorPaint(foreground), LegendTextSize = 11 };
        }
        return new SKCartesianChart { Width = width, Height = height, Background = background, Title = title,
            Series = SeriesFor(panel, data, foreground), XAxes = [new Axis { Name = panel.X, Labels = Labels(data), LabelsRotation = 0,
                MinStep = panel.Kind == ChartKind.Line && data.Rows.Count > 8 ? 2 : 1,
                TextSize = 11, LabelsPaint = new SolidColorPaint(foreground), NamePaint = new SolidColorPaint(foreground) }],
            YAxes = [new Axis { Name = panel.Y, MinLimit = 0, TextSize = 11, LabelsPaint = new SolidColorPaint(foreground), NamePaint = new SolidColorPaint(foreground),
                SeparatorsPaint = new SolidColorPaint(onPaper || !AppTheme.IsDark ? new SKColor(219,228,237) : new SKColor(68,86,106)) }],
            LegendPosition = LegendPosition.Hidden };
    }
    private void ExportImage(ChartPanel panel)
    {
        if (panel.Data is null) return;
        using var dialog = new SaveFileDialog { Filter = "Изображение PNG|*.png", FileName = "analytics.png" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try { BuildImage(panel).SaveImage(dialog.FileName); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        { status.Text = "Не удалось сохранить изображение. Проверьте путь и доступ к файлу."; }
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!e.Cancel && !resourcesReleased) { timer.Stop(); lifetime.Cancel(); }
    }
    private enum ChartKind { Column, Pie, Line }
    private sealed record ChartPanel(int Permission, string Title, string X, string Y, ChartKind Kind, string Sql)
    {
        public DataTable? Data { get; set; }
        public string Period { get; set; } = "";
        public PictureBox Chart { get; } = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom };
        public TableLayoutPanel? PieBody { get; set; }
        public TableLayoutPanel? Legend { get; set; }
        public Label Note { get; } = new() { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(3, 5, 3, 5) };
        public DataGridView Grid { get; } = new() { ReadOnly = true, AllowUserToAddRows = false, BindingContext = new BindingContext() };
    }
}


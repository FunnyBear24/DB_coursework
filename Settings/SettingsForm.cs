using ProductionApp.Common;
namespace ProductionApp.Modules.Settings;

internal sealed class SettingsForm : Form
{
    public SettingsForm()
    {
        AppTheme.Apply(this); Text = "Настройки интерфейса";
        var layout = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(20) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var title = UiHelpers.Title(Text); layout.Controls.Add(title, 0, 0); layout.SetColumnSpan(title, 2);
        var font = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
        font.Items.AddRange(["Segoe UI", "Arial", "Calibri", "Tahoma", "Verdana"]);
        if (!font.Items.Contains(InterfacePreferences.Current.FontName)) font.Items.Add(InterfacePreferences.Current.FontName);
        font.SelectedItem = InterfacePreferences.Current.FontName;
        var size = new NumericUpDown { Minimum = 9, Maximum = 14, Value = (decimal)InterfacePreferences.Current.FontSize, Dock = DockStyle.Fill };
        var theme = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
        theme.Items.AddRange(["Светлая", "Тёмная"]); theme.SelectedIndex = AppTheme.IsDark ? 1 : 0;
        AddRow(layout, "Шрифт", font, 1); AddRow(layout, "Размер текста", size, 2); AddRow(layout, "Тема оформления", theme, 3);
        var bold = UiHelpers.Button(InterfacePreferences.Current.Bold ? "Жирный текст: вкл." : "Жирный текст: выкл.");
        AddRow(layout, "Начертание", bold, 4);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        var save = UiHelpers.Button("Применить и сохранить", AppTheme.Accent);
        var reset = UiHelpers.Button("По умолчанию");
        var status = new Label { AutoSize = true, Dock = DockStyle.Top, ForeColor = AppTheme.Error };
        void Apply(InterfaceSettings settings)
        {
            try
            {
                InterfacePreferences.Save(settings);
                bold.Text = settings.Bold ? "Жирный текст: вкл." : "Жирный текст: выкл.";
                status.Text = "Настройки применены и сохранятся после перезапуска.";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { status.Text = "Не удалось сохранить настройки в профиле Windows."; }
        }
        // Кнопка сразу переключает начертание и сохраняет его вместе с остальными настройками.
        bold.Click += (_, _) => Apply(InterfacePreferences.Current with { Bold = !InterfacePreferences.Current.Bold });
        save.Click += (_, _) => Apply(new InterfaceSettings((string)font.SelectedItem!, (float)size.Value, theme.SelectedIndex == 1 ? "#182433" : "#EDF4FA", InterfacePreferences.Current.Bold));
        reset.Click += (_, _) => { font.SelectedItem = "Segoe UI"; size.Value = 10; theme.SelectedIndex = 0; Apply(new InterfaceSettings()); };
        buttons.Controls.AddRange([save, reset]); layout.Controls.Add(buttons, 0, 5); layout.SetColumnSpan(buttons, 2);
        layout.Controls.Add(status, 0, 6); layout.SetColumnSpan(status, 2); Controls.Add(layout);
    }
    private static void AddRow(TableLayoutPanel layout, string text, Control control, int row)
    {
        layout.Controls.Add(new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 8, 18, 8) }, 0, row);
        control.Margin = new Padding(0, 6, 0, 6); layout.Controls.Add(control, 1, row);
    }
}

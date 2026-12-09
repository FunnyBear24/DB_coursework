namespace ProductionApp.Common;

// Одна палитра применяется к окнам, полям, таблицам и меню, включая уже открытые формы.
public static class AppTheme
{
    // WinForms может разделять Font между элементами и игнорировать присваивание равного шрифта.
    // Поэтому шрифты храним в небольшом общем кэше до завершения процесса, не освобождаем при закрытии формы.
    private static readonly Dictionary<(string Name, float Size, FontStyle Style), Font> Fonts = new();
    private static Font GetFont(string name, float size, FontStyle style = FontStyle.Regular)
    {
        var key = (Name: name, Size: MathF.Round(size, 2), Style: style);
        if (!Fonts.TryGetValue(key, out var font)) Fonts[key] = font = new Font(key.Name, key.Size, key.Style);
        return font;
    }
    public static readonly Color Primary = ColorTranslator.FromHtml("#24476B");
    public static readonly Color Accent = ColorTranslator.FromHtml("#299D8F");
    public static readonly Color Error = ColorTranslator.FromHtml("#C94C4C");
    public static readonly Color OnPrimary = Color.White;
    public static Color Background => ColorTranslator.FromHtml(InterfacePreferences.Current.Background);
    public static bool IsDark => Dark(Background);
    public static Color Surface => IsDark ? Color.FromArgb(34, 50, 70) : Color.White;
    public static Color Text => IsDark ? Color.FromArgb(234, 240, 246) : Color.FromArgb(36, 52, 71);
    private static Color Heading => IsDark ? Color.FromArgb(169, 204, 233) : Primary;
    private static Color ErrorText => IsDark ? Color.FromArgb(255, 143, 143) : Error;
    private static bool Dark(Color color) => color.R * 0.299 + color.G * 0.587 + color.B * 0.114 < 128;

    public static void Apply(Form form)
    {
        form.Font = GetFont(InterfacePreferences.Current.FontName, InterfacePreferences.Current.FontSize,
            InterfacePreferences.Current.Bold ? FontStyle.Bold : FontStyle.Regular);
        form.ForeColor = Text; form.BackColor = Background; form.AutoScaleMode = AutoScaleMode.Font;
        var watched = new HashSet<Control>();
        // Запоминаем исходное начертание, чтобы при отключении жирного текста сохранить заголовки.
        var originalStyles = new Dictionary<Control, FontStyle>();
        void MenuItemAdded(object? sender, ToolStripItemEventArgs e)
        {
            if (sender is MenuStrip menu) ColorMenu(menu.Items, menu.Renderer);
        }
        void Added(object? sender, ControlEventArgs e)
        {
            if (e.Control is null || e.Control is Form) return;
            Watch(e.Control);
            foreach (var control in AllControls(e.Control)) Colors(control, Background, Surface, Text);
        }
        void Watch(Control control)
        {
            if (!watched.Add(control)) return;
            bool ownFont = System.ComponentModel.TypeDescriptor.GetProperties(control)["Font"]?.ShouldSerializeValue(control) == true;
            var originalStyle = control == form ? FontStyle.Regular : ownFont ? control.Font.Style
                : control.Parent is not null ? originalStyles.GetValueOrDefault(control.Parent) : FontStyle.Regular;
            originalStyles[control] = originalStyle;
            if (InterfacePreferences.Current.Bold)
                control.Font = GetFont(control.Font.Name, control.Font.Size, originalStyle | FontStyle.Bold);
            control.ControlAdded += Added;
            if (control is ComboBox combo) { combo.DrawMode = DrawMode.OwnerDrawFixed; combo.DrawItem += DrawCombo; }
            if (control is TabControl tabs) { tabs.DrawMode = TabDrawMode.OwnerDrawFixed; tabs.Padding = new Point(16, 5); tabs.DrawItem += DrawTab; }
            if (control is MenuStrip menu) menu.ItemAdded += MenuItemAdded;
            foreach (Control child in control.Controls) if (child is not Form) Watch(child);
        }
        void Reapply(InterfaceSettings previous, InterfaceSettings current)
        {
            if (form.IsDisposed) return;
            var controls = AllControls(form).ToArray();
            var sizes = controls.Select(c => c.Font.Size * current.FontSize / previous.FontSize).ToArray();
            var styles = controls.Select(c => originalStyles.GetValueOrDefault(c)).ToArray();
            var oldBackground = ColorTranslator.FromHtml(previous.Background);
            var oldSurface = Dark(oldBackground) ? Color.FromArgb(34, 50, 70) : Color.White;
            var oldText = Dark(oldBackground) ? Color.FromArgb(234, 240, 246) : Color.FromArgb(36, 52, 71);
            form.SuspendLayout();
            for (int i = 0; i < controls.Length; i++)
            {
                controls[i].Font = GetFont(current.FontName, sizes[i], current.Bold ? styles[i] | FontStyle.Bold : styles[i]);
                Colors(controls[i], oldBackground, oldSurface, oldText);
            }
            form.ResumeLayout(true);
        }
        Watch(form);
        InterfacePreferences.Changed += Reapply;
        form.Disposed += (_, _) =>
        {
            InterfacePreferences.Changed -= Reapply;
            foreach (var control in watched)
            {
                control.ControlAdded -= Added;
                if (control is ComboBox combo) combo.DrawItem -= DrawCombo;
                if (control is TabControl tabs) tabs.DrawItem -= DrawTab;
                if (control is MenuStrip menu) menu.ItemAdded -= MenuItemAdded;
            }
        };
    }

    private static void Colors(Control control, Color oldBackground, Color oldSurface, Color oldText)
    {
        if (control is Button button) { button.ForeColor = OnPrimary; return; }
        if (control.BackColor == Primary) { control.ForeColor = OnPrimary; return; }
        if (control is TextBoxBase or ComboBox or ListBox or NumericUpDown)
        {
            control.BackColor = Surface; control.ForeColor = Text;
            if (control is ComboBox combo) { combo.FlatStyle = FlatStyle.Flat; combo.ItemHeight = combo.Font.Height + 4; }
        }
        else
        {
            if (control.BackColor == oldSurface || control.BackColor == Color.White) control.BackColor = Surface;
            else if (control.BackColor == oldBackground || control.BackColor == SystemColors.Control) control.BackColor = Background;
            if (control.ForeColor == Primary || control.ForeColor == Color.FromArgb(169, 204, 233)) control.ForeColor = Heading;
            else if (control.ForeColor == Error || control.ForeColor == Color.FromArgb(255, 143, 143)) control.ForeColor = ErrorText;
            else if (control.ForeColor == oldText || control.ForeColor == Text || control.ForeColor == Color.Black
                || control.ForeColor == SystemColors.ControlText) control.ForeColor = Text;
        }
        if (control is DataGridView grid)
        {
            grid.BackgroundColor = Surface; grid.ForeColor = Text;
            grid.DefaultCellStyle.BackColor = Surface; grid.DefaultCellStyle.ForeColor = Text;
            grid.DefaultCellStyle.SelectionBackColor = Primary; grid.DefaultCellStyle.SelectionForeColor = OnPrimary;
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersDefaultCellStyle.BackColor = Background; grid.ColumnHeadersDefaultCellStyle.ForeColor = Text;
            grid.RowHeadersDefaultCellStyle.BackColor = Background; grid.RowHeadersDefaultCellStyle.ForeColor = Text;
        }
        if (control is TabPage page) { page.UseVisualStyleBackColor = false; page.BackColor = Background; page.ForeColor = Text; }
        if (control is TabControl tabs) { tabs.ForeColor = Text; tabs.Invalidate(); }
        if (control is MenuStrip menu)
        {
            menu.BackColor = Background; menu.ForeColor = Text; menu.Renderer = new ThemeMenuRenderer();
            ColorMenu(menu.Items, menu.Renderer);
        }
    }

    // Системный DropDownList иногда игнорирует BackColor. Рисуем только его строку стандартными средствами WinForms.
    private static void DrawCombo(object? sender, DrawItemEventArgs e)
    {
        if (sender is not ComboBox combo) return;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        using var brush = new SolidBrush(selected ? Primary : Surface); e.Graphics.FillRectangle(brush, e.Bounds);
        string text = (e.Index >= 0 ? combo.GetItemText(combo.Items[e.Index]) : combo.Text) ?? "";
        Color foreground = !combo.Enabled ? (IsDark ? Color.LightGray : Color.DimGray) : selected ? OnPrimary : Text;
        TextRenderer.DrawText(e.Graphics, text, combo.Font, new Rectangle(e.Bounds.X + 3, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 6), e.Bounds.Height),
            foreground, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        e.DrawFocusRectangle();
    }

    // Заголовки стандартных вкладок рисует Windows, поэтому их цвета задаём явно.
    private static void DrawTab(object? sender, DrawItemEventArgs e)
    {
        if (sender is not TabControl tabs || e.Index < 0 || e.Index >= tabs.TabPages.Count) return;
        bool selected = tabs.SelectedIndex == e.Index;
        using var brush = new SolidBrush(selected ? Primary : Surface);
        e.Graphics.FillRectangle(brush, e.Bounds);
        TextRenderer.DrawText(e.Graphics, tabs.TabPages[e.Index].Text, tabs.Font, e.Bounds,
            selected ? OnPrimary : Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
    }

    private static void ColorMenu(ToolStripItemCollection items, ToolStripRenderer renderer)
    {
        foreach (ToolStripItem item in items)
        {
            item.ForeColor = Text;
            if (item is ToolStripMenuItem parent)
            {
                parent.DropDown.BackColor = Surface; parent.DropDown.Renderer = renderer;
                ColorMenu(parent.DropDownItems, renderer);
            }
        }
    }
    private static IEnumerable<Control> AllControls(Control parent)
    {
        yield return parent;
        foreach (Control child in parent.Controls)
            if (child is not Form) foreach (var descendant in AllControls(child)) yield return descendant;
    }

    public static Button CreateButton(string text, Color color)
    {
        var button = new ThemeButton { Text = text, BackColor = color, ForeColor = OnPrimary, FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false, Height = 42, Dock = DockStyle.Fill, Cursor = Cursors.Hand, Margin = new Padding(0, 4, 0, 4) };
        button.FlatAppearance.BorderSize = 0; return button;
    }

    // Windows самостоятельно меняет цвет текста недоступных кнопок. В тёмной теме
    // рисуем и такой текст белым, сохраняя Enabled=false и запрет нажатия.
    private sealed class ThemeButton : Button
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Enabled || !IsDark) { base.OnPaint(e); return; }
            e.Graphics.Clear(BackColor);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, OnPrimary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        }
    }

    private sealed class ThemeMenuRenderer : ToolStripProfessionalRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        { using var brush = new SolidBrush(e.ToolStrip is ToolStripDropDown ? Surface : Background); e.Graphics.FillRectangle(brush, e.AffectedBounds); }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        { using var brush = new SolidBrush(e.Item.Selected || e.Item.Pressed ? Primary : e.ToolStrip is ToolStripDropDown ? Surface : Background); e.Graphics.FillRectangle(brush, new Rectangle(Point.Empty, e.Item.Size)); }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        { e.TextColor = e.Item.Selected || e.Item.Pressed ? OnPrimary : Text; base.OnRenderItemText(e); }
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        { using var brush = new SolidBrush(Surface); e.Graphics.FillRectangle(brush, e.AffectedBounds); }
    }
}

using Npgsql;
using ProductionApp.Common;
namespace ProductionApp;
public sealed class MainForm : Form
{
    private readonly DatabaseService database; private readonly AuthenticatedUser user;
    private readonly Panel workspace = new(); private readonly StatusStrip status = new(); private Form? child;
    private readonly Panel welcome = new() { Dock = DockStyle.Fill };
    public bool ReturnToLoginRequested { get; private set; }
    private IReadOnlyList<MenuEntry> permissions = [];
    public MainForm(DatabaseService database, AuthenticatedUser user)
    {
        this.database = database; this.user = user; AppTheme.Apply(this);
        Text = "АИС «Производственное предприятие»"; StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1120, 720); MinimumSize = new Size(840, 540);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = "Производственное предприятие", Dock = DockStyle.Fill, BackColor = AppTheme.Primary,
            ForeColor = AppTheme.OnPrimary, Font = new Font("Segoe UI", 18F, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(22, 0, 0, 0), Margin = Padding.Empty }, 0, 0);
        MainMenuStrip = new MenuStrip { Dock = DockStyle.Fill, AutoSize = true, BackColor = AppTheme.Background, ForeColor = AppTheme.Text };
        layout.Controls.Add(MainMenuStrip, 0, 1);
        workspace.Dock = DockStyle.Fill; workspace.BackColor = AppTheme.Surface; workspace.Margin = new Padding(20, 0, 20, 16); layout.Controls.Add(workspace, 0, 2);
        AddWelcomeView();
        status.Dock = DockStyle.Fill; status.AutoSize = true; status.BackColor = AppTheme.Primary; status.ForeColor = AppTheme.OnPrimary; status.SizingGrip = false;
        status.Items.Add(new ToolStripStatusLabel("Пользователь: " + user.FullName));
        status.Items.Add(new ToolStripStatusLabel { Text = "Подключено к production_db", Spring = true, TextAlign = ContentAlignment.MiddleRight });
        layout.Controls.Add(status, 0, 3); Controls.Add(layout);
        Shown += async (_, _) => await LoadMenuAsync();
    }

    private void AddWelcomeView()
    {
        welcome.BackColor = AppTheme.Surface;
        var picture = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Transparent };
        var caption = new Label { Text = "Выберите раздел в верхнем меню", TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.Transparent, ForeColor = AppTheme.Text };
        string path = Path.Combine(AppContext.BaseDirectory, "Images", "welcome-machine.png");
        if (File.Exists(path))
        {
            // Копия в памяти не удерживает файл изображения открытым.
            using var source = Image.FromFile(path);
            picture.Image = new Bitmap(source);
        }
        picture.Disposed += (_, _) => picture.Image?.Dispose();
        welcome.Controls.Add(picture); welcome.Controls.Add(caption);
        workspace.Controls.Add(welcome);
        void Arrange()
        {
            int gap = Math.Max(12, caption.Font.Height);
            int width = Math.Max(1, welcome.ClientSize.Width - gap * 2);
            int captionHeight = caption.GetPreferredSize(new Size(width, 0)).Height;
            int imageWidth = Math.Min(520, width);
            int imageHeight = Math.Min(320, Math.Max(0, welcome.ClientSize.Height - captionHeight - gap * 3));
            int top = Math.Max(0, (welcome.ClientSize.Height - imageHeight - gap - captionHeight) / 2);
            picture.SetBounds((welcome.ClientSize.Width - imageWidth) / 2, top, imageWidth, imageHeight);
            caption.SetBounds(gap, top + imageHeight + gap, width, captionHeight);
        }
        // Иллюстрация и подсказка остаются по центру при изменении размеров окна и шрифта.
        welcome.Resize += (_, _) => Arrange(); caption.FontChanged += (_, _) => Arrange();
        Arrange();
    }
    private async Task LoadMenuAsync()
    {
        try
        {
            var entries = await database.GetMenuAsync(user.Id);
            permissions = entries;
            // Все пункты, включая «Выход», строятся из разрешённых записей БД.
            var children = entries.GroupBy(x => x.ParentId)
                .Where(group => group.Key.HasValue)
                .ToDictionary(group => group.Key!.Value, group => group.OrderBy(x => x.SortOrder).ToList());
            foreach (var root in UniqueCommands(entries.Where(x => x.ParentId is null).OrderBy(x => x.SortOrder), children))
            {
                var item = CreateMenuItem(root, children, new HashSet<int>());
                if (item is not null) MainMenuStrip!.Items.Add(item);
            }
        }
        catch (PostgresException ex) when (ex.SqlState == "42501")
        {
            status.Items[1].Text = "Недостаточно прав PostgreSQL";
            MessageBox.Show(this, "У учётной записи PostgreSQL нет прав для чтения меню.", "Недостаточно прав", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
        }
        catch (PostgresException)
        {
            status.Items[1].Text = "Ошибка базы данных";
            MessageBox.Show(this, "PostgreSQL не смогла выполнить запрос меню.", "Ошибка базы данных", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
        }
        catch (NpgsqlException)
        {
            status.Items[1].Text = "Потеряно подключение к базе данных";
            MessageBox.Show(this, "Не удалось подключиться к PostgreSQL для загрузки меню.", "Ошибка подключения", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
        }
    }
    private ToolStripMenuItem? CreateMenuItem(MenuEntry entry,
        Dictionary<int, List<MenuEntry>> children, HashSet<int> ancestors)
    {
        // Цикл в parent_id не приводит к бесконечному обходу дерева.
        if (!ancestors.Add(entry.Id)) return null;
        var item = new ToolStripMenuItem(entry.Name);
        if (children.TryGetValue(entry.Id, out var descendants))
            foreach (var descendant in UniqueCommands(descendants, children))
            {
                var childItem = CreateMenuItem(descendant, children, new HashSet<int>(ancestors));
                if (childItem is not null) item.DropDownItems.Add(childItem);
            }
        if (!string.IsNullOrWhiteSpace(entry.DllName)) ConfigureItem(item, entry);
        return item.DropDownItems.Count > 0 || !string.IsNullOrWhiteSpace(entry.DllName) ? item : null;
    }
    // У одной формы могут остаться разные ID полномочий. Одинаковый пункт показываем один раз.
    // Полный список permissions сохраняется: права внутренних таблиц не объединяются.
    private static IEnumerable<MenuEntry> UniqueCommands(IEnumerable<MenuEntry> entries, Dictionary<int, List<MenuEntry>> children)
    {
        var commands = new HashSet<(string Name, string Dll, string Function)>();
        foreach (var entry in entries)
        {
            bool leafCommand = !children.ContainsKey(entry.Id) && !string.IsNullOrWhiteSpace(entry.DllName);
            if (leafCommand && !commands.Add((entry.Name, entry.DllName.ToUpperInvariant(), entry.FunctionName))) continue;
            yield return entry;
        }
    }
    private void ConfigureItem(ToolStripMenuItem item, MenuEntry entry)
    {
        item.Tag = entry;
        item.Click += (_, _) =>
        {
            try
            {
                // Сначала подтверждаем уход: вложенные формы нового модуля могут начать загрузку.
                if (!TryCloseChildForm()) return;
                var context = new ModuleContext(user, entry, database, permissions);
                Form moduleForm = ModuleLoader.CreateForm(entry.DllName, entry.FunctionName, context);
                if (moduleForm is LogoutRequestedForm)
                {
                    // Команда DLL завершает сеанс; LoginForm по этому признаку откроется снова.
                    moduleForm.Dispose();
                    ReturnToLoginRequested = true;
                    Close();
                    return;
                }
                OpenChildForm(moduleForm);
            }
            catch (Exception ex) when (ex is FileNotFoundException or TypeLoadException or ArgumentException or InvalidOperationException or NotSupportedException)
            { MessageBox.Show(this, "Не удалось открыть пункт меню: " + ex.Message, "Модуль недоступен", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        };
    }
    public void OpenChildForm(Form form)
    {
        ArgumentNullException.ThrowIfNull(form);
        if (ReferenceEquals(form, child)) return;
        if (!TryCloseChildForm())
        {
            // Новая форма ещё не показана и не нужна, если пользователь отменил переход.
            form.Dispose();
            return;
        }
        form.TopLevel = false; form.FormBorderStyle = FormBorderStyle.None; form.Dock = DockStyle.Fill;
        form.FormClosed += ChildFormClosed;
        child = form; welcome.Visible = false; workspace.Controls.Add(form); form.Show();
    }

    private void ChildFormClosed(object? sender, FormClosedEventArgs e)
    {
        if (sender is not Form closedForm) return;
        closedForm.FormClosed -= ChildFormClosed;
        workspace.Controls.Remove(closedForm);
        if (ReferenceEquals(child, closedForm)) { child = null; welcome.Visible = true; }
        // Close сам освобождает немодальную форму после события FormClosed.
    }

    private bool TryCloseChildForm()
    {
        // Обработчик FormClosed меняет поле child, поэтому используем локальную ссылку.
        var current = child;
        if (current is null) return true;
        if (!current.IsDisposed) current.Close();
        if (!current.IsDisposed) return false; // FormClosing отменил закрытие.
        if (ReferenceEquals(child, current))
        {
            current.FormClosed -= ChildFormClosed;
            workspace.Controls.Remove(current);
            child = null;
            welcome.Visible = true;
        }
        return true;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        // Решение о закрытии дочерней формы принимается до закрытия главного окна.
        if (!e.Cancel && !TryCloseChildForm()) e.Cancel = true;
        if (e.Cancel) ReturnToLoginRequested = false;
    }
}

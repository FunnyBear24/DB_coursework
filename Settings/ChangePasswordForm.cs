using Npgsql;
using ProductionApp.Common;

namespace ProductionApp.Modules.Settings;

internal sealed class ChangePasswordForm : Form
{
    private readonly ModuleContext context;
    private readonly TextBox current = new() { UseSystemPasswordChar = true };
    private readonly TextBox password = new() { UseSystemPasswordChar = true };
    private readonly TextBox confirmation = new() { UseSystemPasswordChar = true };
    private readonly Label message = new() { AutoSize = true, Dock = DockStyle.Fill };
    private readonly Button save = UiHelpers.Button("Сменить пароль", AppTheme.Accent);
    private bool busy;

    public ChangePasswordForm(ModuleContext context)
    {
        this.context = context; AppTheme.Apply(this); Text = "Смена пароля";
        var page = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        var fields = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Padding = new Padding(20), MaximumSize = new Size(600, 0) };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fields.Controls.Add(UiHelpers.Title("Смена своего пароля"));
        fields.Controls.Add(new Label { Text = "Пользователь: " + context.User.FullName, AutoSize = true, Margin = new Padding(0, 8, 0, 12) });
        AddField(fields, "Текущий пароль", current); AddField(fields, "Новый пароль — не менее 6 символов", password);
        AddField(fields, "Повторите новый пароль", confirmation);
        fields.Controls.Add(save); fields.Controls.Add(message); page.Controls.Add(fields); Controls.Add(page);
        save.Click += async (_, _) => await SaveAsync();
    }

    private static void AddField(TableLayoutPanel panel, string caption, TextBox input)
    {
        panel.Controls.Add(new Label { Text = caption, AutoSize = true, Margin = new Padding(0, 10, 0, 4) });
        input.Dock = DockStyle.Top; input.Margin = new Padding(0, 0, 0, 8); panel.Controls.Add(input);
    }

    private async Task SaveAsync()
    {
        if (busy) return;
        if (password.Text != confirmation.Text) { message.Text = "Новый пароль и повтор не совпадают."; return; }
        busy = true; save.Enabled = false; message.ForeColor = AppTheme.Error;
        try
        {
            var rights = await context.Database.GetMenuAsync(context.User.Id);
            if (!rights.Any(p => p.Id == context.MenuItem.Id && p.CanRead)) { message.Text = "Нет доступа к смене пароля."; return; }
            await context.Database.ChangePasswordAsync(current.Text, password.Text);
            current.Clear(); password.Clear(); confirmation.Clear(); message.ForeColor = AppTheme.Text;
            message.Text = "Пароль изменён. При следующем входе используйте новый пароль. Текущий сеанс продолжает работу.";
        }
        catch (ArgumentException ex) { message.Text = ex.Message; }
        catch (PostgresException ex) when (ex.SqlState is "28P01" or "28000") { message.Text = "Текущий пароль неверен."; }
        catch (PostgresException ex) when (ex.SqlState == "42501") { message.Text = "PostgreSQL не разрешила сменить пароль этой учётной записи."; }
        catch (NpgsqlException ex) { message.Text = UiHelpers.DatabaseError(ex); }
        finally { busy = false; save.Enabled = true; }
    }

    protected override void OnFormClosing(FormClosingEventArgs e) { base.OnFormClosing(e); if (busy) e.Cancel = true; }
}

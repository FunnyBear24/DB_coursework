using Npgsql;
using ProductionApp.Common;
namespace ProductionApp;
public sealed class LoginForm : Form
{
    private readonly TextBox login = new(), password = new();
    private readonly Label message = new();
    private readonly Button signIn;
    public LoginForm()
    {
        AppTheme.Apply(this); Text = "Вход — Производственное предприятие";
        StartPosition = FormStartPosition.CenterScreen; FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false; ClientSize = new Size(540, 560);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 140)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(new Label { Text = "АИС\nПроизводственное предприятие", Dock = DockStyle.Fill,
            BackColor = AppTheme.Primary, ForeColor = AppTheme.OnPrimary, Font = new Font("Segoe UI", 18F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(30, 0, 24, 0), Margin = Padding.Empty }, 0, 0);
        var fields = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new Padding(32, 24, 32, 20) };
        foreach (int height in new[] { 40, 30, 44, 30, 44, 54 }) fields.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        fields.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        fields.Controls.Add(new Label { Text = "Вход в информационную систему", AutoSize = true, Font = new Font("Segoe UI", 12F, FontStyle.Bold), Margin = Padding.Empty }, 0, 0);
        AddField(fields, "Логин", login, 1, 0); AddField(fields, "Пароль", password, 3, 1); password.UseSystemPasswordChar = true;
        signIn = AppTheme.CreateButton("Войти", AppTheme.Accent); signIn.Click += SignIn_Click; fields.Controls.Add(signIn, 0, 5); AcceptButton = signIn;
        message.Dock = DockStyle.Fill; message.ForeColor = AppTheme.Error; message.TextAlign = ContentAlignment.MiddleLeft; fields.Controls.Add(message, 0, 6);
        layout.Controls.Add(fields, 0, 1); Controls.Add(layout);
    }
    private static void AddField(TableLayoutPanel panel, string title, TextBox box, int row, int tab)
    {
        panel.Controls.Add(new Label { Text = title, AutoSize = true, Margin = new Padding(0, 4, 0, 0) }, 0, row);
        box.Dock = DockStyle.Fill; box.Font = new Font("Segoe UI", 12F); box.BackColor = AppTheme.Surface; box.BorderStyle = BorderStyle.FixedSingle; box.TabIndex = tab;
        panel.Controls.Add(box, 0, row + 1);
    }
    private async void SignIn_Click(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(login.Text) || string.IsNullOrEmpty(password.Text)) { message.Text = "Введите логин и пароль."; return; }
        signIn.Enabled = false; message.Text = "Проверка учётных данных…";
        try
        {
            var database = new DatabaseService(login.Text.Trim(), password.Text);
            var user = await database.AuthenticateAsync(login.Text.Trim());
            password.Clear();
            if (user is null) { message.Text = "Учётная запись не найдена, отключена или не входит в назначенную групповую роль."; return; }
            Hide();
            using (var main = new MainForm(database, user))
            {
                main.ShowDialog();
                if (main.ReturnToLoginRequested)
                {
                    Show();
                    login.Focus();
                }
                else
                {
                    // Закрытие главного окна крестиком завершает и приложение.
                    Close();
                }
            }
        }
        catch (InvalidOperationException ex) { message.Text = ex.Message; password.Clear(); }
        catch (PostgresException ex) when (ex.SqlState == "28P01" || ex.SqlState == "28000")
        { message.Text = "PostgreSQL отклонила логин или пароль."; password.Clear(); }
        catch (PostgresException ex) when (ex.SqlState == "42501")
        { message.Text = "Недостаточно прав PostgreSQL для чтения данных пользователя."; password.Clear(); }
        catch (PostgresException)
        { message.Text = "PostgreSQL вернула ошибку при проверке пользователя."; password.Clear(); }
        catch (NpgsqlException)
        { message.Text = "Не удалось подключиться к PostgreSQL. Проверьте доступность сервера и параметры подключения."; password.Clear(); }
        finally { signIn.Enabled = true; }
    }
}

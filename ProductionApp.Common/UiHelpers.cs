using Npgsql;

namespace ProductionApp.Common;

public static class UiHelpers
{
    public static Button Button(string text, Color? color = null)
    {
        var button = AppTheme.CreateButton(text, color ?? AppTheme.Primary);
        button.Dock = DockStyle.None; button.AutoSize = true;
        button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        button.MinimumSize = new Size(110, 38); button.Padding = new Padding(10, 4, 10, 4);
        button.Margin = new Padding(0, 4, 8, 4);
        return button;
    }
    public static Label Title(string text) => new()
    {
        Text = text, AutoSize = true, Dock = DockStyle.Top, ForeColor = AppTheme.Primary,
        Font = new Font("Segoe UI", 13F, FontStyle.Bold), Margin = new Padding(0, 0, 0, 10)
    };
    public static string DatabaseError(Exception error) => error switch
    {
        PostgresException { SqlState: "42501" } => "Недостаточно прав PostgreSQL для выполнения операции.",
        PostgresException { SqlState: "57014" } => "Запрос выполняется слишком долго. Уточните условия отбора.",
        PostgresException { SqlState: "25006" } => "В этом окне разрешены только запросы чтения.",
        PostgresException { SqlState: "42601" } => "Ошибка синтаксиса SQL. Проверьте текст запроса.",
        NpgsqlException => "Не удалось выполнить запрос. Проверьте подключение и корректность данных.",
        _ => "Не удалось выполнить операцию. Проверьте введённые значения."
    };
}

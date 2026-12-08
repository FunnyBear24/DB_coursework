namespace ProductionApp.Common;

// Общий договор между головным приложением и динамически загружаемыми DLL.
public interface IApplicationModule
{
    // Контекст передаёт модулю текущего пользователя, права пункта и общий сервис БД.
    Form CreateForm(string command, ModuleContext context);
}

public sealed record ModuleContext(AuthenticatedUser User, MenuEntry MenuItem, DatabaseService Database,
    IReadOnlyList<MenuEntry> Permissions)
{
    // Каждая внутренняя функция проверяет собственную запись прав, а не права родителя.
    public ModuleContext? ForItem(int id)
    {
        var item = Permissions.FirstOrDefault(p => p.Id == id && p.CanRead);
        return item is null ? null : this with { MenuItem = item };
    }
}

// Этот результат сообщает головному приложению о завершении пользовательской сессии.
public sealed class LogoutRequestedForm : Form
{
}

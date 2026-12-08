using ProductionApp.Common;

namespace ProductionApp.Modules.Settings;

// Настройки интерфейса, смена своего пароля и завершение сеанса.
public sealed class SettingsModule : IApplicationModule
{
    public Form CreateForm(string command, ModuleContext context)
    {
        if (command == "Settings" && context.MenuItem.CanRead) return new SettingsForm();
        if (command == "ChangePassword" && context.MenuItem.CanRead) return new ChangePasswordForm(context);
        if (string.Equals(command, "Logout", StringComparison.OrdinalIgnoreCase))
            return new LogoutRequestedForm();

        throw new NotSupportedException("Команда настроек недоступна.");
    }
}
